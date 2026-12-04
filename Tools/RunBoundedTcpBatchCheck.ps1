$ErrorActionPreference='Stop'
if (Get-Process Unity -ErrorAction SilentlyContinue) { throw 'Unity is already running; bounded check will not launch another instance.' }
$unityArgs='-batchmode -nographics -projectPath C:/workSpace/PICO -executeMethod DrawBody.EditorTools.DirectTcpBatchRegression.Run -pico-four-check -quit -logFile C:/workSpace/PICO/Logs/tcp-batch-unit.log'
$checkProcess=Start-Process -FilePath 'C:/Program Files/Unity/Hub/Editor/6000.1.2f1/Editor/Unity.exe' -ArgumentList $unityArgs -WindowStyle Hidden -PassThru
$checkProcess.PriorityClass='BelowNormal'
$checkProcess.ProcessorAffinity=[IntPtr]3
$watch=[Diagnostics.Stopwatch]::StartNew()
$peakWorking=0L
$peakPrivate=0L
while(-not $checkProcess.HasExited){
    $checkProcess.Refresh()
    $peakWorking=[Math]::Max($peakWorking,$checkProcess.WorkingSet64)
    $peakPrivate=[Math]::Max($peakPrivate,$checkProcess.PrivateMemorySize64)
    if($checkProcess.WorkingSet64 -gt 4GB -or $checkProcess.PrivateMemorySize64 -gt 5GB -or $watch.Elapsed.TotalSeconds -gt 120){
        Stop-Process -Id $checkProcess.Id -Force
        throw "Bounded check stopped: elapsed=$($watch.Elapsed.TotalSeconds) working=$peakWorking private=$peakPrivate"
    }
    Start-Sleep -Seconds 2
}
$checkProcess.WaitForExit()
"exit=$($checkProcess.ExitCode) seconds=$($watch.Elapsed.TotalSeconds) peakWorkingMiB=$([Math]::Round($peakWorking/1MB)) peakPrivateMiB=$([Math]::Round($peakPrivate/1MB))"
exit $checkProcess.ExitCode
