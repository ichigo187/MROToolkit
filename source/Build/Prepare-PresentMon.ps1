param([string]$Target = (Join-Path $PSScriptRoot '../Dependencies/PresentMon/PresentMon.exe'))

$ErrorActionPreference = 'Stop'
$expected = 'B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF'
function Get-PresentMonHash([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    $algorithm = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '') }
    finally { $algorithm.Dispose(); $stream.Dispose() }
}
if ((Test-Path -LiteralPath $Target) -and (Get-PresentMonHash $Target) -eq $expected) { return }
$directory = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Target))
[IO.Directory]::CreateDirectory($directory) | Out-Null
$staged = Join-Path $directory ([Guid]::NewGuid().ToString('N') + '.tmp')
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $client = New-Object Net.WebClient
    try { $client.DownloadFile('https://github.com/GameTechDev/PresentMon/releases/download/v2.6.0/PresentMon-2.6.0-x64.exe', $staged) }
    finally { $client.Dispose() }
    if ((Get-PresentMonHash $staged) -ne $expected) {
        throw 'PresentMon checksum mismatch.'
    }
    try {
        Move-Item -LiteralPath $staged -Destination $Target -Force
    } catch {
        if (!(Test-Path -LiteralPath $Target) -or (Get-PresentMonHash $Target) -ne $expected) { throw }
    }
} finally {
    if (Test-Path -LiteralPath $staged) { Remove-Item -LiteralPath $staged -Force }
}
