# #362: iki gercek surec. Misafir yalniz kafa kamerasina sahiptir, onunla ceker ve ayni cekimde zipkin atar; host ekip arkadasinin gozunden bakar.
# Zincirin geri kalani (guvenli donus, gercek klip, oynatilabilirlik) mevcut -p3-record / -p4-media-product kosusudur. Once: tools/Build-P1.ps1 -Integrated
param([int]$Port = 19362)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'Builds/P1-Integrated/DeepDiveGame-P1.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Build-P1.ps1 -Integrated calistirin.' }
$run = Join-Path $root ('Logs/P362-head-camera-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $run | Out-Null
$processes = @()
function Start-Role([string]$name, [string]$mode, [string[]]$screen) {
    $a = @('-batchmode', '-p1-integrated', $mode, '-p1-count', '2', '-p1-port', $Port, '-p3-record', '1', '-p4-media-product', '1',
        '-p1-report', ('"{0}"' -f (Join-Path $run "$name.json")), '-logFile', ('"{0}"' -f (Join-Path $run "$name.log")),
        '-p362-head', ('"{0}"' -f (Join-Path $run "$name-view"))) + $screen
    [pscustomobject]@{ Name = $name; Process = (Start-Process -FilePath $exe -ArgumentList $a -WindowStyle Hidden -PassThru) }
}
try {
    # The host renders: the real clip and the crew's pictures need a graphics device.
    $processes += Start-Role 'host' 'host' @('-screen-width', '960', '-screen-height', '540', '-screen-fullscreen', '0')
    Start-Sleep -Seconds 2
    $processes += Start-Role 'guest' 'client' @('-nographics')
    $end = (Get-Date).AddSeconds(130)
    while (@($processes | Where-Object { -not $_.Process.HasExited }).Count -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 500 }

    $bad = @()
    foreach ($p in $processes) {
        $file = Join-Path $run "$($p.Name).json"
        if (-not $p.Process.HasExited) { $bad += "$($p.Name): sure doldu"; continue }
        if (-not (Test-Path -LiteralPath $file)) { $bad += "$($p.Name): rapor yok"; continue }
        $r = Get-Content -Raw -LiteralPath $file | ConvertFrom-Json
        if (-not $r.passed) { $bad += "$($p.Name): $($r.errors -join ', ') $($r.reason)" }
    }
    $seen = Join-Path $run 'host-view/head-camera.json'
    if (-not (Test-Path -LiteralPath $seen)) { $bad += 'host misafirin kafa kamerasini hic gormedi' }
    else {
        $s = Get-Content -Raw -LiteralPath $seen | ConvertFrom-Json
        $s | Format-List | Out-String | Write-Output
        foreach ($k in 'worn', 'noHandCamera', 'lampOffBefore', 'lampOnWhileFilming', 'lampOffAfter', 'harpoonHeldWhileFilming', 'fishShotWhileFilming') { if (-not $s.$k) { $bad += "$k saglanmadi" } }
        if ($s.width -gt 0.5 -or $s.headGap -gt 0.35) { $bad += "kamera kafada degil: genislik $($s.width) m, uzaklik $($s.headGap) m" }
    }
    if (-not (Select-String -LiteralPath (Join-Path $run 'host.log') -SimpleMatch 'P4_MEDIA_PRODUCT_OK' -Quiet)) { $bad += 'gercek klip olusmadi' }
    if (Select-String -Path (Join-Path $run '*.log') -Pattern '^\w*Exception:' -Quiet) { $bad += 'gunlukte exception var' }
    Write-Output "Rapor: $run"
    if ($bad.Count) { throw ($bad -join '; ') }
    Write-Output 'P362_HEAD_CAMERA_PASS'
} finally { $processes | Where-Object { -not $_.Process.HasExited } | ForEach-Object { Stop-Process -Id $_.Process.Id -Force } }
