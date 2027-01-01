#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$PublishDir,
    [Parameter(Mandatory)][string]$StageDir,
    [string]$DriverDir = "$PSScriptRoot/files/UWACPIDriver",
    [string]$GcuDir,
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$publish = (Resolve-Path -LiteralPath $PublishDir).Path
$stage = [IO.Path]::GetFullPath($StageDir, $PWD.Path)
if (Test-Path -LiteralPath $stage) { throw "StageDir must be a new directory: $stage" }
$scriptName = if ($GcuDir) { 'install_script.iss' } else { 'install_script_nogcu.iss' }
$script = Join-Path $PSScriptRoot $scriptName
$lines = Get-Content -LiteralPath $script -Encoding utf8
$project = [xml](Get-Content "$root/source/Desktop/MROToolkit.csproj" -Raw)
if (!$Version) { $Version = $project.Project.PropertyGroup.InformationalVersion | Where-Object { $_ } | Select-Object -First 1 }
$build = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $publish 'MROToolkit.dll'))
if (!$Version -or $build.ProductVersion -ne $Version -or $lines -notcontains "AppVersion=$Version" -or
    $lines -notcontains "VersionInfoVersion=$($build.FileVersion)") { throw 'Project, publish and installer versions must match.' }

$inputs = @{}
function Add-InputFile([string]$Relative, [string]$Source) {
    if (!(Test-Path -LiteralPath $Source -PathType Leaf)) { throw "Missing installer input: $Source" }
    $inputs[$Relative] = (Resolve-Path -LiteralPath $Source).Path
}

$driverHashes = @{
    'uwacpidriver.cat' = '27A8C480C1D9CDAA1CE5C4C8C9963C9DF519061CE1476E398E8F6CDAB2BACF6B'
    'UWACPIDriver.inf' = 'ED17FB99B0D9FAB6EB116A603EA34A42B8AA38E1978F128C826F8856B13F5E8E'
    'UWACPIDriver.sys' = '6E360EE4A0C42B2A4EAF46208C1592C87F8CD71ACA2A6C52831A2AD356E61235'
}
$driverTarget = if ($GcuDir) { 'GCU/shared/UWACPIDriver' } else { 'UWACPIDriver' }
foreach ($name in $driverHashes.Keys) {
    $source = Join-Path $DriverDir $name
    Add-InputFile "installer-src/files/$driverTarget/$name" $source
    if ((Get-FileHash -LiteralPath $source).Hash -ne $driverHashes[$name]) { throw "Unexpected UWACPIDriver 10.48.11.331 file: $name" }
}

Add-InputFile "installer-src/$scriptName" $script
Add-InputFile 'installer-src/files/favicon.ico' "$root/source/Desktop/Assets/app.ico"
foreach ($module in 'IntelMSR','LpcACPIEC','LpcIO','RyzenSMU') {
    $path = "PawnIO/MROToolkit.$module.bin"
    Add-InputFile "installer-src/files/$path" "$publish/$path"
}
foreach ($line in $lines) {
    if ($line -notmatch '^Source:\s*"([^"]+)"') { continue }
    $path = $Matches[1].Replace('\','/')
    if ($path.StartsWith('../')) {
        Add-InputFile $path.Substring(3) "$PSScriptRoot/$path"
        continue
    }
    $target = "installer-src/$path"
    if ($inputs.ContainsKey($target) -or $path -in 'files/PawnIO/*','files/UWACPIDriver/*') { continue }
    if ($path -eq 'files/TopLapRGB/*') {
        $componentRoot = Join-Path $publish 'TopLapRGB'
        $components = @(Get-ChildItem -LiteralPath $componentRoot -File -Recurse)
        if (!$components.Count) { throw 'Missing TopLapRGB backend components.' }
        foreach ($component in $components) {
            $relative = [IO.Path]::GetRelativePath($componentRoot, $component.FullName).Replace('\','/')
            Add-InputFile "installer-src/files/TopLapRGB/$relative" $component.FullName
        }
    } elseif ($path -in 'files/usbmmidd_v2/*','files/GCU/logo/Language/*.json') {
        $dir = Split-Path $path
        $files = @(Get-ChildItem -LiteralPath "$PSScriptRoot/$dir" -File -Recurse -Filter (Split-Path $path -Leaf))
        if (!$files.Count) { throw "Missing installer inputs: $path" }
        foreach ($item in $files) {
            Add-InputFile ('installer-src/' + [IO.Path]::GetRelativePath($PSScriptRoot, $item.FullName)) $item.FullName
        }
    } elseif ($path -eq 'files/PresentMon/PresentMon.exe') {
        Add-InputFile $target (Join-Path $publish 'PresentMon/PresentMon.exe')
    } elseif ($path.StartsWith('files/GCU/payload/')) {
        Add-InputFile $target (Join-Path $GcuDir (Split-Path $path -Leaf))
    } elseif ($path -match '^files/(MROToolkit\.(exe|deps\.json|runtimeconfig\.json)|MROToolkit\.GpuWorker\.(exe|deps\.json|runtimeconfig\.json)|MROToolkit\.Gpu(SensorControl|SmiQuery)\.exe|[^/]+\.dll|Language/[^/]+/MROToolkit.*\.dll|Install-PawnIO\.ps1|Fonts/[^/]+\.ttf|Assets/Resources/[^/]+\.png)$') {
        Add-InputFile $target (Join-Path $publish $path.Substring(6))
    } else {
        Add-InputFile $target "$PSScriptRoot/$path"
    }
}

$manifest = foreach ($relative in ($inputs.Keys | Sort-Object)) {
    $destination = Join-Path $stage $relative
    [void][IO.Directory]::CreateDirectory((Split-Path $destination))
    Copy-Item -LiteralPath $inputs[$relative] -Destination $destination
    [ordered]@{ path = $relative.Replace('\','/'); size = (Get-Item -LiteralPath $destination).Length; sha256 = (Get-FileHash -LiteralPath $destination).Hash }
}
[void][IO.Directory]::CreateDirectory("$stage/dist/update")
@{version = $Version; files = $manifest} | ConvertTo-Json -Depth 4 | Set-Content "$stage/inputs.json" -Encoding utf8
Write-Output (Join-Path $stage "installer-src/$scriptName")
