[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$rows=@()
foreach($run in $runs){
    $path=Join-Path $run.Output 'owned-cleanup.json'
    if(!(Test-Path $path)){$rows+=[pscustomobject]@{Iteration=$run.Iteration;Id=$null;OriginalVerified=$false;Postmortem='MISSING_ORIGINAL_RECEIPT';OwnedProcessAbsent=$false};continue}
    $receipts=Get-Content $path -Raw -Encoding UTF8|ConvertFrom-Json
    foreach($receipt in $receipts){
        $state='ORIGINAL_VERIFIED';$absent=[bool]$receipt.Exited
        if(!$absent){
            try{
                $process=Get-CimInstance Win32_Process -Filter ('ProcessId='+[int]$receipt.Id)
                if(!$process){$state='PID_ABSENT';$absent=$true}
                elseif($process.CreationDate -and [Math]::Abs($process.CreationDate.ToUniversalTime().Ticks-[long]$receipt.StartUtcTicks) -gt [TimeSpan]::TicksPerMillisecond){$state='PID_REUSED_DIFFERENT_START';$absent=$true}
                else{$state='STILL_PRESENT_OR_METADATA_INCOMPLETE'}
            }catch{$state='CIM_VERIFICATION_UNAVAILABLE'}
        }
        $rows+=[pscustomobject]@{Iteration=$run.Iteration;Id=$receipt.Id;StartUtcTicks=$receipt.StartUtcTicks;OriginalVerified=[bool]$receipt.Exited;Postmortem=$state;OwnedProcessAbsent=$absent}
    }
}
# Read-only supplement; original runner receipts are never rewritten and no process is killed.
$rows|ConvertTo-Json -Depth 4|Set-Content (Join-Path $SeriesDirectory 'cleanup-postmortem.json') -Encoding UTF8
[pscustomobject]@{Receipts=$rows.Count;OriginalUnverified=@($rows|Where-Object {!$_.OriginalVerified}).Count;PostmortemUnverified=@($rows|Where-Object {!$_.OwnedProcessAbsent}).Count}