param([ValidateSet(1,2,4)][int]$Players = 2, [int]$Port = 19777, [string]$BuildPath = '', [switch]$Render, [switch]$Perf, [switch]$PerfProfile, [switch]$DockRush, [switch]$DockFixed, [switch]$DockReverse, [switch]$ManualHelm, [switch]$HelmDisconnect, [switch]$AnchorDive, [string]$CampaignSeed = '')
$ErrorActionPreference = 'Stop'
if ($HelmDisconnect) { $ManualHelm = $true }
$worldRoot = Split-Path -Parent $PSScriptRoot
$worldIsWindows = $env:OS -eq 'Windows_NT'
if ($BuildPath) { $worldBuild = $BuildPath }
elseif ($worldIsWindows) { $worldBuild = Join-Path $worldRoot 'Builds/P1-Integrated/DeepDiveGame-P1.exe' }
else { $worldBuild = Join-Path $worldRoot 'Builds/P1-Integrated/DeepDiveGame-P1.x86_64' }
if (-not (Test-Path -LiteralPath $worldBuild)) { throw "Integrated player missing: $worldBuild" }
$worldRun = Join-Path $worldRoot ('Logs/P46-world-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $Players)
New-Item -ItemType Directory -Path $worldRun | Out-Null
if ($ManualHelm -or $AnchorDive) {
    if ($Players -ne 4) { throw 'The manual helm and anchor-dive checks require four players (four-player campaign seed).' }
    if (-not $CampaignSeed) { $CampaignSeed = Join-Path $worldRoot 'docs/reports/evidence/p170-product/four-player0.json.campaign.json' }
    Copy-Item -LiteralPath $CampaignSeed -Destination (Join-Path $worldRun 'player0.json.campaign.json')
}
$worldProcesses = @()
try {
    for ($worldSlot = 0; $worldSlot -lt $Players; $worldSlot++) {
        $worldReport = Join-Path $worldRun ("player$worldSlot.json")
        $worldLog = Join-Path $worldRun ("player$worldSlot.log")
        # #327: -Perf renders every process at 1280x720 and turns on the frame sampler (VSync off, uncapped: a labelled measurement fixture).
        $worldGraphics = if ($Perf) { @('-screen-width', '1280', '-screen-height', '720', '-screen-fullscreen', '0', '-p327-perf', 1, '-p327-uncap', 1) }
            elseif ($worldIsWindows -and -not $Render) { @('-nographics') }
            else { @('-screen-width', '320', '-screen-height', '200', '-screen-fullscreen', '0') }
        # -batchmode players draw nothing (GPU and render-thread time stay 0), so a -Perf run is a real visible window.
        $worldArgs = @(if (-not $Perf) { '-batchmode' }) + $worldGraphics + @('-p46-world-role', $(if ($worldSlot -eq 0) {'host'} else {'client'}),
            '-p46-world-count', $Players, '-p46-world-slot', $worldSlot, '-p46-world-port', $Port, '-p46-mute', 1,
            '-p1-report', ('"{0}"' -f $worldReport), '-logFile', ('"{0}"' -f $worldLog))
        if ($DockRush) { $worldArgs += @('-p326-dock-rush', 1) }
        if ($DockFixed) { $worldArgs += @('-p326-dock-fixed', 1) }
        if ($DockReverse) { $worldArgs += @('-p326-dock-reverse', 1) }
        if ($ManualHelm -and -not $AnchorDive) { $worldArgs += @('-p411-helm-check', 1) }
        if ($AnchorDive) { $worldArgs += @('-p361-anchor-dive', 1) }   # #361: anchor, dive from the boat, back aboard, two spots
        if ($HelmDisconnect) { $worldArgs += @('-p411-helm-disconnect', 1) }
        # #327: -PerfProfile also writes the host's development-player profiler capture (Unity's own .raw) for P327ProfileDigest.
        if ($PerfProfile -and $worldSlot -eq 0) { $worldArgs += @('-profiler-enable', '-profiler-log-file', ('"{0}"' -f (Join-Path $worldRun 'player0.raw')), '-profiler-maxusedmemory', '1073741824') }
        if ($worldIsWindows -and $Perf) { $worldProcess = Start-Process -FilePath $worldBuild -ArgumentList $worldArgs -PassThru }
        elseif ($worldIsWindows) { $worldProcess = Start-Process -FilePath $worldBuild -ArgumentList $worldArgs -WindowStyle Hidden -PassThru }
        else { $worldProcess = Start-Process -FilePath $worldBuild -ArgumentList $worldArgs -PassThru }
        $worldProcesses += [pscustomobject]@{Process=$worldProcess; Report=$worldReport; Slot=$worldSlot}
        # Reserve admission slots in a known order; this is not an actor position fixture.
        $worldConnectLimit = (Get-Date).AddSeconds(18)
        do {
            Start-Sleep -Milliseconds 200
            $worldConnected = Select-String -LiteralPath $worldLog -SimpleMatch "P1_CONNECTED id=$worldSlot" -Quiet -ErrorAction SilentlyContinue
        } while (-not $worldConnected -and -not $worldProcess.HasExited -and (Get-Date) -lt $worldConnectLimit)
        if (-not $worldConnected) { throw "Player $worldSlot did not connect. $worldLog" }
    }
    $worldLimit = (Get-Date).AddSeconds($(if ($AnchorDive) { 500 } else { 240 }))
    while (@($worldProcesses | Where-Object {-not $_.Process.HasExited}).Count -gt 0 -and (Get-Date) -lt $worldLimit) {
        Start-Sleep -Milliseconds 500
    }
    $worldFailures = @()
    foreach ($worldEntry in $worldProcesses) {
        if (-not (Test-Path -LiteralPath $worldEntry.Report)) { $worldFailures += "Player $($worldEntry.Slot): missing report"; continue }
        $worldResult = Get-Content -LiteralPath $worldEntry.Report -Raw | ConvertFrom-Json
        [pscustomobject]@{Player=$worldEntry.Slot; Passed=$worldResult.passed; Players=$worldResult.players;
            WorldLoads=$worldResult.worldLoads; Distance=$worldResult.distance; Step=$worldResult.completedStep;
            Errors=($worldResult.errors -join '; ')}
        if (-not $worldResult.passed -or $worldEntry.Process.ExitCode -ne 0) { $worldFailures += "Player $($worldEntry.Slot): $($worldResult.errors -join '; ')" }
    }
    Write-Output "Evidence: $worldRun"
    if ($worldFailures.Count -gt 0) { throw ($worldFailures -join "`n") }
    if ($AnchorDive) {
        $anchorReports = @($worldProcesses | ForEach-Object { Get-Content -LiteralPath $_.Report -Raw | ConvertFrom-Json })
        if (@($anchorReports | Where-Object anchorRejectSeen).Count -lt 1) { throw 'The helm was not refused while a diver was still outside.' }
        if (@($anchorReports | Where-Object { $_.anchorCaught -and $_.anchorPaidOnce }).Count -ne 1) { throw 'Expected one diver with a real catch at anchor, sold ashore and paid once.' }
        # The reopened campaign keeps the same sale: a fresh host restores it and reads the same sold captures and balance.
        $anchorHost = $anchorReports[0]
        $anchorReloadReport = Join-Path $worldRun 'anchor-reload.json'
        Copy-Item -LiteralPath (Join-Path $worldRun 'player0.json.campaign.json') -Destination ($anchorReloadReport + '.campaign.json')
        $anchorReloadArgs = @('-batchmode') + $(if ($worldIsWindows -and -not $Render) { @('-nographics') } else { @('-screen-width', '320', '-screen-height', '200', '-screen-fullscreen', '0') }) +
            @('-p46-world-role', 'host', '-p46-world-count', 1, '-p46-world-slot', 0, '-p46-world-port', ($Port + 2), '-p361-anchor-reload', 1, '-p46-mute', 1,
              '-p1-report', ('"{0}"' -f $anchorReloadReport), '-logFile', ('"{0}"' -f (Join-Path $worldRun 'anchor-reload.log')))
        if ($worldIsWindows) { $anchorReload = Start-Process -FilePath $worldBuild -ArgumentList $anchorReloadArgs -WindowStyle Hidden -PassThru }
        else { $anchorReload = Start-Process -FilePath $worldBuild -ArgumentList $anchorReloadArgs -PassThru }
        if (-not $anchorReload.WaitForExit(60000)) { Stop-Process -Id $anchorReload.Id -Force; throw 'Anchor reload process timed out.' }
        $anchorReopened = Get-Content -LiteralPath $anchorReloadReport -Raw | ConvertFrom-Json
        if (-not $anchorReopened.passed) { throw ('Anchor reload failed: ' + ($anchorReopened.errors -join '; ')) }
        if (($anchorReopened.anchorSoldIds -join ',') -ne ($anchorHost.anchorSoldIds -join ',') -or $anchorReopened.anchorBalance -ne $anchorHost.anchorBalance) {
            throw ("Reopened campaign differs: sold=" + ($anchorReopened.anchorSoldIds -join ',') + " balance=" + $anchorReopened.anchorBalance +
                   " vs run sold=" + ($anchorHost.anchorSoldIds -join ',') + " balance=" + $anchorHost.anchorBalance)
        }
        Write-Output ('Anchor dive PASS: sites=' + $anchorHost.anchorSites + ' maxDrift=' + (($anchorReports | ForEach-Object anchorMaxDrift | Measure-Object -Maximum).Maximum) +
            ' sold=' + $anchorHost.anchorSoldIds.Count + ' balance=' + $anchorHost.anchorBalance + ' reopened: same sale and balance')
        return
    }
    if ($ManualHelm) {
        $helmReports = @($worldProcesses | ForEach-Object { Get-Content -LiteralPath $_.Report -Raw | ConvertFrom-Json })
        if ($HelmDisconnect) {
            if (@($helmReports | Where-Object helmDisconnected).Count -ne 1 -or
                @($helmReports | Where-Object helmRecovered).Count -ne 3) {
                throw 'Expected one real driver disconnect and three observations of the recovered helm.'
            }
        } elseif (@($helmReports | Where-Object { $_.helmStops.Count -eq 3 -and $_.helmStopped }).Count -ne 1) {
            throw 'Expected one driver report with three stops and a verified input expiry.'
        }
        return
    }
    # A fresh process restores the same campaign's day/summary and enters the home world.
    $worldHost = Get-Content -LiteralPath (Join-Path $worldRun 'player0.json') -Raw | ConvertFrom-Json
    $worldReloadReport = Join-Path $worldRun 'reload.json'
    Copy-Item -LiteralPath (Join-Path $worldRun 'player0.json.campaign.json') -Destination ($worldReloadReport + '.campaign.json')
    $worldReloadGraphics = if ($worldIsWindows -and -not $Render) { @('-nographics') }
        else { @('-screen-width', '320', '-screen-height', '200', '-screen-fullscreen', '0') }
    $worldReloadArgs = @('-batchmode') + $worldReloadGraphics + @('-p46-world-role', 'host', '-p46-world-count', 1,
        '-p46-world-slot', 0, '-p46-world-port', ($Port + 1), '-p46-world-reload-day', $worldHost.morningDay, '-p46-mute', 1,
        '-p1-report', ('"{0}"' -f $worldReloadReport), '-logFile', ('"{0}"' -f (Join-Path $worldRun 'reload.log')))
    if ($worldIsWindows) { $worldReloadProcess = Start-Process -FilePath $worldBuild -ArgumentList $worldReloadArgs -WindowStyle Hidden -PassThru }
    else { $worldReloadProcess = Start-Process -FilePath $worldBuild -ArgumentList $worldReloadArgs -PassThru }
    $worldProcesses += [pscustomobject]@{Process=$worldReloadProcess; Report=$worldReloadReport; Slot='reload'}
    if (-not $worldReloadProcess.WaitForExit(45000)) { throw 'Reload process timed out.' }
    if (-not (Test-Path -LiteralPath $worldReloadReport)) { throw 'Reload report missing.' }
    $worldReload = Get-Content -LiteralPath $worldReloadReport -Raw | ConvertFrom-Json
    if (-not $worldReload.passed -or $worldReloadProcess.ExitCode -ne 0) { throw "Reload failed: $($worldReload.errors -join '; ')" }
    Write-Output "Fresh-process reload PASS: day $($worldReload.firstDay), home spawn, previous early-sleep summary."
} finally {
    foreach ($worldEntry in $worldProcesses) {
        if (-not $worldEntry.Process.HasExited) { Stop-Process -Id $worldEntry.Process.Id -Force }
    }
}
