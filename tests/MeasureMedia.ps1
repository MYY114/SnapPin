# Run only the generated OCR chart and simulated recording. No desktop or camera access.
param([string]$App = 'bin\Release\net48\SnapPin.exe')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $exe = (Resolve-Path -LiteralPath $App).Path
    $tool = (Resolve-Path -LiteralPath (Join-Path (Split-Path -Parent $exe) 'tools\ffmpeg.exe')).Path
    $ocr = Join-Path (Split-Path -Parent $exe) 'tools\ocr\SnapPin.Ocr.exe'
    $checks = (Resolve-Path -LiteralPath '.\tests\bin\Release\net48\Checks.exe').Path
    $dest = Join-Path ([IO.Path]::GetTempPath()) ('SnapPin-Media-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $dest | Out-Null
    foreach ($kind in 'ocr','video') {
        $log = Join-Path $dest "$kind.txt"
        $argsLine = '"{0}" {1} "{2}"' -f $exe,$kind,$dest
        $p = Start-Process -FilePath $checks -ArgumentList $argsLine -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$log.err"
        try {
            $sampleCount = 0
            $combined = 0L
            $worker = 0L
            while (!$p.HasExited) {
                $p.Refresh()
                $children = Get-Process -Name 'SnapPin','SnapPin.Ocr','ffmpeg' -ErrorAction SilentlyContinue |
                    Where-Object { $_.Path -eq $tool -or $_.Path -eq $ocr -or $_.Path -eq $exe }
                $size = 0L
                foreach ($child in $children) { $size += $child.WorkingSet64 }
                $combined = [Math]::Max($combined, [long]($size + $p.WorkingSet64))
                $worker = [Math]::Max($worker, $size)
                $sampleCount++
                Start-Sleep -Milliseconds 25
            }
            $p.WaitForExit()
            if ($p.ExitCode -ne 0) { throw (Get-Content -LiteralPath "$log.err" -Raw) }
            [pscustomobject]@{Case=$kind; Samples=$sampleCount; WorkerMiB=[Math]::Round($worker/1MB,1); CombinedMiB=[Math]::Round($combined/1MB,1); Artifacts=$dest}
        } finally { $p.Dispose() }
    }
} finally { Pop-Location }
