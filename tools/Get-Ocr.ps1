# Restore the two pre-trained mobile models and the CPU-only Windows x64 runtime.
# These wheels are data archives. No Python installation or execution is needed.
param([string]$Cache = '')
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dest = Join-Path $PSScriptRoot '..\OcrWorker\assets'
New-Item -ItemType Directory -Path $dest -Force | Out-Null

function Restore-OcrFiles([string]$name, [string]$url, [string]$digest, [hashtable]$files) {
    $temp = Join-Path ([IO.Path]::GetTempPath()) ('snappin-ocr-' + [guid]::NewGuid().ToString('N') + '.zip')
    try {
        if ($Cache) { $path = Join-Path $Cache $name }
        else {
            $path = $temp
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $path
        }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $digest) { throw "Unexpected SHA-256 for $name" }
        $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $path).Path)
        try {
            foreach ($key in $files.Keys) {
                $entry = $archive.GetEntry($key)
                if (!$entry) { throw "Missing archive entry $key" }
                $target = Join-Path $dest $files[$key]
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$target,$true)
            }
        } finally { $archive.Dispose() }
    } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force } }
}

Restore-OcrFiles 'rapid.zip' 'https://files.pythonhosted.org/packages/ba/12/1e5497183bdbe782dbb91bad1d0d2297dba4d2831b2652657f7517bfc6df/rapidocr_onnxruntime-1.4.4-py3-none-any.whl' '971d7d5f223a7a808662229df1ef69893809d8457d834e6373d3854bc1782cbf' @{
    'rapidocr_onnxruntime/models/ch_PP-OCRv4_det_infer.onnx' = 'ch_PP-OCRv4_det_infer.onnx'
    'rapidocr_onnxruntime/models/ch_PP-OCRv4_rec_infer.onnx' = 'ch_PP-OCRv4_rec_infer.onnx'
}
Restore-OcrFiles 'ort.zip' 'https://files.pythonhosted.org/packages/5d/54/7139d463bb0a312890c9a5db87d7815d4a8cce9e6f5f28d04f0b55fcb160/onnxruntime-1.22.1-cp312-cp312-win_amd64.whl' '6a64291d57ea966a245f749eb970f4fa05a64d26672e05a83fdb5db6b7d62f87' @{
    'onnxruntime/capi/onnxruntime.dll' = 'onnxruntime.dll'
    'onnxruntime/capi/onnxruntime_providers_shared.dll' = 'onnxruntime_providers_shared.dll'
    'onnxruntime/LICENSE' = 'ONNXRuntime-LICENSE.txt'
    'onnxruntime/ThirdPartyNotices.txt' = 'ThirdPartyNotices.txt'
}
Write-Output 'Offline OCR assets verified and extracted.'
