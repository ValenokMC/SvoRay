# Checks build\Get-ReleaseNotes.ps1, which writes the notes of a release: the hand-written Russian
# file when there is one, otherwise the CHANGELOG section with a bilingual (English and Russian)
# fixed text around it. Made-up checkouts in a temp folder. Plain PowerShell: runs in pwsh and
# Windows PowerShell. CI runs it; by hand: .\build\tests\Get-ReleaseNotes.Tests.ps1

$ErrorActionPreference = 'Stop'
$script = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Get-ReleaseNotes.ps1'))
$failures = 0

function Test-That([string]$Name, [bool]$Condition) {
    if ($Condition) { Write-Host "ok   $Name" }
    else { Write-Host "FAIL $Name"; $script:failures++ }
}

$root = Join-Path ([IO.Path]::GetTempPath()) ("svoray-notes-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $root 'docs') -Force | Out-Null
try {
    $changelog = "# Changelog`n`n## Unreleased`n`n## 1.2.3 $([char]0x2014) 2026-01-01`n`n### Added`n- A thing`n`n## 1.2.2`n- Older`n"
    [IO.File]::WriteAllText((Join-Path $root 'CHANGELOG.md'), $changelog)

    $out = Join-Path $root 'out1.md'
    & $script -Version '1.2.3' -OutFile $out -Root $root
    $text = [IO.File]::ReadAllText($out, [Text.Encoding]::UTF8)
    Test-That 'the CHANGELOG section is used' ($text.Contains('- A thing') -and -not $text.Contains('Older'))
    Test-That 'the fixed text is in English' ($text.Contains('SvoRay offers this update by itself'))
    Test-That 'the fixed text is in Russian too' ($text.Contains([string][char]0x041A + 'онтрольные суммы'))

    [IO.File]::WriteAllText((Join-Path $root 'CHANGELOG.md'), "## 1.2.3`n`n## 1.2.2`n- Older`n")
    $out = Join-Path $root 'out2.md'
    & $script -Version '1.2.3' -OutFile $out -Root $root
    $text = [IO.File]::ReadAllText($out, [Text.Encoding]::UTF8)
    Test-That 'an empty section gets a bilingual maintenance line' (
        $text.Contains('Core and maintenance update.') -and $text.Contains('Обновление ядер'))

    [IO.File]::WriteAllText((Join-Path $root 'docs\RELEASE_NOTES_1.2.3_RU.md'), 'Written by hand')
    $out = Join-Path $root 'out3.md'
    & $script -Version '1.2.3' -OutFile $out -Root $root
    Test-That 'a hand-written file wins' ((Get-Content -LiteralPath $out -Raw).Trim() -eq 'Written by hand')
}
finally {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures -gt 0) { Write-Host "$failures check(s) failed."; exit 1 }
Write-Host 'All checks passed.'
