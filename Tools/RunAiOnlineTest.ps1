param(
    [string]$GameExe = ".\Builds\NICO DRAW AI Test\NICO DRAW.exe",
    [ValidateRange(2, 4)]
    [int]$Players = 4,
    [string]$Stage = "1-1",
    [ValidateSet("Direct", "EOS")]
    [string]$Transport = "Direct",
    [ValidateRange(1024, 65535)]
    [int]$Port = 18777,
    [ValidateRange(1, 120)]
    [int]$TimeoutMinutes = 12,
    [ValidateRange(0, 1000)]
    [int]$LatencyMs = 0,
    [ValidateRange(0, 50)]
    [int]$LossPercent = 0,
    [switch]$KeepWindows,
    [switch]$UseStageTimeLimit,
    [switch]$ForceD3D11,
    [string]$VideoFile = "",
    [string]$VideoFfmpeg = "",
    [string]$VideoDirectory = "",
    [string]$RunRoot = "",
    [int]$VideoWidth = 960,
    [int]$VideoHeight = 540
)

$ErrorActionPreference = "Stop"
$resolvedExe = (Resolve-Path -LiteralPath $GameExe).Path
$projectRoot = Split-Path -Parent $PSScriptRoot
$runId = Get-Date -Format "yyyyMMdd-HHmmss"
$runDirectory = Join-Path $projectRoot "Temp\AiOnlineTests\$runId"
if ($RunRoot) { $runDirectory = Join-Path $RunRoot $runId }
$videoPaths = New-Object System.Collections.Generic.List[string]
$coordinationPath = Join-Path $runDirectory "eos-room-code.txt"
New-Item -ItemType Directory -Force -Path $runDirectory | Out-Null

if ($Transport -eq "Direct") {
    $listener = Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue
    if ($null -ne $listener -and ![string]::IsNullOrWhiteSpace($VideoFile)) {
        # A just-closed test can briefly retain its listener. Keep the next
        # recorded run separate instead of losing the attempt before launch.
        $requestedPort = $Port
        for ($offset = 1; $offset -le 10 -and $requestedPort + $offset -le 65535; $offset++) {
            $candidatePort = $requestedPort + $offset
            if ($null -eq (Get-NetTCPConnection -State Listen -LocalPort $candidatePort -ErrorAction SilentlyContinue)) {
                $Port = $candidatePort
                $listener = $null
                Write-Host "Video test port $requestedPort is busy; using $Port."
                break
            }
        }
    }
    if ($null -ne $listener) {
        throw "Port $Port is already in use."
    }
}

$common = @(
    "-pico-ai-test",
    "-pico-ai-run-id=$runId",
    "-pico-ai-report-dir=`"$runDirectory`"",
    "-pico-ai-coordination=`"$coordinationPath`"",
    "-pico-regression-backend=$($Transport.ToLowerInvariant())",
    "-pico-regression-port=$Port",
    "-pico-regression-players=$Players",
    "-pico-regression-stage=$Stage",
    "-pico-net-latency-ms=$LatencyMs",
    "-pico-net-loss-percent=$LossPercent",
    "-pico-net-monitor",
    "-screen-width", "$VideoWidth",
    "-screen-height", "$VideoHeight",
    "-screen-fullscreen", "0"
)
if (!$UseStageTimeLimit) {
    $common += "-pico-debug-no-time-limit"
}
if ($ForceD3D11) { $common += "-force-d3d11" }

$started = New-Object System.Collections.Generic.List[System.Diagnostics.Process]
$originalTemp = $env:TEMP
$originalTmp = $env:TMP
$originalLocalAppData = $env:LOCALAPPDATA
$originalAppData = $env:APPDATA
$originalUserProfile = $env:USERPROFILE
$originalAiTestProfile = $env:PICO_AI_TEST_PROFILE
try {
    for ($index = 1; $index -le $Players; $index++) {
        $profileDirectory = Join-Path $runDirectory "profile-$index"
        New-Item -ItemType Directory -Force -Path $profileDirectory | Out-Null
        # EOS Device ID and SDK cache must be unique per process on one PC.
        $env:TEMP = $profileDirectory
        $env:TMP = $profileDirectory
        $env:LOCALAPPDATA = Join-Path $profileDirectory "LocalAppData"
        $env:APPDATA = Join-Path $profileDirectory "AppData"
        $env:USERPROFILE = $profileDirectory
        $env:PICO_AI_TEST_PROFILE = $profileDirectory
        New-Item -ItemType Directory -Force -Path $env:LOCALAPPDATA, $env:APPDATA | Out-Null
        $role = if ($index -eq 1) { "host" } else { "client" }
        $name = if ($index -eq 1) { "AI1" } else { "AI$index" }
        $arguments = $common + @(
            "-pico-ai-slot=$($index - 1)",
            "-pico-eos-cache-dir=`"$profileDirectory`"",
            "-pico-regression-role=$role",
            "-pico-regression-name=$name",
            "-logFile", (Join-Path $runDirectory "client-$index-unity.log")
        )
        $clientVideo = if ($VideoDirectory) { Join-Path $VideoDirectory "P$index.mp4" } elseif ($index -eq 1) { $VideoFile } else { "" }
        if (![string]::IsNullOrWhiteSpace($clientVideo)) {
            if ([string]::IsNullOrWhiteSpace($VideoFfmpeg)) { throw 'VideoFfmpeg is required with VideoFile.' }
            $arguments += @("-pico-ai-video-file=`"$clientVideo`"", "-pico-ai-video-ffmpeg=`"$VideoFfmpeg`"")
            if ($index -ne 1) { $arguments += '-pico-ai-video-silent' }
            $videoPaths.Add($clientVideo)
        }
        $process = Start-Process -FilePath $resolvedExe -ArgumentList $arguments -PassThru -WindowStyle Hidden
        $started.Add($process)
        if ($index -eq 1) { Start-Sleep -Milliseconds 700 }
        else { Start-Sleep -Milliseconds 250 }
    }
}
finally {
    $env:TEMP = $originalTemp
    $env:TMP = $originalTmp
    $env:LOCALAPPDATA = $originalLocalAppData
    $env:APPDATA = $originalAppData
    $env:USERPROFILE = $originalUserProfile
    $env:PICO_AI_TEST_PROFILE = $originalAiTestProfile
}

$deadline = (Get-Date).AddMinutes($TimeoutMinutes)
$timedOut = $false
while ((Get-Date) -lt $deadline) {
    $doneFiles = @(Get-ChildItem -LiteralPath $runDirectory -Filter "client-*.done" -ErrorAction SilentlyContinue)
    if ($doneFiles.Count -ge $Players) { break }
    $unexpectedExit = @($started | Where-Object { $_.HasExited }).Count
    if ($unexpectedExit -gt 0) { break }
    Start-Sleep -Seconds 1
}
if (@(Get-ChildItem -LiteralPath $runDirectory -Filter "client-*.done" -ErrorAction SilentlyContinue).Count -lt $Players) {
    $timedOut = $true
}

$reports = @()
Get-ChildItem -LiteralPath $runDirectory -Filter "client-*.json" -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -notlike "*-unity.log" } |
    ForEach-Object {
        try { $reports += (Get-Content -Raw -Encoding UTF8 $_.FullName | ConvertFrom-Json) }
        catch { }
    }

. (Join-Path $PSScriptRoot 'AiOnlinePositionComparison.ps1')
$positionComparison = Get-AiOnlinePositionComparison -Reports $reports -Players $Players
$desyncs = $positionComparison.networkDesync

$exceptionCount = [int](($reports | Measure-Object -Property exceptions -Sum).Sum)
$physicsCount = [int](($reports | Measure-Object -Property suspiciousPhysicsEvents -Sum).Sum)
$deathCount = [int](($reports | Measure-Object -Property deaths -Sum).Sum)
$retryCount = [int](($reports | Measure-Object -Property retries -Sum).Sum)
$reportedIds = @($reports | Where-Object { -not [string]::IsNullOrWhiteSpace($_.playerId) } | ForEach-Object { $_.playerId })
$identityCollisions = [Math]::Max(0, $reportedIds.Count - @($reportedIds | Select-Object -Unique).Count)
$clearSeconds = [double](($reports | Measure-Object -Property elapsedSeconds -Maximum).Maximum)
$allPassed = !$timedOut -and $reports.Count -eq $Players -and
    @($reports | Where-Object { $_.result -ne "PASS" }).Count -eq 0
$result = if ($allPassed -and $exceptionCount -eq 0 -and $desyncs -eq 0 -and $identityCollisions -eq 0) { "PASS" } else { "FAIL" }

$summary = [ordered]@{
    runId = $runId
    stage = $Stage
    useStageTimeLimit = [bool]$UseStageTimeLimit
    players = $Players
    transport = $Transport
    simulatedLatencyMs = $LatencyMs
    simulatedLossPercent = $LossPercent
    result = $result
    clearTimeSeconds = [Math]::Round($clearSeconds, 2)
    deaths = $deathCount
    retries = $retryCount
    networkDesync = $desyncs
    eliminationStateDesync = $positionComparison.eliminationStateDesync
    eliminatedPositionDifferences = $positionComparison.eliminatedPositionDifferences
    identityCollisions = $identityCollisions
    exceptions = $exceptionCount
    suspiciousPhysicsEvents = $physicsCount
    maxMeasuredRoundTripMs = [Math]::Round([double](($reports | Measure-Object -Property networkRoundTripMs -Maximum).Maximum), 2)
    simulatedPacketDrops = [int](($reports | Measure-Object -Property simulatedPacketDrops -Sum).Sum)
    networkCorrections = [int](($reports | Measure-Object -Property networkCorrections -Sum).Sum)
    timedOut = $timedOut
    clients = $reports
}
$summary | ConvertTo-Json -Depth 12 | Set-Content -Encoding UTF8 (Join-Path $runDirectory "report.json")

$clientLines = for ($index = 0; $index -lt $Players; $index++) {
    $client = @($reports | Where-Object { $_.slot -eq $index } | Select-Object -First 1)
    if ($client.Count -eq 0) {
        "- Player$($index + 1): NO REPORT"
        continue
    }
    $observed = $client[0]
    $objective = if ($observed.currentObjective) { " / $($observed.currentObjective)" } else { "" }
    "- Player$($index + 1): $($observed.result)$objective"
    foreach ($check in $observed.passedChecks) { "  - $check" }
    foreach ($check in $observed.failedChecks) { "  - FAILED: $check" }
}
$timeLabel = if ($allPassed) { "Clear Time" } else { "Last Recorded Time" }
$markdown = @"
# NICO DRAW AI Online Test

Stage: $Stage  
Players: $Players  
Transport: $Transport  
Stage time limit enabled: $([bool]$UseStageTimeLimit)
Simulated network: ${LatencyMs}ms latency / ${LossPercent}% realtime packet loss
Result: $result

${timeLabel}: $([Math]::Round($clearSeconds, 2))s\
Deaths: $deathCount  
Retries: $retryCount

Network desync: $desyncs  
Elimination state desync: $($positionComparison.eliminationStateDesync)<br>
Inactive eliminated position differences (excluded): $($positionComparison.eliminatedPositionDifferences)<br>
Identity collisions: $identityCollisions  
Exceptions: $exceptionCount  
Suspicious physics events: $physicsCount
Maximum measured RTT: $([Math]::Round([double](($reports | Measure-Object -Property networkRoundTripMs -Maximum).Maximum), 2))ms
Simulated packet drops: $([int](($reports | Measure-Object -Property simulatedPacketDrops -Sum).Sum))
Network corrections: $([int](($reports | Measure-Object -Property networkCorrections -Sum).Sum))

$($clientLines -join "  `n")

Artifacts: $runDirectory
"@
$markdown | Set-Content -Encoding UTF8 (Join-Path $runDirectory "report.md")
Write-Host $markdown

if ($videoPaths.Count -gt 0) {
    # Leave the result visible before finalizing; never force timeScale or game state.
    if ($allPassed) { Start-Sleep -Seconds 4 }
    foreach ($capturePath in $videoPaths) { New-Item -ItemType File -Force -Path ($capturePath + '.stop') | Out-Null }
    $videoDeadline = (Get-Date).AddSeconds(60)
    while ((Get-Date) -lt $videoDeadline) {
        $pending = @($videoPaths | Where-Object { !(Test-Path -LiteralPath ($_ + '.done')) -and !(Test-Path -LiteralPath ($_ + '.error')) })
        if ($pending.Count -eq 0) { break }
        Start-Sleep -Milliseconds 250
    }
}

if (!$KeepWindows -or !$allPassed) {
    foreach ($process in $started) {
        if (!$process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
        try { $null = $process.WaitForExit(5000) } catch { }
    }
}

if ($result -ne "PASS") { exit 1 }
