<#
    Checks that SvoRay's light and dark colours stay in step.

    SvoRayAdaptivePalette.cs holds the colours as one record, SvoRayColorSet, with two instances:
        public static SvoRayColorSet Dark { get; } = new() { Name = ..., ... };
        public static SvoRayColorSet Light { get; } = new() { Name = ..., ... };
    SvoRayAdaptivePalette exposes each colour of the set in use (public Color Name => _colors.Name),
    and brushes bind to those properties by name - SvoRayPalette's in code, the SvoRay.Brush.* keys
    and a few others in XAML. A binding to a name that does not exist fails silently at runtime
    (the brush keeps its first colour), and a colour missing from one set is transparent there.
    This script fails when:
      - a Color property of SvoRayColorSet is not given in both Dark and Light;
      - a XAML brush binds to a SvoRayAdaptivePalette property that does not exist;
      - a view or dictionary uses a SvoRay.Brush.* key that SvoRayTheme.xaml does not define.

    Run from the repository root:  powershell -File tools/Check-SvoRayAdaptivePalette.ps1
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$wpf = Join-Path $root 'src/v2rayN'
$palettePath = Join-Path $wpf 'Common/SvoRayAdaptivePalette.cs'
$themePath = Join-Path $wpf 'Resources/SvoRayTheme.xaml'
$failures = New-Object System.Collections.Generic.List[string]

$palette = Get-Content -Raw -Encoding UTF8 $palettePath

# 1. Every colour of the set is given in both themes.
$setBody = [regex]::Match($palette, 'public sealed record SvoRayColorSet\s*\{(.*?)\n\}', 'Singleline').Groups[1].Value
$setColors = New-Object System.Collections.Generic.HashSet[string]
foreach ($m in [regex]::Matches($setBody, 'public\s+Color\s+(\w+)\s*\{\s*get;\s*init;\s*\}')) {
    [void]$setColors.Add($m.Groups[1].Value)
}
if ($setColors.Count -eq 0) {
    $failures.Add('No Color properties found in SvoRayColorSet.')
}
foreach ($theme in 'Dark', 'Light') {
    $init = [regex]::Match($setBody, "public static SvoRayColorSet $theme \{ get; \} = new\(\)\s*\{(.*?)\};", 'Singleline').Groups[1].Value
    if (-not $init) {
        $failures.Add("SvoRayColorSet.$theme not found.")
        continue
    }
    $given = New-Object System.Collections.Generic.HashSet[string]
    foreach ($m in [regex]::Matches($init, '(\w+)\s*=')) {
        [void]$given.Add($m.Groups[1].Value)
    }
    foreach ($name in $setColors) {
        if (-not $given.Contains($name)) {
            $failures.Add("SvoRayColorSet.$theme does not give '$name'.")
        }
    }
}

# 2. Every XAML binding to the palette names one of its colours.
$adaptiveBody = [regex]::Match($palette, 'public sealed class SvoRayAdaptivePalette(.*)', 'Singleline').Groups[1].Value
$names = New-Object System.Collections.Generic.HashSet[string]
foreach ($m in [regex]::Matches($adaptiveBody, 'public\s+Color\s+(\w+)\s*=>')) {
    [void]$names.Add($m.Groups[1].Value)
}
foreach ($name in $setColors) {
    if (-not $names.Contains($name)) {
        $failures.Add("SvoRayAdaptivePalette does not expose '$name' of SvoRayColorSet.")
    }
}
$bindingPattern = 'Binding\s+(\w+),\s*Source=\{x:Static\s+common:SvoRayAdaptivePalette\.Current\}'
$bound = New-Object System.Collections.Generic.HashSet[string]
$xamlFiles = Get-ChildItem -Recurse -Filter *.xaml -Path (Join-Path $wpf 'Views'), (Join-Path $wpf 'Resources')
foreach ($file in $xamlFiles) {
    $text = Get-Content -Raw -Encoding UTF8 $file.FullName
    foreach ($m in [regex]::Matches($text, $bindingPattern)) {
        $name = $m.Groups[1].Value
        [void]$bound.Add($name)
        if (-not $names.Contains($name)) {
            $failures.Add("$($file.Name) binds to '$name', which SvoRayAdaptivePalette does not have.")
        }
    }
}

# 3. Every SvoRay.Brush.* key in use is defined in SvoRayTheme.xaml.
$theme = Get-Content -Raw -Encoding UTF8 $themePath
$defined = New-Object System.Collections.Generic.HashSet[string]
foreach ($m in [regex]::Matches($theme, 'x:Key="(SvoRay\.Brush\.\w+)"')) {
    [void]$defined.Add($m.Groups[1].Value)
}
foreach ($file in $xamlFiles) {
    $text = Get-Content -Raw -Encoding UTF8 $file.FullName
    foreach ($m in [regex]::Matches($text, '(?:Dynamic|Static)Resource\s+(SvoRay\.Brush\.\w+)')) {
        if (-not $defined.Contains($m.Groups[1].Value)) {
            $failures.Add("$($file.Name) uses $($m.Groups[1].Value), which SvoRayTheme.xaml does not define.")
        }
    }
}

Write-Host "Theme colours: $($setColors.Count), palette colours: $($names.Count), bound in XAML: $($bound.Count), SvoRay.Brush keys: $($defined.Count)"
if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "FAIL: $_" }
    exit 1
}
Write-Host 'OK: every colour has both sides and every binding and key resolves.'
