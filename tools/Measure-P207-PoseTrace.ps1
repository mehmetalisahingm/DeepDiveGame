# #207: lays each client's own-diver jumps beside the host's record of the same diver. Diagnostic only, never a PASS.
# Host step close to the client's step = the host really moved the diver (bed, morning, boat) in one go.
# Host path walked in many small steps = only the client's view jumped.
# SinceSpawn under about a second = the view settling after a network spawn, before the smoke drivers track travel.
param([Parameter(Mandatory)][string]$Run, [double]$MinimumStep = 1.0, [double]$LookBackSeconds = 3.0)
$ErrorActionPreference = 'Stop'
$culture = [Globalization.CultureInfo]::InvariantCulture
function Read-PoseTrace([string]$Path) {
    $tracks = @{}
    foreach ($line in [IO.File]::ReadLines($Path)) {
        $c = $line.Split(',')
        # The header, or a last line cut short when the runner killed the process.
        if ($c.Count -ne 12 -or $c[0] -eq 'utc' -or $c[11] -notmatch '\.\d{4}$') { continue }
        $row = [pscustomobject]@{Utc=[double]::Parse($c[0],$culture); Server=[double]::Parse($c[2],$culture); Mine=$c[7] -eq '1'
            Seated=$c[8] -eq '1'; X=[double]::Parse($c[9],$culture); Y=[double]::Parse($c[10],$culture); Z=[double]::Parse($c[11],$culture)}
        if (-not $tracks.ContainsKey($c[5])) { $tracks[$c[5]] = [Collections.Generic.List[object]]::new() }
        $tracks[$c[5]].Add($row)
    }
    return $tracks
}
function Get-Metres($A, $B) { [math]::Sqrt(($A.X-$B.X)*($A.X-$B.X) + ($A.Y-$B.Y)*($A.Y-$B.Y) + ($A.Z-$B.Z)*($A.Z-$B.Z)) }
function Get-Nearest($Rows, $Point) {
    $best = 0; $bestMetres = [double]::MaxValue
    for ($i = 0; $i -lt $Rows.Count; $i++) { $m = Get-Metres $Rows[$i] $Point; if ($m -lt $bestMetres) { $best = $i; $bestMetres = $m } }
    return @($best, $bestMetres)
}
$hostFile = Join-Path $Run 'player0.json.poses.csv'
if (-not (Test-Path -LiteralPath $hostFile)) { throw "Host pose trace missing: $hostFile" }
$hostTracks = Read-PoseTrace $hostFile
$found = 0
foreach ($file in Get-ChildItem -LiteralPath $Run -Filter 'player*.json.poses.csv' | Where-Object Name -ne 'player0.json.poses.csv' | Sort-Object Name) {
    $tracks = Read-PoseTrace $file.FullName
    foreach ($id in $tracks.Keys) {
        $rows = $tracks[$id]
        if (-not $rows[0].Mine) { continue }
        for ($i = 1; $i -lt $rows.Count; $i++) {
            $from = $rows[$i-1]; $to = $rows[$i]; $step = Get-Metres $from $to
            if ($step -lt $MinimumStep) { continue }
            $found++
            $window = @()
            if ($hostTracks.ContainsKey($id)) {
                $window = @($hostTracks[$id] | Where-Object { $_.Utc -ge $from.Utc - $LookBackSeconds -and $_.Utc -le $to.Utc + .1 })
            }
            $result = [ordered]@{Client=$file.Name.Split('.')[0]; Utc=$to.Utc.ToString('F2',$culture); SinceSpawn=[math]::Round($to.Utc-$rows[0].Utc,2); Seated=($from.Seated -or $to.Seated)
                Step=[math]::Round($step,2); RealGap=[math]::Round($to.Utc-$from.Utc,3); ServerGap=[math]::Round($to.Server-$from.Server,3)
                HostSeconds=$null; HostPath=$null; HostBiggestStep=$null; MissFrom=$null; MissTo=$null}
            if ($window.Count -ge 2) {
                $a = Get-Nearest $window $from; $b = Get-Nearest $window $to
                $result.MissFrom = [math]::Round($a[1],2); $result.MissTo = [math]::Round($b[1],2)
                if ($b[0] -gt $a[0]) {
                    $path = 0.0; $biggest = 0.0
                    for ($k = $a[0]+1; $k -le $b[0]; $k++) { $m = Get-Metres $window[$k-1] $window[$k]; $path += $m; if ($m -gt $biggest) { $biggest = $m } }
                    $result.HostSeconds = [math]::Round($window[$b[0]].Utc-$window[$a[0]].Utc,3)
                    $result.HostPath = [math]::Round($path,2); $result.HostBiggestStep = [math]::Round($biggest,2)
                }
            }
            [pscustomobject]$result
        }
    }
}
if ($found -eq 0) { Write-Output "No client step of $MinimumStep m or more in $Run" }
