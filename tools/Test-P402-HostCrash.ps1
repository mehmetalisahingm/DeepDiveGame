# #402: kills a real host while it writes the demo's fourth day, closes it in two other ways, opens what each one left on the disk and compares
# the end with a run nobody disturbed. Twice a friend is in the room, for a kill and for a game that is closed, and finishes the demo in the room
# opened next; a guest joins the finished demo. Needs tools\Build-P1.ps1 -Integrated. Delays are microseconds after a write has begun; here the files change places at 4500-6000.
param([int]$Port = 19200, [int]$AtOnce = 8, [int[]]$Writes = @(1, 2, 3, 4), [int[]]$Delays = @(0, 2500, 4700, 5300))
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'Builds/P1-Integrated/DeepDiveGame-P1.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Build-P1.ps1 -Integrated calistirin.' }
$run = Join-Path $root ('Logs/P402-crash-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $run | Out-Null
$script:started = [System.Collections.Generic.List[object]]::new()

function Get-Campaign([string]$Name) { Join-Path $run ($Name + '.json.campaign.json') }
function Read-Report([string]$Name) {
    $file = Join-Path $run ($Name + '.json')
    if (Test-Path -LiteralPath $file) { Get-Content -Raw -LiteralPath $file | ConvertFrom-Json }
}
# What a campaign file says: its day, 'cut' for one that cannot be read, '-' for none.
function Read-Day([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return '-' }
    try { $d = Get-Content -Raw -LiteralPath $Path | ConvertFrom-Json } catch { return 'cut' }
    if ($null -eq $d) { 'cut' } elseif (-not $d.HasDay) { 'NO DAY' } else { "day $($d.Day.DayNumber)" }
}
function Copy-Campaign([string]$From, [string]$Name) {
    foreach ($end in '', '.bak', '.tmp') { $file = (Get-Campaign $From) + $end; if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination ((Get-Campaign $Name) + $end) } }
}
function Start-Game([string]$Name, [string]$Mode, [string[]]$More = @(), [int]$On = 0) {
    if ($On -eq 0) { $On = $Port + $script:started.Count }
    $p402Args = @('-batchmode', '-nographics', '-demo', '-p411-dev-lobby', '-p402-crash', $Mode, '-p402-port', $On, '-p1-report', ('"{0}"' -f (Join-Path $run ($Name + '.json'))),
        '-logFile', ('"{0}"' -f (Join-Path $run ($Name + '.log')))) + @($More | Where-Object { $_ })
    $process = Start-Process -FilePath $exe -ArgumentList $p402Args -WindowStyle Hidden -PassThru
    $null = $process.Handle   # keeps the exit code readable
    $script:started.Add($process)
    $process
}

$chains = @([pscustomobject]@{ Name = 'friend-kill'; Mode = 'kill'; More = @('-p402-write', 3, '-p402-delay', 0, '-p402-crew', 2) },
    [pscustomobject]@{ Name = 'friend-quit'; Mode = 'quit'; More = @('-p402-crew', 2) }, [pscustomobject]@{ Name = 'calm'; Mode = 'sea'; More = @() },
    [pscustomobject]@{ Name = 'quit'; Mode = 'quit'; More = @() }, [pscustomobject]@{ Name = 'leave'; Mode = 'leave'; More = @() },
    [pscustomobject]@{ Name = 'open-0'; Mode = 'open'; More = @() }, [pscustomobject]@{ Name = 'open-4700'; Mode = 'open'; More = @('-p402-delay', 4700) })
foreach ($w in $Writes) { foreach ($d in $Delays) { $chains += [pscustomobject]@{ Name = "kill-$w-$d"; Mode = 'kill'; More = @('-p402-write', $w, '-p402-delay', $d) } } }
$chains | Add-Member -NotePropertyMembers @{ Stage = 0; Process = $null; Guest = $null; Code = $null; Died = $null; Left = '' }

$clock = [System.Diagnostics.Stopwatch]::StartNew()
try {
    $base = Start-Game 'base' 'play' @('-p402-stop', '4')
    if (-not $base.WaitForExit(90000) -or $base.ExitCode -ne 0) { throw "base: $((Read-Report 'base').error)" }
    $text = [System.IO.File]::ReadAllText((Get-Campaign 'base'))
    if ($text -notmatch '"BoardDay": 4,') { throw 'base: no order for day 4' }
    while (@($chains | Where-Object { $_.Stage -lt 4 }).Count -gt 0 -and $clock.Elapsed.TotalSeconds -lt 480) {
        foreach ($c in $chains) {
            $friend = $c.Name -like 'friend-*'
            $next = $Port + 500 + [array]::IndexOf($chains, $c)   # the room the friend finds afterwards
            $free = @($script:started | Where-Object { -not $_.HasExited }).Count -lt $AtOnce
            if ($c.Stage -eq 0 -and $free) {
                Copy-Campaign 'base' $c.Name
                # LABELLED: yesterday's order on today's file, as a host leaves it that dies between the close and the next write. Opening it writes at once.
                if ($c.Mode -eq 'open') { [System.IO.File]::WriteAllText((Get-Campaign $c.Name), $text.Replace('"BoardDay": 4,', '"BoardDay": 3,')) }
                $on = $Port + $script:started.Count
                $c.Process = Start-Game $c.Name $c.Mode $c.More $on
                if ($friend) { $c.Guest = Start-Game "$($c.Name)-guest" 'friend' @('-p402-next', $next) $on }
                $c.Stage = 1
            }
            elseif ($c.Stage -eq 1 -and $c.Process.HasExited) {
                $c.Code = $c.Process.ExitCode; $c.Died = $c.Process.ExitTime
                $file = Get-Campaign $c.Name
                $c.Left = "$(Read-Day $file) | tmp $(Read-Day ($file + '.tmp')) | bak $(Read-Day ($file + '.bak'))"
                $c.Stage = 2
            }
            elseif ($c.Stage -eq 2 -and $free) {
                Copy-Campaign $c.Name "$($c.Name)-again"
                $on = if ($friend) { $next } else { $Port + 200 + $script:started.Count }
                $more = if ($friend) { @('-p402-crew', 2, '-p402-hold', 6) } elseif ($c.Name -eq 'calm') { @('-p402-hold', 14) } else { @() }
                $c.Process = Start-Game "$($c.Name)-again" 'play' $more $on
                if ($c.Name -eq 'calm') { $c.Guest = Start-Game 'calm-guest' 'guest' @() $on }
                $c.Stage = 3
            }
            elseif ($c.Stage -eq 3 -and $c.Process.HasExited -and ($null -eq $c.Guest -or $c.Guest.HasExited)) { $c.Stage = 4 }
        }
        Start-Sleep -Milliseconds 200
    }
} finally { foreach ($p in $script:started) { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } }

$wanted = Read-Report 'calm'
$failures = [System.Collections.Generic.List[string]]::new()
$rows = foreach ($c in $chains) {
    $first = Read-Report $c.Name; $then = Read-Report "$($c.Name)-again"
    $bad = @()
    if ($c.Stage -lt 4 -or $null -eq $first -or $null -eq $then -or -not $then.done) { $bad += "not finished: $($then.error)" }
    else {
        # A killed process leaves the report it wrote when it was armed: not done, no error.
        if ($c.Mode -in 'kill', 'open') { if ($first.done -or $c.Code -eq 0 -or -not $first.armed -or $first.error) { $bad += "was not killed: $($first.error)" } }
        elseif (-not $first.done) { $bad += $first.error }
        if ($c.Left -like 'NO DAY*' -or $c.Left -like '- |*bak -') { $bad += 'the campaign lost its day' }
        $end = Read-Day (Get-Campaign "$($c.Name)-again")
        if ($end -ne 'day 5') { $bad += "the second host left $end" }
        if ($then.openedDay -notin 4, 5 -or ($then.openedDay -eq 4 -and $then.openedQueued -ne 2)) { $bad += "opened day $($then.openedDay) with $($then.openedQueued) waiting" }
        foreach ($field in 'day', 'phase', 'followers', 'balance', 'settled', 'history', 'closeIds') { if ($then.$field -ne $wanted.$field) { $bad += "$field $($then.$field), not $($wanted.$field)" } }
        if ($then.catches -gt $wanted.catches) { $bad += "catches $($then.catches)" }
    }
    if ($bad) { $failures.Add("$($c.Name): $($bad -join ', ')") }
    [pscustomobject]@{ run = $c.Name; left = $c.Left; opened = "day $($then.openedDay) $($then.openedPhase)"; end = $then.phase; followers = $then.followers; balance = $then.balance; catches = $then.catches; ok = -not $bad }
}
if ($wanted.day -ne 5 -or $wanted.phase -ne 'Finished' -or $wanted.followers -ne 4100000 -or $wanted.settled -ne 5 -or $wanted.history -ne 4 -or $wanted.catches -ne 1) { $failures.Add('calm: the undisturbed run is not what the others are measured by') }
if ($wanted.writes -gt ($Writes | Measure-Object -Maximum).Maximum) { $failures.Add("the last close writes $($wanted.writes) times, only $($Writes -join ', ') were killed") }
foreach ($c in $chains | Where-Object { $_.Guest }) {
    $guest = Read-Report "$($c.Name)-guest"
    if (-not $guest.done -or $guest.shown -ne $wanted.followers) { $failures.Add("$($c.Name)-guest: $($guest.error) shown $($guest.shown)") }
    if (Test-Path -LiteralPath (Get-Campaign "$($c.Name)-guest")) { $failures.Add("$($c.Name)-guest wrote a campaign of its own") }
    if ($c.Name -notlike 'friend-*') { continue }
    $after = if ($guest.lostAt) { ([datetime]$guest.lostAt - $c.Died).TotalSeconds } else { -1 }
    Write-Host ('{0}: the menu was back after {1:N1} s with "{2}"; in the next room the screen ended with {3}' -f $c.Name, $after, $guest.lostText, $guest.shown)
    if ($guest.lostText -notlike 'Host*') { $failures.Add("$($c.Name): the menu does not say that the host is gone") }
}

foreach ($thrown in Select-String -Path (Join-Path $run '*.log') -Pattern 'Exception:' -List) { $failures.Add("$($thrown.Filename): $($thrown.Line)") }

$rows | Export-Csv -LiteralPath (Join-Path $run 'runs.csv') -NoTypeInformation -Encoding UTF8
$rows | Format-Table -AutoSize | Out-String -Width 220 | Write-Host
Write-Host "writes in the last close: $($wanted.writes)   seconds: $([int]$clock.Elapsed.TotalSeconds)"
Write-Host "Run: $run"
if ($failures.Count -gt 0) { throw ($failures -join "`n") }
