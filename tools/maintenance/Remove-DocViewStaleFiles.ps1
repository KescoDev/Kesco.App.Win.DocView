#requires -Version 5.1
<#
.SYNOPSIS
Preview or remove known stale DocView/compilation artifacts. Preview is the default.
.DESCRIPTION
No process termination, permission changes, Git cleanup or following reparse points.
Protects source/worktrees, archives, canonical performance corpus and delivered packages.
Only -Apply deletes. -IncludeBuildOutputs additionally considers old project bin/obj;
it skips tracked files and active/unknown build processes. Reports stay outside targets.
.EXAMPLE
& C:\docView_migration\Remove-DocViewStaleFiles.ps1
.EXAMPLE
& C:\docView_migration\Remove-DocViewStaleFiles.ps1 -Apply
.EXAMPLE
& C:\docView_migration\Remove-DocViewStaleFiles.ps1 -IncludeBuildOutputs
#>
[CmdletBinding(SupportsShouldProcess=$true,ConfirmImpact='Medium')]
param([switch]$Apply,
    [ValidateRange(1,8760)][int]$MinimumAgeHours=24,
    [switch]$IncludeBuildOutputs,
    [string]$MigrationRoot='C:\docView_migration',
    [string]$TempRoot=([IO.Path]::GetTempPath()),
    [string]$ReportDirectory)
$ErrorActionPreference='Stop'
$migration=[IO.Path]::GetFullPath($MigrationRoot).TrimEnd('\')
$temporary=[IO.Path]::GetFullPath($TempRoot).TrimEnd('\')
foreach($root in @($migration,$temporary)){
    if($root -eq [IO.Path]::GetPathRoot($root).TrimEnd('\') -or -not(Test-Path -LiteralPath $root -PathType Container)){
        throw 'A non-root existing directory is required.'
    }
}
$cutoff=[DateTime]::UtcNow.AddHours(-$MinimumAgeHours)
$session=(Get-Process -Id $PID).SessionId
if(-not$ReportDirectory){$ReportDirectory=Join-Path $migration ('cleanup-reports\'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')+'-'+[guid]::NewGuid().ToString('N').Substring(0,8))}
$report=[IO.Path]::GetFullPath($ReportDirectory).TrimEnd('\')
if($report.StartsWith($temporary+'\',[StringComparison]::OrdinalIgnoreCase) -or
    -not$report.StartsWith($migration+'\cleanup-reports\',[StringComparison]::OrdinalIgnoreCase)){
    throw 'Reports must be below MigrationRoot\cleanup-reports, outside TEMP and deletion targets.'
}
$plan=[Collections.Generic.List[object]]::new()
$skipped=[Collections.Generic.List[object]]::new()
$results=[Collections.Generic.List[object]]::new()
$seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$preserved=@('All source/worktrees/.git and scripts','TestArchive, TestCorpus, legacy/addons, deployment dependencies',
    'Entire docview-img-perf-* (including corpus/source/corpus.zip)','All evidence/logs outside the explicit scratch allowlist',
    'Delivered bb2640f self-contained and 4fdb22f private-runtime packages','Other applications caches and .net extraction cache')
function Write-Json([string]$File,$Value){
    [IO.File]::WriteAllText($File,($Value|ConvertTo-Json -Depth 8)+[Environment]::NewLine,(New-Object Text.UTF8Encoding($true)))
}
function Assert-Path([string]$Path,[string]$Boundary){
    $full=[IO.Path]::GetFullPath($Path).TrimEnd('\')
    if(-not$full.StartsWith($Boundary+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Target outside declared boundary or boundary itself.'}
    $walk=$full
    while($true){
        $item=Get-Item -LiteralPath $walk -Force -ErrorAction Stop
        if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse-point ancestry refused.'}
        if($walk.Equals($Boundary,[StringComparison]::OrdinalIgnoreCase)){break}
        $walk=[IO.Path]::GetDirectoryName($walk)
    }
    return $full
}
function Read-Tree([string]$Path,[string]$Boundary){
    $full=Assert-Path $Path $Boundary
    $item=Get-Item -LiteralPath $full -Force
    $latest=$item.LastWriteTimeUtc;if($item.CreationTimeUtc-gt$latest){$latest=$item.CreationTimeUtc}
    $bytes=0L;$files=0L;$directories=0L
    $stack=[Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $fileList=[Collections.Generic.List[IO.FileInfo]]::new()
    if($item.PSIsContainer){$stack.Push([IO.DirectoryInfo]::new($full))}else{$bytes=$item.Length;$files=1;$fileList.Add([IO.FileInfo]::new($full))}
    while($stack.Count){
        $directory=$stack.Pop();$directories++
        foreach($child in $directory.EnumerateFileSystemInfos()){
            if($child.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Tree containing reparse points refused.'}
            if($child.Name -eq '.git'){throw 'Tree containing Git metadata refused.'}
            if($child.Name -eq 'DocumentEditingHostService.cs'){throw 'Protected user source file refused.'}
            if($child.LastWriteTimeUtc -gt $latest){$latest=$child.LastWriteTimeUtc}
            if($child.CreationTimeUtc -gt $latest){$latest=$child.CreationTimeUtc}
            if($child -is [IO.DirectoryInfo]){$stack.Push($child)}else{$bytes+=$child.Length;$files++;$fileList.Add($child)}
        }
    }
    [pscustomobject]@{Path=$full;Bytes=$bytes;Files=$files;Directories=$directories;LatestTicks=$latest.Ticks;
        CreatedTicks=$item.CreationTimeUtc.Ticks;IsDirectory=[bool]$item.PSIsContainer;FileList=$fileList.ToArray()}
}
function Read-Processes{
    # Private command lines are used only for path matching; never exported/logged.
    $script:processes=@(Get-CimInstance Win32_Process -OperationTimeoutSec 10 -ErrorAction Stop|Where-Object ProcessId -ne $PID)
    $script:processRead=[DateTime]::UtcNow
}
function Busy-Reason([string]$Path,[string]$Kind,[string]$Owner){
    foreach($process in $script:processes){
        foreach($value in @($process.ExecutablePath,$process.CommandLine)){
            if($value -and $value.IndexOf($Path,[StringComparison]::OrdinalIgnoreCase)-ge0){return 'LiveProcessReferencesTarget'}
            if($Kind-eq'BuildOutput'-and$value-and$value.IndexOf($Owner,[StringComparison]::OrdinalIgnoreCase)-ge0){return 'LiveProcessReferencesBuildOwner'}
        }
        $builder=$process.Name -match '^(dotnet|MSBuild|testhost|VBCSCompiler|csc|vbc|setup|msiexec)\.exe$'
        if($builder -and $Kind-in@('BuildOutput','CompilerScratch','EmptyCompilerTemp')){return 'BuildOrInstallProcessActive'}
        # Unknown foreign-session shells do not become a global cleanup/stand lock.
        # Readable references above still protect their exact targets in any session.
        if($process.SessionId-eq$session-and$process.Name-match'^(powershell|pwsh|cmd)\.exe$'){
            if([string]::IsNullOrWhiteSpace($process.CommandLine)){return 'ShellCommandLineUnavailable'}
            if($Kind-eq'BuildOutput'-and$process.CommandLine-match'(?i)\bdotnet\s+(build|test|publish)|Invoke-.*Tests|tools[\\/]validation'){
                return 'BuildShellWithUnknownWorkingDirectory'
            }
        }
        if($Kind-ne'EmptyCompilerTemp'-and$process.Name-match'(?i)DocView|CefSharp\.BrowserSubprocess'-and[string]::IsNullOrWhiteSpace($process.CommandLine)){
            return 'RelevantProcessCommandLineUnavailable'
        }
    }
    return $null
}
function Add-Target([string]$Path,[string]$Boundary,[string]$Kind,[string]$Owner,[bool]$KnownCancelled=$false){
    if(-not(Test-Path -LiteralPath $Path)){return}
    try{
        $tree=Read-Tree $Path $Boundary
        if(-not$seen.Add($tree.Path)){return}
        if(-not$KnownCancelled-and$tree.LatestTicks-ge$cutoff.Ticks){return}
        if($Kind-eq'EmptyCompilerTemp'-and($tree.Files-ne0-or$tree.Directories-ne1)){return}
        $busy=Busy-Reason $tree.Path $Kind $Owner
        if($busy){$skipped.Add([pscustomobject]@{Path=$tree.Path;Reason=$busy});return}
        $plan.Add([pscustomobject]@{Path=$tree.Path;Boundary=$Boundary;Kind=$Kind;Owner=$Owner;Bytes=$tree.Bytes;Files=$tree.Files;
            Directories=$tree.Directories;LatestTicks=$tree.LatestTicks;CreatedTicks=$tree.CreatedTicks;IsDirectory=$tree.IsDirectory;
            KnownCancelled=$KnownCancelled})
    }catch{$skipped.Add([pscustomobject]@{Path=$Path;Reason=$_.Exception.GetType().Name})}
}
Read-Processes
foreach($directory in Get-ChildItem -LiteralPath $temporary -Directory -Force){
    if($directory.Attributes-band[IO.FileAttributes]::ReparsePoint){continue}
    if($directory.Name-match'^MSBuildTemp[0-9a-f]{32}$'){
        Add-Target $directory.FullName $temporary 'CompilerScratch' $null
    }elseif($directory.Name-match'^[a-z0-9]{8}\.[a-z0-9]{3}$'){
        # A random name alone never authorizes deleting data; only empty directories qualify.
        $entries=$null
        try{
            $entries=$directory.EnumerateFileSystemInfos().GetEnumerator()
            if(-not$entries.MoveNext()){Add-Target $directory.FullName $temporary 'EmptyCompilerTemp' $null}
        }catch{$skipped.Add([pscustomobject]@{Path=$directory.FullName;Reason='DirectoryUnreadable'})}
        finally{if($entries-is[IDisposable]){$entries.Dispose()}}
    }elseif($directory.Name-match'^docview-ie-publish(?:-final)?-[0-9a-f]{24,32}$'){
        Add-Target $directory.FullName $temporary 'OldTempBinaryCopy' $null
    }elseif($directory.Name-match'^DocView-B20-domain-copy-[0-9a-f]{32}$'){
        $result=Join-Path $directory.FullName 'result.json'
        if(Test-Path -LiteralPath $result){
            try{
                $completed=Get-Content -LiteralPath $result -Raw -Encoding UTF8|ConvertFrom-Json
                if($completed.Success-eq$true){Add-Target (Join-Path $directory.FullName 'restored package') $temporary 'CompletedRestoredBinaryCopy' $null}
            }catch{$skipped.Add([pscustomobject]@{Path=$result;Reason='CompletionReceiptUnreadable'})}
        }
    }
}
# This exact A publication was cancelled at the user's request; it is NOT the delivered ZIP.
# A receipt/source match is required. No broad wildcard cleanup of publish/Release/dependencies.
$abandoned=Join-Path $migration 'publish\DocView-win-x64-B19B20 Current А 3352f18c497e482381e177559ac68fea'
$abandonedReceipt=Join-Path $abandoned 'publish-receipt.json'
if(Test-Path -LiteralPath $abandonedReceipt){
    try{
        $receipt=Get-Content -LiteralPath $abandonedReceipt -Raw -Encoding UTF8|ConvertFrom-Json
        if($receipt.SourceBaselineCommit-eq'a338468131ed3e3f4b3fac84991dbfe6fde25302'){
            foreach($target in @($abandoned,($abandoned+'.zip'),($abandoned+'.zip.sha256'),($abandoned+'.manifest.sha256'))){
                Add-Target $target $migration 'KnownCancelledPublication' $null $true
            }
        }
    }catch{$skipped.Add([pscustomobject]@{Path=$abandoned;Reason='PublicationReceiptUnreadable'})}
}
if($IncludeBuildOutputs){
    foreach($repo in Get-ChildItem -LiteralPath $migration -Directory -Force){
        if($repo.Name-match'(?i)old|legacy|archive|corpus|dependencies|deployment|publish|release'-or
            -not(Test-Path -LiteralPath (Join-Path $repo.FullName '.git'))){continue}
        if($repo.Attributes-band[IO.FileAttributes]::ReparsePoint){continue}
        try{
            $trackedRaw=(@(& git -C $repo.FullName ls-files -z 2>$null)-join"`n")
            if($LASTEXITCODE-ne0){throw 'Git inventory failed'}
        }catch{$skipped.Add([pscustomobject]@{Path=$repo.FullName;Reason='GitInventoryUnavailable'});continue}
        $tracked=@($trackedRaw.Split([char]0))
        $stack=[Collections.Generic.Stack[IO.DirectoryInfo]]::new()
        foreach($name in @('src','tests','tools')){$part=Join-Path $repo.FullName $name;if(Test-Path -LiteralPath $part -PathType Container){$stack.Push([IO.DirectoryInfo]::new($part))}}
        while($stack.Count){
            $project=$stack.Pop()
            if($project.Attributes-band[IO.FileAttributes]::ReparsePoint){continue}
            if(@($project.GetFiles('*.csproj')).Count){
                foreach($name in @('bin','obj')){
                    $target=Join-Path $project.FullName $name
                    $relative=$target.Substring($repo.FullName.Length+1).Replace('\','/')+'/'
                    if(@($tracked|Where-Object {$_.StartsWith($relative,[StringComparison]::OrdinalIgnoreCase)}).Count){
                        $skipped.Add([pscustomobject]@{Path=$target;Reason='TrackedFilesInBuildOutput'});continue
                    }
                    Add-Target $target $migration 'BuildOutput' $repo.FullName
                }
            }
            foreach($child in $project.GetDirectories()){
                if($child.Name-notin@('bin','obj','.git','node_modules','packages')-and-not($child.Attributes-band[IO.FileAttributes]::ReparsePoint)){$stack.Push($child)}
            }
        }
    }
}
foreach($target in $plan){
    if($report.StartsWith($target.Path+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Report would be inside deletion target.'}
}
$null=New-Item -ItemType Directory -Path $report -Force -WhatIf:$false
$null=Assert-Path $report $migration
$ordered=@($plan|Sort-Object Bytes -Descending)
$total=0L;foreach($target in $ordered){$total+=$target.Bytes}
Write-Json (Join-Path $report 'plan.json') ([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Apply=[bool]$Apply;MinimumAgeHours=$MinimumAgeHours;
    MigrationRoot=$migration;TempRoot=$temporary;IncludeBuildOutputs=[bool]$IncludeBuildOutputs;Candidates=$ordered;Bytes=$total;Preserved=$preserved;Skipped=$skipped.ToArray()})
$ordered|Select-Object Kind,Path,Bytes,Files,@{n='LatestUtc';e={[DateTime]::new($_.LatestTicks,[DateTimeKind]::Utc).ToString('o')}}|
    Export-Csv -LiteralPath (Join-Path $report 'plan.csv') -NoTypeInformation -Encoding UTF8
Write-Host ('Candidates: {0}; {1:N2} GiB; report: {2}'-f$ordered.Count,($total/1GB),$report)
$ordered|Select-Object -First 15 Kind,@{n='GiB';e={[math]::Round($_.Bytes/1GB,3)}},Path|Format-Table -AutoSize|Out-Host
if(-not$Apply){Write-Host 'Preview only. Use the same arguments with -Apply to delete after fresh checks.';return}
$index=0
foreach($target in $ordered){
    $index++
    if(($index%100)-eq0){Write-Progress -Activity 'Removing validated stale artifacts' -Status "$index / $($ordered.Count)" -PercentComplete ([int](100*$index/[math]::Max(1,$ordered.Count)))}
    try{
        if(-not(Test-Path -LiteralPath $target.Path)){continue}
        if(([DateTime]::UtcNow-$script:processRead).TotalSeconds-ge2){Read-Processes}
        $busy=Busy-Reason $target.Path $target.Kind $target.Owner
        if($busy){throw $busy}
        $now=Read-Tree $target.Path $target.Boundary
        if($now.CreatedTicks-ne$target.CreatedTicks-or$now.LatestTicks-ne$target.LatestTicks-or$now.Bytes-ne$target.Bytes-or
            $now.Files-ne$target.Files-or$now.Directories-ne$target.Directories-or$now.IsDirectory-ne$target.IsDirectory){throw 'TargetChangedSinceInventory'}
        if(-not$target.KnownCancelled-and$now.LatestTicks-ge$cutoff.Ticks){throw 'TargetNoLongerStale'}
        if($PSCmdlet.ShouldProcess($target.Path,'Delete validated stale artifact')){
            # Absolute target and complete tree were validated above; one shell, literal paths.
            if($now.IsDirectory){Remove-Item -LiteralPath $now.Path -Recurse -Force -ErrorAction Stop}
            else{Remove-Item -LiteralPath $now.Path -Force -ErrorAction Stop}
            if(Test-Path -LiteralPath $now.Path){throw 'TargetStillExists'}
            $results.Add([pscustomobject]@{Path=$target.Path;Status='Deleted';Bytes=$target.Bytes})
        }else{$results.Add([pscustomobject]@{Path=$target.Path;Status='WhatIfOrDeclined';Bytes=0})}
    }catch{$results.Add([pscustomobject]@{Path=$target.Path;Status='SkippedOrFailed';Bytes=0;Reason=$_.Exception.Message})}
}
Write-Progress -Activity 'Removing validated stale artifacts' -Completed
Write-Json (Join-Path $report 'result.json') ([pscustomobject]@{Utc=[DateTime]::UtcNow.ToString('o');Results=$results.ToArray()})
$deleted=@($results|Where-Object Status -eq 'Deleted');$failed=@($results|Where-Object Status -eq 'SkippedOrFailed')
Write-Host ('Deleted: {0}; skipped/failed: {1}; result: {2}'-f$deleted.Count,$failed.Count,(Join-Path $report 'result.json'))
if($failed.Count){Write-Warning 'Some targets were retained. See result.json; no processes, permissions or services were changed.'}
