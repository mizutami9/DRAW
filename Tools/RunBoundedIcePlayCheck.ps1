$ErrorActionPreference='Stop'
if(Get-Process Unity -ErrorAction SilentlyContinue){throw 'Unity already running; will not launch another instance.'}
$checkArgs='-batchmode -force-d3d11 -screen-width 960 -screen-height 540 -projectPath C:/workSpace/PICO -executeMethod DrawBody.EditorTools.IceBoundedPlayCheck.Run -logFile C:/workSpace/PICO/Logs/ice-bounded-play.log'
$checkProcess=Start-Process -FilePath 'C:/Program Files/Unity/Hub/Editor/6000.1.2f1/Editor/Unity.exe' -ArgumentList $checkArgs -WindowStyle Hidden -PassThru
$checkProcess.PriorityClass='BelowNormal';$checkProcess.ProcessorAffinity=[IntPtr]3
$watch=[Diagnostics.Stopwatch]::StartNew();$peakWorking=0L;$peakPrivate=0L
while(-not $checkProcess.HasExited){
 $checkProcess.Refresh();$peakWorking=[Math]::Max($peakWorking,$checkProcess.WorkingSet64);$peakPrivate=[Math]::Max($peakPrivate,$checkProcess.PrivateMemorySize64)
 if($checkProcess.WorkingSet64 -gt 4GB -or $checkProcess.PrivateMemorySize64 -gt 5GB -or $watch.Elapsed.TotalSeconds -gt 90){Stop-Process -Id $checkProcess.Id -Force;throw "Stopped at resource limit: seconds=$($watch.Elapsed.TotalSeconds) workingMiB=$([Math]::Round($peakWorking/1MB)) privateMiB=$([Math]::Round($peakPrivate/1MB))"}
 Start-Sleep -Seconds 1
}
$checkProcess.WaitForExit()
$result="exit=$($checkProcess.ExitCode) seconds=$($watch.Elapsed.TotalSeconds) peakWorkingMiB=$([Math]::Round($peakWorking/1MB)) peakPrivateMiB=$([Math]::Round($peakPrivate/1MB))"
$result | Set-Content Logs/ice-bounded-play-resources.txt
$result
exit $checkProcess.ExitCode
