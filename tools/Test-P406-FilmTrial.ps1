# #406 measurement, not a pass/fail test: the best clip the real game gives a diver who stays below a fish, chases it, or kills it and films
# the body. One real host process per species; -Hand typical (0.2 s late, 4 degrees unsteady) and clumsy (0.35 s, 8 degrees) are assumed players. Needs tools\Build-P1.ps1 -Integrated.
param([ValidateSet('perfect','typical','clumsy')][string]$Hand = 'perfect', [string[]]$Species = @('sea_bass','tuna','red_snapper','grouper','lanternfish'),
    [string]$Tactics = 'below,chase,shot', [int]$Port = 18960, [int]$AtOnce = 5, [switch]$Picture)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'Builds/P1-Integrated/DeepDiveGame-P1.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Build-P1.ps1 -Integrated calistirin.' }
$run = Join-Path $root ('Logs/P406-film-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $Hand)
New-Item -ItemType Directory -Path $run | Out-Null
$processes = [System.Collections.Generic.List[object]]::new()
try {
    foreach ($name in $Species) {
        while (@($processes | Where-Object { -not $_.HasExited }).Count -ge $AtOnce) { Start-Sleep -Milliseconds 300 }
        $p406Args = @('-batchmode', '-p411-dev-lobby', '-p406-film', $name, '-p406-tactics', $Tactics, '-p406-port', ($Port + $processes.Count),
            '-p1-report', ('"{0}"' -f (Join-Path $run ($name + '.json'))), '-logFile', ('"{0}"' -f (Join-Path $run ($name + '.log'))))
        if ($Hand -eq 'typical') { $p406Args += @('-p406-late', '0.2', '-p406-shake', '4') }
        elseif ($Hand -eq 'clumsy') { $p406Args += @('-p406-late', '0.35', '-p406-shake', '8') }
        if ($Picture) { $p406Args += @('-screen-width', '1280', '-screen-height', '720', '-screen-fullscreen', '0', '-p406-shot', ('"{0}"' -f (Join-Path $run $name))) }
        else { $p406Args += '-nographics' }
        $processes.Add((Start-Process -FilePath $exe -ArgumentList $p406Args -WindowStyle Hidden -PassThru))
    }
    $deadline = (Get-Date).AddSeconds(190)
    while (@($processes | Where-Object { -not $_.HasExited }).Count -gt 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }
} finally { foreach ($p in $processes) { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } }

$rows = foreach ($name in $Species) {
    $file = Join-Path $run ($name + '.json')
    if (-not (Test-Path -LiteralPath $file)) { Write-Warning "$name rapor yok"; continue }
    $r = Get-Content -Raw -LiteralPath $file | ConvertFrom-Json
    if (-not $r.done) { Write-Warning "$name yarim: $($r.error)" }
    foreach ($t in $r.takes) {
        [pscustomobject]@{ species=$t.species; tactic=$t.tactic; hand=$Hand; camera=$r.cameraTier; quality=$t.quality; claim=$t.claimQuality; score=[math]::Round($t.score,3)
            validSeconds=[math]::Round($t.validSeconds,1); seconds=[math]::Round($t.seconds,1); meanDistance=[math]::Round($t.meanDistance,2)
            fleeingShare=[math]::Round($t.fleeingShare,2); turnsPerSecond=[math]::Round($t.turnsPerSecond,1); fishTravelled=[math]::Round($t.fishTravelled,1); fishDead=$t.fishDead; reason=$t.lastReason; fish=$t.fish }
    }
}
$failed = foreach ($name in $Species) { $f = Join-Path $run ($name + '.json'); if (Test-Path -LiteralPath $f) { $d = (Get-Content -Raw -LiteralPath $f | ConvertFrom-Json).failed; if ($d.happened) { $d } } }
if ($failed) { $failed | Format-List | Out-String | Write-Host }   # -Tactics chase,blackout: what one dive without air costs
$rows | Export-Csv -LiteralPath (Join-Path $run 'takes.csv') -NoTypeInformation -Encoding UTF8
$rows | Format-Table species, tactic, quality, claim, score, validSeconds, seconds, meanDistance, turnsPerSecond, fishTravelled, reason -AutoSize | Out-String -Width 200 | Write-Host
Write-Host "Run: $run"
