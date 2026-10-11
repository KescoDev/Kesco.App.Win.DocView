[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SeriesDirectory)
$ErrorActionPreference='Stop'
$admission=Get-Content (Join-Path $SeriesDirectory 'backend-admission.json') -Raw -Encoding UTF8|ConvertFrom-Json
$runs=Get-Content (Join-Path $SeriesDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$probe=Get-Content (Join-Path $SeriesDirectory 'backend-identity-probe.json') -Raw -Encoding UTF8|ConvertFrom-Json
$receipts=@()
foreach($run in $runs){
    $ownerPath=Join-Path $run.Output 'owned-process.json'
    $resourcePath=Join-Path $run.Output 'owned-resources.json'
    $events=0;$wrong=0;$malformed=0;$backends=@{};$hashes=@();$owner=$null
    if(Test-Path $ownerPath){$owner=Get-Content $ownerPath -Raw -Encoding UTF8|ConvertFrom-Json}
    foreach($file in Get-ChildItem (Join-Path $run.Output 'Logs') -Recurse -Filter '*.jsonl' -ErrorAction SilentlyContinue){
        foreach($line in [IO.File]::ReadLines($file.FullName)){
            try{$entry=$line|ConvertFrom-Json}catch{$malformed++;continue}
            $p=$entry.Properties
            if($p.EventId.Id -ne 2104 -or !$owner -or $p.ProcessId -ne $owner.Id){continue}
            $operation=[guid]::Empty;$workerOperation=[guid]::Empty
            if(![guid]::TryParse([string]$p.OperationId,[ref]$operation) -or ![guid]::TryParse([string]$p.WorkerOperationId,[ref]$workerOperation) -or $operation -eq [guid]::Empty -or $workerOperation -eq [guid]::Empty){continue}
            if($p.TiffBackend -notin @('Managed','Native')){$wrong++;continue}
            $events++;$backends[[string]$p.TiffBackend]=$true
        }
    }
    if(Test-Path $resourcePath){$resource=Get-Content $resourcePath -Raw -Encoding UTF8|ConvertFrom-Json;foreach($process in $resource.Processes){if($process.ExecutableSha256){$hashes+=[string]$process.ExecutableSha256}}}
    $distinctHashes=@($hashes|Select-Object -Unique)
    $known=$probe.Known -and $admission.ProbeMatchesCompiled -and $events -gt 0 -and $wrong -eq 0 -and $malformed -eq 0 -and $backends.Count -eq 1 -and $backends.ContainsKey([string]$probe.Actual) -and $distinctHashes.Count -eq 1 -and $distinctHashes[0] -eq $probe.WorkerExecutableSha256
    $receipts+=[pscustomobject]@{Iteration=$run.Iteration;RuntimeIdentityEstablished=[bool]$known;Requested=$admission.Requested;Compiled=$admission.Compiled;Actual=$(if($known){$probe.Actual}else{'UNKNOWN'});CorrelatedOwnGuiEvents=$events;InvalidBackendEvents=$wrong;MalformedLogLines=$malformed;VerifiedOwnWorkerHashes=$distinctHashes;EvidenceScope='Own job worker executable hashes plus own primary runtime Event2104 operation/worker joins; not proof of complete codec coverage'}
}
$receipts|ConvertTo-Json -Depth 5|Set-Content (Join-Path $SeriesDirectory 'gui-backend-identity.json') -Encoding UTF8
$receipts
