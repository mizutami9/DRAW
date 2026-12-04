function Get-AiOnlinePositionComparison {
    param([object[]]$Reports, [int]$Players)
    $desyncs = 0
    $stateDesyncs = 0
    $eliminatedPositionDifferences = 0
    for ($slot = 0; $slot -lt $Players; $slot++) {
        $observations = @($Reports | ForEach-Object {
            $_.players | Where-Object { $_.slot -eq $slot } | Select-Object -First 1
        })
        foreach ($seen in $observations) {
            if ($seen.eliminated -and ($seen.controlsEnabled -or $seen.activeSolidColliders -gt 0)) {
                $desyncs++
                $stateDesyncs++
            }
        }
        for ($a = 0; $a -lt $observations.Count; $a++) {
            for ($b = $a + 1; $b -lt $observations.Count; $b++) {
                $first = $observations[$a]
                $second = $observations[$b]
                if ([bool]$first.eliminated -ne [bool]$second.eliminated) {
                    $desyncs++
                    $stateDesyncs++
                }
                $dx = [double]$first.position.x - [double]$second.position.x
                $dy = [double]$first.position.y - [double]$second.position.y
                if ([Math]::Sqrt($dx * $dx + $dy * $dy) -le 2.5) { continue }
                # Hidden, disabled bodies have no gameplay position to compare.
                # Keep their differences visible without masking active/state errors.
                $bothInactive = $first.eliminated -and $second.eliminated -and
                    $null -ne $first.PSObject.Properties['controlsEnabled'] -and
                    $null -ne $second.PSObject.Properties['controlsEnabled'] -and
                    $null -ne $first.PSObject.Properties['activeSolidColliders'] -and
                    $null -ne $second.PSObject.Properties['activeSolidColliders'] -and
                    !$first.controlsEnabled -and !$second.controlsEnabled -and
                    $first.activeSolidColliders -eq 0 -and $second.activeSolidColliders -eq 0
                if ($bothInactive) { $eliminatedPositionDifferences++ }
                else { $desyncs++ }
            }
        }
    }
    [pscustomobject]@{
        networkDesync = $desyncs
        eliminationStateDesync = $stateDesyncs
        eliminatedPositionDifferences = $eliminatedPositionDifferences
    }
}
