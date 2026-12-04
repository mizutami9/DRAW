param([ValidateSet('normal','impaired','late')][string]$Case='normal',[int]$RenderedNode=0,[ValidateSet(30,60)][int]$FrameRate=60)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath 'Artifacts/FourPlayerIceCurrent/FourPlayerIce.exe').Path
$runDirectory=Join-Path (Get-Location) ('Logs/FourPlayer/'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+$Case)
New-Item -ItemType Directory -Force -Path $runDirectory | Out-Null
$port=19751
$probe=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,$port)
try{$probe.Start()}finally{$probe.Stop()}
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class PicoPhysicalCoreMasks {
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetLogicalProcessorInformation(IntPtr buffer,ref uint length);
 public static long[] Get() {
  uint length=0;GetLogicalProcessorInformation(IntPtr.Zero,ref length);
  IntPtr buffer=Marshal.AllocHGlobal((int)length);
  try {
   if(!GetLogicalProcessorInformation(buffer,ref length))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
   var masks=new List<long>();
   for(int offset=0;offset<length;offset+=32)if(Marshal.ReadInt32(buffer,offset+8)==0){long mask=Marshal.ReadInt64(buffer,offset);masks.Add(mask & -mask);}
   return masks.ToArray();
  }finally{Marshal.FreeHGlobal(buffer);}
 }
}
'@
$coreMasks=[PicoPhysicalCoreMasks]::Get()
if($coreMasks.Count -lt 4){throw 'Four physical cores are required for this bounded isolated check.'}
$hostAffinity=$coreMasks[0] -bor $coreMasks[1]
$clientAffinity=$coreMasks[2] -bor $coreMasks[3]
"physicalCores=$($coreMasks.Count) hostAffinity=$hostAffinity clientAffinity=$clientAffinity"
$nodes=New-Object System.Collections.Generic.List[System.Diagnostics.Process]
$watch=[Diagnostics.Stopwatch]::StartNew();$peakWorking=0L;$peakPrivate=0L
function Start-CheckNode([int]$index){
 $role=if($index -eq 0){'host'}else{'client'}
 $startPlayers=if($Case -eq 'late'){3}else{4}
 $nodeArgs=@('-batchmode','-pico-four-check',"-pico-check-fps=$FrameRate","-pico-check-dir=$runDirectory","-pico-check-node=$index","-pico-regression-role=$role",'-pico-regression-backend=direct',"-pico-regression-port=$port",'-pico-regression-players=4',"-pico-regression-start-players=$startPlayers",'-pico-regression-stage=10-1',"-pico-regression-name=FourPlayer$index",'-pico-debug-no-time-limit','-screen-width','640','-screen-height','360','-screen-fullscreen','0','-logFile',(Join-Path $runDirectory "node-$index.log"))
 if($index -eq $RenderedNode){$nodeArgs+='-force-d3d11'}else{$nodeArgs+='-nographics'}
 if($Case -eq 'impaired'){$nodeArgs+=@('-pico-net-latency-ms=100','-pico-net-loss-percent=5')}
 $process=Start-Process -FilePath $exe -ArgumentList $nodeArgs -WindowStyle Hidden -PassThru
 $process.PriorityClass='BelowNormal';$process.ProcessorAffinity=[IntPtr]$(if($index -eq 0){$hostAffinity}else{$clientAffinity})
 $nodes.Add($process)
}
try{
 $initial=if($Case -eq 'late'){3}else{4}
 for($i=0;$i -lt $initial;$i++){Start-CheckNode $i;Start-Sleep -Milliseconds 500}
 $lateStarted=$Case -ne 'late'
 while($watch.Elapsed.TotalSeconds -lt 85){
  $working=0L;$private=0L
  foreach($process in $nodes){$process.Refresh();if(!$process.HasExited){$working+=$process.WorkingSet64;$private+=$process.PrivateMemorySize64}}
  $peakWorking=[Math]::Max($peakWorking,$working);$peakPrivate=[Math]::Max($peakPrivate,$private)
  if($working -gt 4GB -or $private -gt 5GB){throw "Aggregate memory cap reached: workingMiB=$([Math]::Round($working/1MB)) privateMiB=$([Math]::Round($private/1MB))"}
  if(!$lateStarted -and (Test-Path -LiteralPath (Join-Path $runDirectory 'node-0.gameplay3'))){Start-Sleep -Seconds 3;Start-CheckNode 3;$lateStarted=$true}
  $reports=@(Get-ChildItem -LiteralPath $runDirectory -Filter 'node-*.json')
  if($reports.Count -eq 4){break}
  if(@($nodes|Where-Object HasExited).Count -gt 0){throw 'A test player exited before all reports were written.'}
  Start-Sleep -Seconds 1
 }
 $reports=@(Get-ChildItem -LiteralPath $runDirectory -Filter 'node-*.json'|ForEach-Object{Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8|ConvertFrom-Json})
 $passed=$reports.Count -eq 4 -and @($reports|Where-Object result -ne 'PASS').Count -eq 0
 if($Case -eq 'late' -and $reports.Count -eq 4){$revisions=@($reports|ForEach-Object retryRevision|Sort-Object -Unique);if($revisions.Count -ne 1 -or $revisions[0] -lt 1){$passed=$false}}
 $summary=[ordered]@{case=$Case;result=if($passed){'PASS'}else{'FAIL'};transport='Direct TCP loopback';renderedNode=$RenderedNode;targetFps=$FrameRate;cpuAffinity="host mask $hostAffinity, clients mask $clientAffinity (separate physical cores)";seconds=$watch.Elapsed.TotalSeconds;peakWorkingMiB=[Math]::Round($peakWorking/1MB);peakPrivateMiB=[Math]::Round($peakPrivate/1MB);reports=$reports}
 $summary|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $runDirectory 'summary.json') -Encoding UTF8
 "case=$Case result=$($summary.result) workingMiB=$($summary.peakWorkingMiB) privateMiB=$($summary.peakPrivateMiB) output=$runDirectory"
 $reports|Select-Object node,result,role,roster,observedPlayers,p95Ms,travelX,poseSamples,maxPoseError,failures|Format-Table -AutoSize
 if(!$passed){exit 1}
}finally{foreach($process in $nodes){if(!$process.HasExited){Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue}}}
