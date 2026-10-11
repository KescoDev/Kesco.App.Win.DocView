#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory,[Parameter(Mandatory)][string]$ArtifactDirectory,
 [ValidateRange(1,2147483647)][int]$DocumentId=119,[string]$Printer)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$package=[IO.Path]::GetFullPath($PackageDirectory)
$artifact=[IO.Path]::GetFullPath($ArtifactDirectory)
if($package.Contains('"') -or $artifact.Contains('"')){throw 'LITERAL_PATH_REQUIRED'}
if(Test-Path $artifact){throw 'FRESH_ARTIFACTS_REQUIRED'}
$null=New-Item -ItemType Directory -Path $artifact
$session=[Diagnostics.Process]::GetCurrentProcess().SessionId
foreach($resident in Get-Process -Name DocView -ErrorAction SilentlyContinue){if($resident.SessionId -eq $session){throw 'EXISTING_RESIDENT_NOT_OWNED'}}
$process=$null;$startTicks=0;$result=$null;$natural=$false;$script:phase='Start'
$script:invokeFailures=[Collections.Generic.List[object]]::new()
function OwnedElement([string]$Id,[string]$Name=''){
 if(-not $process -or $process.HasExited){return $null}
 if($process.StartTime.ToUniversalTime().Ticks -ne $startTicks -or $process.SessionId -ne $session){throw 'OWN_IDENTITY_CHANGED'}
 $conditions=[Collections.Generic.List[Windows.Automation.Condition]]::new()
 $conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
 $conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))
 if($Name){$conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$Name))}
 $matches=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.AndCondition]::new($conditions.ToArray()))
 if($matches.Count -gt 1){throw 'OWN_CONTROL_NOT_UNIQUE'}
 if($matches.Count -eq 1){return $matches[0]}
 return $null
}
function Child($Owner,[string]$Id){$Owner.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id))}
function Wait([scriptblock]$Predicate,[string]$Step){
 $timer=[Diagnostics.Stopwatch]::StartNew()
 while(-not (& $Predicate)){if($timer.Elapsed.TotalSeconds -gt 30){throw ('PREDICATE_DEADLINE:'+ $Step)};Start-Sleep -Milliseconds 50}
}
function Invoke($Element){
 if(-not $Element -or -not $Element.Current.IsEnabled){throw 'OWN_CONTROL_NOT_READY'}
 if($Element.Current.ProcessId -ne $process.Id){throw 'FOREIGN_CONTROL'}
 $id=$Element.Current.AutomationId;$script:phase='Invoke:'+ $id
 try{$Element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()}
 catch{
  # A provider may lose its target while an invoked close/modal action completes.
  # Preserve the HRESULT; only the caller's actual postcondition can establish success.
  $state=@()
  $windows=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id))
  foreach($window in $windows){try{$state+=@{Control=$window.Current.AutomationId;Enabled=$window.Current.IsEnabled;Offscreen=$window.Current.IsOffscreen;Interaction=[string]$window.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Current.WindowInteractionState}}catch{}}
  $script:invokeFailures.Add([ordered]@{Control=$id;HResult=$_.Exception.GetBaseException().HResult;OwnedWindows=$state})
 }
}
function Refusal {
 foreach($file in Get-ChildItem (Join-Path $artifact 'Logs') -Filter 'docview*.jsonl' -Recurse -File -ErrorAction SilentlyContinue){
  foreach($line in Get-Content $file.FullName -Encoding UTF8 -Tail 1000){
   if($line -notmatch 'Print chooser refused|Editor output refused with|Editor capture refused'){continue}
   try{$record=$line | ConvertFrom-Json;$fields=$record.Properties
    if($fields.IssueCode){return [ordered]@{IssueCode=[string]$fields.IssueCode;Step=[string]$fields.Step;Outcome=[string]$fields.Outcome;OperationId=[string]$fields.OperationId;RequestId=[string]$fields.RequestId}}
   }catch{}
  }
 }
 return $null
}
try{
 $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $package 'DocView.exe'))
 $start.UseShellExecute=$false;$start.WorkingDirectory=$package
 $start.Arguments='--full-page-cache false --log-level Debug --log-directory "'+(Join-Path $artifact 'Logs')+'" ID='+$DocumentId
 $start.EnvironmentVariables['DOCVIEW_NATIVE_PRINT_ENABLED']='0'
 $start.EnvironmentVariables['DOCVIEW_CODEC_INTERVALS']='1'
 if($Printer){$start.EnvironmentVariables['DOCVIEW_NATIVE_PRINTER']=$Printer}
 $process=[Diagnostics.Process]::Start($start);$null=$process.Handle;$startTicks=$process.StartTime.ToUniversalTime().Ticks
 [ordered]@{Id=$process.Id;StartUtcTicks=$startTicks;SessionId=$session;Source='Own focused chooser invocation';PhysicalSubmissionEnabled=$false} | ConvertTo-Json | Set-Content (Join-Path $artifact 'owned-process.json') -Encoding UTF8
 $script:document=$null
 Wait { $news=OwnedElement 'Settings.News.Close';if($news -and $news.Current.IsEnabled){Invoke $news};$script:document=OwnedElement 'Document.Window' ('Документ '+$DocumentId);$script:document -and (Child $script:document 'Preview.Edit').Current.IsEnabled } 'document-edit-ready'
 Invoke (Child $script:document 'Preview.Edit')
 $script:editor=$null
 Wait {$script:editor=OwnedElement 'Editor.Window';$print=OwnedElement 'Editor.PrintSelected';$print -and $print.Current.IsEnabled} 'editor-print-ready'
 $range=OwnedElement 'Editor.PageRanges';$range.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('1')
 $timer=[Diagnostics.Stopwatch]::StartNew();Invoke (OwnedElement 'Editor.PrintSelected')
 $script:chooser=$null;$script:refusal=$null
 Wait {$script:chooser=OwnedElement 'B16.Print';$script:refusal=Refusal;$script:chooser -or $script:refusal} 'chooser-or-typed-refusal'
 $timer.Stop()
 if($script:chooser){Invoke (Child $script:chooser 'B16.Close');Wait {-not (OwnedElement 'B16.Print')} 'chooser-cancelled'}
 $result=[ordered]@{DocumentId=$DocumentId;ChooserOpened=[bool]$script:chooser;ChooserCancelled=[bool]$script:chooser;TypedRefusal=$script:refusal;PrepareMilliseconds=$timer.Elapsed.TotalMilliseconds;PhysicalSubmissionEnabled=$false;PhysicalSubmitInvoked=$false;Cache='OFF';WindowLookup='Exact owned process and actual document window title, including top-level windows';PerformanceAcceptance=$false}
}catch{$result=[ordered]@{DocumentId=$DocumentId;ChooserOpened=$false;Phase=$script:phase;FailureType=$_.Exception.GetType().Name;FailureCode=$_.Exception.Message;PhysicalSubmitInvoked=$false;PerformanceAcceptance=$false}}
finally{
 if($process){
  if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $startTicks -and $process.SessionId -eq $session){
   foreach($id in @('B16.Print','Found.DocumentIds.Window','Found.Window','Editor.Window','Document.Window','DocView.MainWindow')){
    try{$windows=[Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$process.Id),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$id)));foreach($window in $windows){$window.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()}}catch{}
   }
   $natural=$process.WaitForExit(10000)
   if(-not $natural -and -not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $startTicks){$process.Kill();$null=$process.WaitForExit(5000)}
  }else{$natural=$process.HasExited}
  $result['MainExited']=$process.HasExited;$result['NaturalMainExit']=$natural;$process.Dispose()
 }
 $result['InvocationObservations']=$script:invokeFailures.ToArray()
 [IO.File]::WriteAllText((Join-Path $artifact 'chooser-proof.json'),($result | ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
}
if($result.FailureType){throw 'FOCUSED_CHOOSER_PROOF_FAILED'}
$result
