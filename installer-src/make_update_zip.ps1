# 构建「增量更新包」：把指定文件 + manifest.json 打进 zip。
#
# manifest.json 格式（更新器校验用）：
# { "version": "0.1.1alpha15", "files": [ { "path": "MROToolkit.dll", "sha256": "<hex>", "size": 123456 }, ... ] }
# 更新器会逐条核对：同名条目必须存在且字节数一致，否则报「更新包文件缺失或大小不符」。
# 传入 -VersionJsonOutput 时，会在 zip 生成后另外写出独立 Release 资产 version.json，
# 其中记录版本、更新包名称、大小、SHA-256 与程序文件版本。
#
# 用法：
# pwsh -File installer-src\make_update_zip.ps1 -SourceDir local-only\build\publish `
# -Output dist\update\MRT-0.1.1alpha15-update.zip `
# -Files MROToolkit.dll,MROToolkit.Core.dll -ExtraFiles dist\update\更新说明.txt
param(
    [Parameter(Mandatory = $true)][string]$SourceDir,
    [Parameter(Mandatory = $true)][string]$Output,
    [Parameter(Mandatory = $true)]$Files,
    $ExtraFiles = @(),
    [string]$Version = '',
    [string]$Tag = '',
    [string]$VersionJsonOutput = ''
)

$ErrorActionPreference = 'Stop'

function Split-ParamList($value) {
    $out = @()
    foreach ($item in @($value)) {
        foreach ($part in ($item -split '[,\s]+')) {
            $t = $part.Trim()
            if ($t) { $out += $t }
        }
    }
    return $out
}

$Files = @(Split-ParamList $Files | ForEach-Object { $_.Replace('\', '/') })
if ($Files -contains 'MROToolkit.dll') {
    foreach ($image in 'Assets/Resources/qrcode1.png','Assets/Resources/qrcode2.png') {
        if ($Files -notcontains $image) { $Files += $image }
    }
}
if ($Files -contains 'MROToolkit.dll' -or $Files -contains 'MROToolkit.Core.dll') {
    foreach ($workerFile in 'MROToolkit.GpuWorker.exe','MROToolkit.GpuWorker.dll','MROToolkit.GpuWorker.deps.json','MROToolkit.GpuWorker.runtimeconfig.json') {
        if ($Files -notcontains $workerFile) { $Files += $workerFile }
    }
}
$ExtraFiles = Split-ParamList $ExtraFiles
if ($null -eq $Version) { $Version = '' } else { $Version = $Version.Trim() }
if ($null -eq $Tag) { $Tag = '' } else { $Tag = $Tag.Trim() }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$Output = [System.IO.Path]::GetFullPath($Output)
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("lm-upd-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null

function Copy-Checked([string]$fullPath, [string]$entryName) {
    if (-not (Test-Path -LiteralPath $fullPath)) { throw "缺少文件：$fullPath" }
    $dest = Join-Path $tmp $entryName
    $dir = Split-Path -Parent $dest
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    Copy-Item -LiteralPath $fullPath -Destination $dest -Force
}

$manifestFiles = @()
foreach ($name in $Files) {
    Copy-Checked (Join-Path $SourceDir $name) $name
    $item = Get-Item -LiteralPath (Join-Path $SourceDir $name)
    $sha = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $manifestFiles += [ordered]@{ path = ($name -replace '\\', '/'); sha256 = $sha; size = [long]$item.Length }
}

foreach ($extra in $ExtraFiles) {
    $entryName = Split-Path -Leaf $extra
    Copy-Checked $extra $entryName
}

$manifest = [ordered]@{}
if ($Version.Length -gt 0) { $manifest['version'] = $Version }
$manifest['generated'] = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
$manifest['files'] = $manifestFiles
$manifestJson = $manifest | ConvertTo-Json -Depth 5
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText((Join-Path $tmp 'manifest.json'), $manifestJson, $utf8NoBom)

if (Test-Path -LiteralPath $Output) { Remove-Item -LiteralPath $Output -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($tmp, $Output, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item -LiteralPath $tmp -Recurse -Force

if ($VersionJsonOutput.Length -gt 0) {
    if ($Version.Length -eq 0) { throw '生成 version.json 需要 -Version' }
    $versionJsonOutputPath = [System.IO.Path]::GetFullPath($VersionJsonOutput)
    $versionJsonDir = Split-Path -Parent $versionJsonOutputPath
    if ($versionJsonDir -and -not (Test-Path -LiteralPath $versionJsonDir)) {
        New-Item -ItemType Directory -Path $versionJsonDir -Force | Out-Null
    }
    $zipItem = Get-Item -LiteralPath $Output
    $zipSha = (Get-FileHash -LiteralPath $zipItem.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $fileVersion = ''
    $informationalVersion = ''
    $dllPath = Join-Path $SourceDir 'MROToolkit.dll'
    if (Test-Path -LiteralPath $dllPath) {
        $info = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dllPath)
        $fileVersion = $info.FileVersion
        $informationalVersion = $info.ProductVersion
    }
    $versionMetadata = [ordered]@{ version = $Version }
    if ($Tag.Length -gt 0) { $versionMetadata['tag'] = $Tag }
    $versionMetadata['artifact'] = [ordered]@{
        name = $zipItem.Name
        size = [long]$zipItem.Length
        sha256 = $zipSha
    }
    $versionMetadata['app'] = [ordered]@{
        fileVersion = $fileVersion
        informationalVersion = $informationalVersion
    }
    [System.IO.File]::WriteAllText($versionJsonOutputPath, ($versionMetadata | ConvertTo-Json -Depth 5), $utf8NoBom)
}

Write-Output ("[update-zip] " + (Split-Path -Leaf $Output))
foreach ($f in $manifestFiles) {
    Write-Output ("  {0}  size={1}  sha256={2}" -f $f.path, $f.size, $f.sha256.Substring(0, 16))
}
if ($VersionJsonOutput.Length -gt 0) {
    Write-Output ("[version-json] " + (Split-Path -Leaf $VersionJsonOutput))
}
