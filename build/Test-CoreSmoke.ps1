param(
    # Folder holding xray\xray.exe and sing_box\sing-box.exe (a publish "bin" folder).
    [Parameter(Mandatory)][string]$BinDir,
    # Folder of configs written by CoreFixtureConfigTests; this script uses xray-smoke.json,
    # singbox-smoke.json, xray-failover-smoke.json and singbox-failover-smoke.json.
    [Parameter(Mandatory)][string]$Fixtures,
    # Seconds to wait for a core to listen, and for the request to come back.
    [int]$TimeoutSeconds = 20
)

# Starts the shipped cores for real, on loopback only (no admin rights, no TUN, no system proxy):
#   curl --socks5 --> client core (SvoRay's generated config) --> server core --> local HTTP target
# For each core, the client config is the one SvoRay generates in proxy mode for a Shadowsocks
# server (CoreFixtureConfigTests.GeneratedConfigs_ShouldBuildForCoreSmokeTest). Only its marker
# ports are swapped for free ones. The test passes when the target's fixed body comes back through
# the client's SOCKS inbound; "xray run -test" and "sing-box check" cannot tell that a core that
# accepts a config also starts with it and carries traffic.
# The failover test then starts each core with the config SvoRay generates for an "Auto (fastest)"
# subscription of two servers (SvoRayAutoFailover), stops the chosen server and expects the request
# to come back through the other one, without restarting the client core.
# Every process started here is stopped, and the temp folder removed, whatever happens.

$ErrorActionPreference = 'Stop'

$markerServerPort = 41001
$markerLocalPort = 41808
$markerApiPort = 10813
$markerStandbyPort = 41002
$markerProbePort = 41003
$body = 'svoray-smoke-ok'

$xray = Join-Path $BinDir 'xray\xray.exe'
$singbox = Join-Path $BinDir 'sing_box\sing-box.exe'
foreach ($exe in @($xray, $singbox)) {
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Core not found: $exe" }
}
$curl = Get-Command 'curl.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $curl) {
    Write-Host 'SKIP  core smoke test: curl.exe was not found on this computer.'
    exit 0
}
foreach ($name in @('xray-smoke.json', 'singbox-smoke.json', 'xray-failover-smoke.json', 'singbox-failover-smoke.json')) {
    if (-not (Test-Path -LiteralPath (Join-Path $Fixtures $name) -PathType Leaf)) {
        throw "$name is missing in $Fixtures. Run build\Verify-Build.ps1, which writes the configs first."
    }
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("svoray-smoke-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$processes = New-Object System.Collections.ArrayList
$targetShell = $null
$targetStop = $null
$targetListener = $null

function Get-FreePorts([int]$count) {
    # All listeners stay open until every port is picked, so no two picks are the same.
    $listeners = 1..$count | ForEach-Object {
        $l = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
        $l.Start()
        $l
    }
    $ports = @($listeners | ForEach-Object { $_.LocalEndpoint.Port })
    $listeners | ForEach-Object { $_.Stop() }
    return $ports
}

function Start-Core([string]$exe, [string[]]$arguments, [string]$name) {
    $p = Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $work -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $work "$name.out.log") -RedirectStandardError (Join-Path $work "$name.err.log")
    [void]$processes.Add($p)
    return $p
}

function Get-CoreLog([string]$name) {
    $text = foreach ($suffix in 'out', 'err') {
        $f = Join-Path $work "$name.$suffix.log"
        if (Test-Path -LiteralPath $f) { Get-Content -LiteralPath $f -Raw }
    }
    return ($text -join "`n").Trim()
}

function Wait-Listening([int]$port, $process, [string]$name) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ($process.HasExited) { throw "$name exited with code $($process.ExitCode) before it listened on $port.`n$(Get-CoreLog $name)" }
        $client = New-Object System.Net.Sockets.TcpClient
        try {
            $client.Connect([System.Net.IPAddress]::Loopback, $port)
            return
        }
        catch { Start-Sleep -Milliseconds 200 }
        finally { $client.Close() }
    }
    throw "$name did not listen on port $port within $TimeoutSeconds s.`n$(Get-CoreLog $name)"
}

function Start-Target([int]$port) {
    # A TcpListener in its own runspace answers every request with the fixed body.
    $script:targetListener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, $port)
    $script:targetListener.Start()
    $script:targetStop = [ref]$false
    $ps = [powershell]::Create()
    [void]$ps.AddScript({
            param($listener, $stop, $text)
            $payload = [System.Text.Encoding]::ASCII.GetBytes("HTTP/1.1 200 OK`r`nContent-Type: text/plain`r`nContent-Length: $($text.Length)`r`nConnection: close`r`n`r`n$text")
            while (-not $stop.Value) {
                if (-not $listener.Pending()) { Start-Sleep -Milliseconds 20; continue }
                $c = $listener.AcceptTcpClient()
                try {
                    $c.ReceiveTimeout = 3000
                    $s = $c.GetStream()
                    $buf = New-Object byte[] 4096
                    $seen = ''
                    while ($seen -notmatch "`r`n`r`n") {
                        $n = $s.Read($buf, 0, $buf.Length)
                        if ($n -le 0) { break }
                        $seen += [System.Text.Encoding]::ASCII.GetString($buf, 0, $n)
                    }
                    $s.Write($payload, 0, $payload.Length)
                    $s.Flush()
                }
                catch { }
                finally { $c.Close() }
            }
        }).AddArgument($script:targetListener).AddArgument($script:targetStop).AddArgument($body)
    $script:targetShell = $ps
    [void]$ps.BeginInvoke()
}

function Test-OneCore([string]$label, [string]$serverExe, [string]$clientExe, [string]$clientConfig, [bool]$isXray) {
    $ports = Get-FreePorts 4
    $serverPort, $localPort, $apiPort, $targetPort = $ports

    # SvoRay's own config; only the marker ports and the sing-box cache path (an absolute path on
    # the machine that ran the tests) change.
    $text = [System.IO.File]::ReadAllText($clientConfig)
    $client = $text | ConvertFrom-Json
    $outbound = @($client.outbounds | Where-Object { $_.tag -eq 'proxy' })[0]
    if ($isXray) { $method = $outbound.settings.method; $password = $outbound.settings.password }
    else { $method = $outbound.method; $password = $outbound.password }
    if (-not $method -or -not $password) { throw "$label client config has no Shadowsocks method and password." }

    $text = $text.Replace("`"port`": $markerServerPort", "`"port`": $serverPort").Replace("`"server_port`": $markerServerPort", "`"server_port`": $serverPort")
    $text = $text.Replace("`"port`": $markerLocalPort", "`"port`": $localPort").Replace("`"listen_port`": $markerLocalPort", "`"listen_port`": $localPort")
    $text = $text.Replace("127.0.0.1:$markerApiPort", "127.0.0.1:$apiPort")
    $cachePath = (Join-Path $work "$label-cache.db") | ConvertTo-Json
    $text = [regex]::Replace($text, '"path":\s*"(?:[^"\\]|\\.)*cache\.db"', { param($m) "`"path`": $cachePath" })
    foreach ($left in @($markerServerPort, $markerLocalPort)) {
        if ($text -match "\b$left\b") { throw "$label client config still carries marker port $left." }
    }
    $clientPath = Join-Path $work "$label-client.json"
    [System.IO.File]::WriteAllText($clientPath, $text)

    if ($isXray) {
        $server = @{
            log = @{ loglevel = 'warning' }
            inbounds = @(@{ listen = '127.0.0.1'; port = $serverPort; protocol = 'shadowsocks'
                    settings = @{ method = $method; password = $password; network = 'tcp,udp' } })
            # Recent Xray blocks loopback and private targets in freedom by default; the target is on loopback.
            outbounds = @(@{ protocol = 'freedom'; settings = @{ finalRules = @(@{ action = 'allow' }) } })
        }
    }
    else {
        $server = @{
            log = @{ level = 'warn' }
            inbounds = @(@{ type = 'shadowsocks'; listen = '127.0.0.1'; listen_port = $serverPort; method = $method; password = $password })
            outbounds = @(@{ type = 'direct' })
        }
    }
    $serverPath = Join-Path $work "$label-server.json"
    [System.IO.File]::WriteAllText($serverPath, ($server | ConvertTo-Json -Depth 10))

    Start-Target $targetPort
    if ($isXray) {
        $serverArgs = @('run', '-c', "`"$serverPath`"")
        $clientArgs = @('run', '-c', "`"$clientPath`"")
    }
    else {
        $serverArgs = @('run', '-c', "`"$serverPath`"", '-D', "`"$work`"")
        $clientArgs = @('run', '-c', "`"$clientPath`"", '-D', "`"$work`"")
    }
    $serverProcess = Start-Core $serverExe $serverArgs "$label-server"
    Wait-Listening $serverPort $serverProcess "$label-server"
    $clientProcess = Start-Core $clientExe $clientArgs "$label-client"
    Wait-Listening $localPort $clientProcess "$label-client"

    # curl.exe prints errors to stderr, which Windows PowerShell turns into error records.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $got = & $curl.Source --silent --show-error --max-time $TimeoutSeconds --socks5 "127.0.0.1:$localPort" "http://127.0.0.1:$targetPort/" 2>&1 | ForEach-Object { "$_" } | Out-String
    }
    finally { $ErrorActionPreference = $previous }
    if ($got.Trim() -ne $body) {
        throw "$label : expected '$body' through the client's SOCKS port, got '$($got.Trim())'.`nclient log: $(Get-CoreLog "$label-client")`nserver log: $(Get-CoreLog "$label-server")"
    }
    Write-Host "ok    $label smoke: '$($got.Trim())' came back through client :$localPort -> server :$serverPort -> target :$targetPort"
}

function Invoke-Curl([int]$localPort, [int]$targetPort, [int]$maxTime) {
    # curl.exe prints errors to stderr, which Windows PowerShell turns into error records.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $got = & $curl.Source --silent --show-error --max-time $maxTime --socks5 "127.0.0.1:$localPort" "http://127.0.0.1:$targetPort/" 2>&1 | ForEach-Object { "$_" } | Out-String
    }
    finally { $ErrorActionPreference = $previous }
    return $got.Trim()
}

function New-SsServerConfig([string]$path, [int]$port, [string]$method, [string]$password, [bool]$isXray) {
    if ($isXray) {
        $server = @{
            log = @{ loglevel = 'warning' }
            inbounds = @(@{ listen = '127.0.0.1'; port = $port; protocol = 'shadowsocks'
                    settings = @{ method = $method; password = $password; network = 'tcp,udp' } })
            outbounds = @(@{ protocol = 'freedom'; settings = @{ finalRules = @(@{ action = 'allow' }) } })
        }
    }
    else {
        $server = @{
            log = @{ level = 'warn' }
            inbounds = @(@{ type = 'shadowsocks'; listen = '127.0.0.1'; listen_port = $port; method = $method; password = $password })
            outbounds = @(@{ type = 'direct' })
        }
    }
    [System.IO.File]::WriteAllText($path, ($server | ConvertTo-Json -Depth 10))
}

function Test-Failover([string]$label, [string]$exe, [string]$clientConfig, [bool]$isXray) {
    $ports = Get-FreePorts 6
    $chosenPort, $standbyPort, $localPort, $apiPort, $targetPort, $handlerPort = $ports

    $text = [System.IO.File]::ReadAllText($clientConfig)
    $client = $text | ConvertFrom-Json
    $outbound = @($client.outbounds | Where-Object { if ($isXray) { $_.settings.method } else { $_.method } })[0]
    if ($isXray) { $method = $outbound.settings.method; $password = $outbound.settings.password }
    else { $method = $outbound.method; $password = $outbound.password }
    if (-not $method -or -not $password) { throw "$label client config has no Shadowsocks method and password." }

    $text = $text.Replace("`"port`": $markerServerPort", "`"port`": $chosenPort").Replace("`"server_port`": $markerServerPort", "`"server_port`": $chosenPort")
    $text = $text.Replace("`"port`": $markerStandbyPort", "`"port`": $standbyPort").Replace("`"server_port`": $markerStandbyPort", "`"server_port`": $standbyPort")
    $text = $text.Replace("`"port`": $markerLocalPort", "`"port`": $localPort").Replace("`"listen_port`": $markerLocalPort", "`"listen_port`": $localPort")
    $text = $text.Replace("127.0.0.1:$markerApiPort", "127.0.0.1:$apiPort")
    $text = $text.Replace("127.0.0.1:$markerProbePort/", "127.0.0.1:$targetPort/")
    # Xray's handler API listens on a port picked when the configs were written.
    $text = [regex]::Replace($text, '"listen":\s*"127\.0\.0\.1:\d+"', "`"listen`": `"127.0.0.1:$handlerPort`"")
    # The cores check their servers every 30 s; every 2 s here, so the test takes seconds.
    $text = [regex]::Replace($text, '"(probeInterval|interval)":\s*"30s"', '"$1": "2s"')
    $cachePath = (Join-Path $work "$label-failover-cache.db") | ConvertTo-Json
    $text = [regex]::Replace($text, '"path":\s*"(?:[^"\\]|\\.)*cache\.db"', { param($m) "`"path`": $cachePath" })
    foreach ($left in @($markerServerPort, $markerStandbyPort, $markerLocalPort, $markerProbePort)) {
        if ($text -match "\b$left\b") { throw "$label failover config still carries marker port $left." }
    }
    if ($text -notmatch '"2s"') { throw "$label failover config has no probe interval to shorten." }
    $clientPath = Join-Path $work "$label-failover-client.json"
    [System.IO.File]::WriteAllText($clientPath, $text)

    Start-Target $targetPort
    $chosenPath = Join-Path $work "$label-chosen.json"
    $standbyPath = Join-Path $work "$label-standby.json"
    New-SsServerConfig $chosenPath $chosenPort $method $password $isXray
    New-SsServerConfig $standbyPath $standbyPort $method $password $isXray
    $extra = if ($isXray) { @() } else { @('-D', "`"$work`"") }
    $chosen = Start-Core $exe (@('run', '-c', "`"$chosenPath`"") + $extra) "$label-chosen"
    Wait-Listening $chosenPort $chosen "$label-chosen"
    $standby = Start-Core $exe (@('run', '-c', "`"$standbyPath`"") + $extra) "$label-standby"
    Wait-Listening $standbyPort $standby "$label-standby"
    $clientProcess = Start-Core $exe (@('run', '-c', "`"$clientPath`"") + $extra) "$label-failover-client"
    Wait-Listening $localPort $clientProcess "$label-failover-client"

    $got = Invoke-Curl $localPort $targetPort $TimeoutSeconds
    if ($got -ne $body) {
        throw "$label failover: expected '$body' before the server stopped, got '$got'.`nclient log: $(Get-CoreLog "$label-failover-client")"
    }

    $chosen.Kill()
    [void]$chosen.WaitForExit(5000)
    $stopped = Get-Date
    $deadline = $stopped.AddSeconds($TimeoutSeconds * 2)
    $got = ''
    while ((Get-Date) -lt $deadline) {
        if ($clientProcess.HasExited) { throw "$label failover: the client core exited.`n$(Get-CoreLog "$label-failover-client")" }
        $got = Invoke-Curl $localPort $targetPort 5
        if ($got -eq $body) { break }
        Start-Sleep -Milliseconds 500
    }
    if ($got -ne $body) {
        throw "$label failover: no answer through the standby within $($TimeoutSeconds * 2) s after the chosen server stopped; last '$got'.`nclient log: $(Get-CoreLog "$label-failover-client")"
    }
    $seconds = [math]::Round(((Get-Date) - $stopped).TotalSeconds, 1)
    Write-Host "ok    $label failover: server :$chosenPort stopped, '$got' came back through standby :$standbyPort after $seconds s, same client core (pid $($clientProcess.Id))"
}

function Stop-Everything {
    foreach ($p in $processes) {
        try { if (-not $p.HasExited) { $p.Kill() } } catch { }
        try { [void]$p.WaitForExit(5000) } catch { }
    }
    $processes.Clear()
    if ($targetStop) { $targetStop.Value = $true }
    if ($targetShell) { try { $targetShell.Stop() } catch { }; try { $targetShell.Dispose() } catch { } }
    if ($targetListener) { try { $targetListener.Stop() } catch { } }
    $script:targetShell = $null
    $script:targetStop = $null
    $script:targetListener = $null
}

$env:XRAY_LOCATION_ASSET = $BinDir
try {
    foreach ($case in @(
            @{ Label = 'xray'; Exe = $xray; Config = 'xray-smoke.json'; IsXray = $true },
            @{ Label = 'sing-box'; Exe = $singbox; Config = 'singbox-smoke.json'; IsXray = $false })) {
        try {
            Test-OneCore $case.Label $case.Exe $case.Exe (Join-Path $Fixtures $case.Config) $case.IsXray
        }
        finally { Stop-Everything }
    }
    foreach ($case in @(
            @{ Label = 'xray'; Exe = $xray; Config = 'xray-failover-smoke.json'; IsXray = $true },
            @{ Label = 'sing-box'; Exe = $singbox; Config = 'singbox-failover-smoke.json'; IsXray = $false })) {
        try {
            Test-Failover $case.Label $case.Exe (Join-Path $Fixtures $case.Config) $case.IsXray
        }
        finally { Stop-Everything }
    }
}
finally {
    Stop-Everything
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host 'Core smoke and failover tests passed for xray and sing-box.'
exit 0
