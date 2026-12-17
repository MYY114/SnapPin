# Pinned 64-bit FFmpeg CLI for recording. No Python installation needed.
param([string]$WheelPath)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'ffmpeg.exe'
$exeHash = '2CE797A0F88D7F067180338FB227F7B1928EA727BD9A4D7A1D022F7C52AF71A3'
$wheelHash = '02FA47C83703C37DF6BFE4896AAB339013F62BF02C5EBF2DCE6DA56AF04FFC0A'
if (Test-Path -LiteralPath $exe) {
    if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $exeHash) {
        throw 'A different ffmpeg.exe already exists. Move it aside before fetching the pinned build.'
    }
    Write-Output 'FFmpeg verified.'
    return
}
$id = [guid]::NewGuid().ToString('N')
$download = Join-Path ([IO.Path]::GetTempPath()) "SnapPin-$id.whl"
$part = Join-Path $PSScriptRoot "ffmpeg-$id.tmp"
try {
    if (!$WheelPath) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $metadata = Invoke-RestMethod -Uri 'https://pypi.org/pypi/imageio-ffmpeg/0.6.0/json'
        $wheel = $metadata.urls | Where-Object { $_.filename -eq 'imageio_ffmpeg-0.6.0-py3-none-win_amd64.whl' }
        if (!$wheel -or $wheel.digests.sha256 -ne $wheelHash) { throw 'Unexpected wheel metadata.' }
        Invoke-WebRequest -UseBasicParsing -Uri $wheel.url -OutFile $download
        $WheelPath = $download
    }
    if ((Get-FileHash -LiteralPath $WheelPath -Algorithm SHA256).Hash -ne $wheelHash) { throw 'Wheel hash mismatch.' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $WheelPath).Path)
    try {
        $entry = $archive.GetEntry('imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v7.1.exe')
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $part)
    } finally { $archive.Dispose() }
    if ((Get-FileHash -LiteralPath $part -Algorithm SHA256).Hash -ne $exeHash) { throw 'Encoder hash mismatch.' }
    Move-Item -LiteralPath $part -Destination $exe
    Write-Output 'Verified FFmpeg 7.1 (Windows x64).'
} finally {
    foreach ($temp in $part,$download) {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force }
    }
}
