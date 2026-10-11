#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$WorkerExecutable,[Parameter(Mandatory)][string]$ArtifactDirectory,
 [Parameter(Mandatory)][string]$CorpusDirectory,[Parameter(Mandatory)][ValidateSet('Managed','Native')][string]$Backend,
 [switch]$Persistent)
$ErrorActionPreference='Stop'
$worker=[IO.Path]::GetFullPath($WorkerExecutable)
$corpus=[IO.Path]::GetFullPath($CorpusDirectory)
$cases=@(
 @{Name='119-thumb-last';File='scan-200.tif';Pages=200;Page=199;Size=128},
 @{Name='119-full';File='scan-200.tif';Pages=200;Page=0;Size=1200},
 @{Name='1000-thumb-last';File='scan-1000.tif';Pages=1000;Page=999;Size=128},
 @{Name='1000-full-last';File='scan-1000.tif';Pages=1000;Page=999;Size=1200},
 @{Name='mega-thumb-last';File='mega-8.tif';Pages=8;Page=7;Size=128},
 @{Name='mega-full';File='mega-8.tif';Pages=8;Page=0;Size=1200},
 @{Name='mega-region';File='mega-8.tif';Pages=8;Page=7;Size=768;Region=@{X=100;Y=100;Width=480;Height=640;FlipX=$false;FlipY=$false}},
 @{Name='pdf1000-full-last';File='vector-1000.pdf';Pages=1000;Page=999;Size=1200},
 @{Name='pdf-mega-full';File='mega-8.pdf';Pages=8;Page=0;Size=1200})
$hashes=@{}
foreach($name in @($cases.File | Sort-Object -Unique)){$hashes[$name]=(Get-FileHash -LiteralPath (Join-Path $corpus $name)).Hash}
$results=[Collections.Generic.List[object]]::new()
$process=$null
try{
foreach($case in $cases){
 $timer=[Diagnostics.Stopwatch]::StartNew()
 $source=Join-Path $corpus $case.File
 $request=[ordered]@{FilePath=$source;PageIndex=$case.Page;MaxWidth=$case.Size;MaxHeight=$case.Size;QuarterTurns=0;ExpectedBytes=(Get-Item -LiteralPath $source).Length;ExpectedFormat=$(if($case.File.EndsWith('.pdf')){'PDF'}else{'TIF'});ExpectedPages=$case.Pages;ProbeOnly=$false}
 if($case.Region){$request.Region=$case.Region}
 $start=[Diagnostics.ProcessStartInfo]::new($worker,$(if($Persistent){'--stdio'}else{'--render-once-stdio'}))
 $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardInput=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
 if(-not $Persistent -or $null -eq $process){
  $process=[Diagnostics.Process]::Start($start);$ticks=$process.StartTime.ToUniversalTime().Ticks;$processId=$process.Id
  $errors=$process.StandardError.ReadToEndAsync()
 }
 function Read-Exact([IO.Stream]$Stream,[byte[]]$Buffer){
  $offset=0
  while($offset -lt $Buffer.Length){
   $remaining=[int][Math]::Max(1,60000-$timer.ElapsedMilliseconds)
   if($timer.ElapsedMilliseconds -ge 60000){throw 'CORPUS_WORKER_DEADLINE'}
   $read=$Stream.ReadAsync($Buffer,$offset,$Buffer.Length-$offset)
   if(-not $read.Wait($remaining)){throw 'CORPUS_WORKER_DEADLINE'}
   $received=$read.GetAwaiter().GetResult();if($received -le 0){throw 'CORPUS_TRUNCATED_RESPONSE'};$offset+=$received
  }
 }
 try{
  $json=[Text.Encoding]::UTF8.GetBytes(($request | ConvertTo-Json -Depth 3 -Compress))
  $prefix=[BitConverter]::GetBytes([int]$json.Length)
  $process.StandardInput.BaseStream.Write($prefix,0,4);$process.StandardInput.BaseStream.Write($json,0,$json.Length)
  if($Persistent){$process.StandardInput.BaseStream.Flush()}else{$process.StandardInput.Close()}
  Read-Exact $process.StandardOutput.BaseStream $prefix
  $length=[BitConverter]::ToInt32($prefix,0);if($length -lt 1 -or $length -gt 8192){throw 'CORPUS_INVALID_HEADER'}
  $header=New-Object byte[] $length;Read-Exact $process.StandardOutput.BaseStream $header
  $reply=[Text.Encoding]::UTF8.GetString($header) | ConvertFrom-Json
  if($reply.Error -or $reply.PageCount -ne $case.Pages -or $reply.ByteCount -lt 1 -or $reply.ByteCount -gt 16000000){throw ('CORPUS_DECODE_FAILED '+$case.Name+' '+$reply.Error)}
  if($reply.TiffDiagnostics.Identity.Backend -ne $Backend){throw 'CORPUS_BACKEND_MISMATCH'}
  $pixels=New-Object byte[] ([int]$reply.ByteCount);Read-Exact $process.StandardOutput.BaseStream $pixels
  if(-not $Persistent){
   if(-not $process.WaitForExit([int][Math]::Max(1,60000-$timer.ElapsedMilliseconds)) -or $process.ExitCode -ne 0){throw 'CORPUS_WORKER_EXIT_FAILED'}
   $null=$errors.GetAwaiter().GetResult()
  }
  $sha=[Security.Cryptography.SHA256]::Create()
  try{$pixelHash=[BitConverter]::ToString($sha.ComputeHash($pixels)).Replace('-','')}finally{$sha.Dispose()}
  $results.Add([ordered]@{Case=$case.Name;File=$case.File;SourceSha256=$hashes[$case.File];PageIndex=$case.Page;PageCount=$reply.PageCount;Width=$reply.Width;Height=$reply.Height;FrameSha256=$pixelHash;Backend=$Backend;WorkerSha256=(Get-FileHash -LiteralPath $worker).Hash;WorkerPid=$processId;WorkerStartUtcTicks=$ticks;WorkerExited=$true;WallMilliseconds=$timer.ElapsedMilliseconds;DecodeMilliseconds=$reply.DecodeMilliseconds;Diagnostics=$reply.TiffDiagnostics;PerformanceAcceptance=$false})
 }finally{
  if(-not $Persistent){
   if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $ticks){$process.Kill();$null=$process.WaitForExit(10000)}
   $process.Dispose();$process=$null
  }
 }
 if($Persistent){$results[$results.Count-1]['WorkerExited']=$false;$results[$results.Count-1]['Transport']='Persistent'}
 [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'corpus-smoke.json'),(ConvertTo-Json -InputObject @($results.ToArray()) -Depth 10),[Text.UTF8Encoding]::new($false))
}
if($Persistent){
 $process.StandardInput.Close()
 if(-not $process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'CORPUS_SESSION_EXIT_FAILED'}
 $null=$errors.GetAwaiter().GetResult()
 foreach($row in $results){$row['Transport']='Persistent';$row['WorkerExited']=$true}
 [IO.File]::WriteAllText((Join-Path $ArtifactDirectory 'corpus-smoke.json'),(ConvertTo-Json -InputObject @($results.ToArray()) -Depth 10),[Text.UTF8Encoding]::new($false))
}
foreach($name in $hashes.Keys){if((Get-FileHash -LiteralPath (Join-Path $corpus $name)).Hash -ne $hashes[$name]){throw 'CORPUS_SOURCE_CHANGED'}}
Write-Output ('Passed existing corpus cases: '+$results.Count)
}finally{
 if($null -ne $process){
  if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $ticks){$process.Kill();if(-not $process.WaitForExit(10000)){throw 'CORPUS_OWNED_EXIT_UNCONFIRMED'}}
  $process.Dispose()
 }
}
