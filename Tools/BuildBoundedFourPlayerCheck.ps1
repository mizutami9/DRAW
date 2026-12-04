$ErrorActionPreference='Stop'
if(Get-Process Unity -ErrorAction SilentlyContinue){throw 'Unity already running; will not launch a second editor.'}
$manifest='Assets/Resources/Security/content_manifest.json'
$originalManifest=[IO.File]::ReadAllBytes((Join-Path (Get-Location) $manifest))
$originalSettings=[IO.File]::ReadAllBytes((Join-Path (Get-Location) "ProjectSettings/ProjectSettings.asset"))
$buildProcess=$null
try {
 $buildProcess=Start-Process -FilePath 'C:/Program Files/Unity/Hub/Editor/6000.1.2f1/Editor/Unity.exe' -WindowStyle Hidden -PassThru -ArgumentList '-batchmode -nographics -projectPath C:/workSpace/PICO -executeMethod DrawBody.EditorTools.FourPlayerCheckBuild.Run -quit -logFile C:/workSpace/PICO/Logs/four-player-build.log'
 $buildProcess.PriorityClass='BelowNormal';$buildProcess.ProcessorAffinity=[IntPtr]3
 $watch=[Diagnostics.Stopwatch]::StartNew();$peakWorking=0L;$peakPrivate=0L
 while(-not $buildProcess.HasExited){
  $buildProcess.Refresh();$peakWorking=[Math]::Max($peakWorking,$buildProcess.WorkingSet64);$peakPrivate=[Math]::Max($peakPrivate,$buildProcess.PrivateMemorySize64)
  if($peakWorking -gt 4GB -or $peakPrivate -gt 5GB -or $watch.Elapsed.TotalSeconds -gt 240){Stop-Process -Id $buildProcess.Id -Force;throw "Build resource limit reached: elapsed=$($watch.Elapsed.TotalSeconds) workingMiB=$([Math]::Round($peakWorking/1MB)) privateMiB=$([Math]::Round($peakPrivate/1MB))"}
  Start-Sleep -Seconds 1
 }
 $buildProcess.WaitForExit();"exit=$($buildProcess.ExitCode) seconds=$($watch.Elapsed.TotalSeconds) peakWorkingMiB=$([Math]::Round($peakWorking/1MB)) peakPrivateMiB=$([Math]::Round($peakPrivate/1MB))" | Tee-Object -FilePath Logs/four-player-build-resources.txt
 if($buildProcess.ExitCode -ne 0){throw "Build failed: $($buildProcess.ExitCode)"}
} finally {
 if($null -ne $buildProcess -and !$buildProcess.HasExited){Stop-Process -Id $buildProcess.Id -Force}
 [IO.File]::WriteAllBytes((Join-Path (Get-Location) $manifest),$originalManifest)
 [IO.File]::WriteAllBytes((Join-Path (Get-Location) "ProjectSettings/ProjectSettings.asset"),$originalSettings)
}
