param([string]$UnityPath='C:/Program Files/Unity/Hub/Editor/6000.1.2f1/Editor/Unity.exe')
$ErrorActionPreference='Stop'
$rootDirectory=Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$reviewDirectory=Join-Path $rootDirectory '.tmp/display-resolution-review'
$projectDirectory=Join-Path $reviewDirectory 'Project'
New-Item -ItemType Directory -Force (Join-Path $projectDirectory 'Assets/Editor'),(Join-Path $projectDirectory 'ProjectSettings') | Out-Null
Copy-Item -LiteralPath (Join-Path $rootDirectory 'Assets/Scripts/DisplaySettings.cs') -Destination (Join-Path $projectDirectory 'Assets/DisplaySettings.cs')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DisplayReviewRunner.cs') -Destination (Join-Path $projectDirectory 'Assets/DisplayReviewRunner.cs')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BuildDisplayReview.cs') -Destination (Join-Path $projectDirectory 'Assets/Editor/BuildDisplayReview.cs')
Copy-Item -LiteralPath (Join-Path $rootDirectory 'ProjectSettings/ProjectVersion.txt') -Destination (Join-Path $projectDirectory 'ProjectSettings/ProjectVersion.txt')
$buildLog=Join-Path $reviewDirectory 'build.log'
$builder=Start-Process $UnityPath -ArgumentList @('-batchmode','-nographics','-projectPath',('"'+$projectDirectory+'"'),'-executeMethod','BuildDisplayReview.Build','-quit','-logFile',('"'+$buildLog+'"')) -WindowStyle Hidden -PassThru
$null=$builder.Handle
$builder.WaitForExit();$builder.Refresh()
if($builder.ExitCode -ne 0){throw "Display review build failed: $buildLog"}
$executable=Join-Path $projectDirectory 'Build/DisplayReview.exe'
foreach($phase in @('fixed','restored')) {
 $output=Join-Path $reviewDirectory $phase
 New-Item -ItemType Directory -Force $output | Out-Null
 $arguments=@('-fixed','-display-review-output',('"'+$output+'"'),'-logFile',('"'+(Join-Path $output 'player.log')+'"'))
 if($phase -eq 'restored'){$arguments+='-restore-only'}
 $player=Start-Process $executable -ArgumentList $arguments -WindowStyle Hidden -PassThru
 $null=$player.Handle
 $player.WaitForExit();$player.Refresh()
 if($player.ExitCode -ne 0){throw "Display review player failed: $phase"}
}
$fixed=Get-Content -LiteralPath (Join-Path $reviewDirectory 'fixed/review.json') -Raw | ConvertFrom-Json
$restored=Get-Content -LiteralPath (Join-Path $reviewDirectory 'restored/review.json') -Raw | ConvertFrom-Json
if($fixed.stalls -ne 0){throw 'Resolution cycling stalled'}
$choices=$fixed.steps[0].choices
foreach($step in @($fixed.steps)+@($restored.steps)) {
 if($step.selectedWidth -ne $step.renderWidth -or $step.selectedHeight -ne $step.renderHeight){throw "Selected/rendered resolution mismatch: $($step.name)"}
 if($step.choices -ne $choices){throw "Resolution choices changed: $($step.name)"}
}
$saved=$fixed.steps[-1];$loaded=$restored.steps[0]
if($saved.selectedWidth -ne $loaded.selectedWidth -or $saved.selectedHeight -ne $loaded.selectedHeight -or !$loaded.fullScreen){throw 'Saved fullscreen resolution was not restored'}
Write-Output "DISPLAY REGRESSION PASSED: fullscreen cycles, windowed cycles, mode round trip and process restart. $reviewDirectory"
