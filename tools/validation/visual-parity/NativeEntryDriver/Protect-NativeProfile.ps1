param(
    [Parameter(Mandatory)][ValidateSet('Backup','SealAfter','Restore')][string]$Action,
    [Parameter(Mandatory)][string]$RequestFile
)
$ErrorActionPreference='Stop'
# Definition-only handoff: author never runs this against actual settings. Root executes after review.
$known=@('display-profiles.json','ExternalDisplay/external-columns-1.json','ExternalDisplay/external-columns-2.json','ExternalDisplay/external-columns-4.json','ExternalDisplay/external-columns-5.json')
function NoReparse([string]$path){
    $current=[IO.Path]::GetFullPath($path)
    while($current){
        if((Test-Path -LiteralPath $current) -and ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'REPARSE_PATH_REFUSED'}
        $current=[IO.Path]::GetDirectoryName($current)
    }
}
function Qa([string]$path){
    if(-not [IO.Path]::IsPathFullyQualified($path)){throw 'ABSOLUTE_QA_PATH_REQUIRED'}
    $full=[IO.Path]::GetFullPath($path)
    if($full -notmatch '^C:\\Dev\\StandRecovery-[^\\]+\\'){throw 'ROOT_OWNED_QA_PATH_REQUIRED'}
    NoReparse $full;return $full
}
function FileSha([string]$path){NoReparse $path;return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
function ReadPinned([string]$path,[string]$sha){
    $full=Qa $path
    if($sha -notmatch '^[0-9A-Fa-f]{64}$' -or (FileSha $full) -cne $sha.ToUpperInvariant()){throw 'PINNED_RECEIPT_CHANGED'}
    return Get-Content -LiteralPath $full -Raw|ConvertFrom-Json
}
function WriteJson([string]$name,$value){
    $value|ConvertTo-Json -Depth 12|Set-Content -LiteralPath (Join-Path $output $name) -Encoding utf8
}
$requestPath=Qa $RequestFile
$request=Get-Content -LiteralPath $requestPath -Raw|ConvertFrom-Json
$identity=[Security.Principal.WindowsIdentity]::GetCurrent()
try{$sid=$identity.User.Value}finally{$identity.Dispose()}
$selfProcess=[Diagnostics.Process]::GetCurrentProcess()
try{$session=$selfProcess.SessionId}finally{$selfProcess.Dispose()}
$profileRoot=[IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'DocView'))
if($request.SchemaVersion -ne 1 -or $request.UserSid -cne $sid -or [int]$request.SessionId -ne $session -or [IO.Path]::GetFullPath($request.ProfileRoot) -ine $profileRoot -or $env:COMPUTERNAME -ne 'OTR-AGENT-W-DEV'){throw 'EXACT_CURRENT_TEST_PROFILE_BINDING_REQUIRED'}
NoReparse $profileRoot
$output=Qa $request.OutputDirectory
if(Test-Path -LiteralPath $output){throw 'FRESH_QA_OUTPUT_REQUIRED'}
[IO.Directory]::CreateDirectory($output)|Out-Null
function NoOwner{
    foreach($p in [Diagnostics.Process]::GetProcesses()){
        try{
            try{$name=$p.ProcessName}catch [InvalidOperationException]{if($p.HasExited){continue};throw}
            if($name.StartsWith('DocView',[StringComparison]::OrdinalIgnoreCase)){throw "NATIVE_PROFILE_OWNER_PRESENT_PID_$($p.Id)"}
        }finally{$p.Dispose()}
    }
    $sentence='Kesco.DocView|'+$sid+'|'+$session.ToString([Globalization.CultureInfo]::InvariantCulture)+'|production'
    $route='DocView.Launch.v2.'+[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($sentence)))
    if(@([IO.Directory]::EnumerateFiles('\\.\pipe\')|Where-Object{[IO.Path]::GetFileName($_) -ceq $route}).Count){throw 'NATIVE_IPC_OWNER_PRESENT_NO_CONNECT_ATTEMPTED'}
}
function KnownPath([string]$relative){
    if($relative -cnotin $known){throw 'OUTSIDE_KNOWN_SETTINGS_SCOPE'}
    $full=[IO.Path]::GetFullPath((Join-Path $profileRoot $relative))
    if(-not $full.StartsWith($profileRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'PROFILE_PATH_ESCAPE'}
    NoReparse $full;return $full
}
function ExtraNames{
    $directory=Join-Path $profileRoot 'ExternalDisplay';NoReparse $directory
    if(-not (Test-Path -LiteralPath $directory)){return @()}
    return @([IO.Directory]::EnumerateFiles($directory)|ForEach-Object{NoReparse $_;[IO.Path]::GetFileName($_)}|Where-Object{('ExternalDisplay/'+$_) -cnotin $known}|Sort-Object)
}
function Snapshot{
    return @(foreach($relative in $known){
        $path=KnownPath $relative
        if(Test-Path -LiteralPath $path){
            $info=Get-Item -LiteralPath $path
            [pscustomobject]@{RelativePath=$relative;Exists=$true;Sha256=(FileSha $path);Length=$info.Length;LastWriteUtcTicks=$info.LastWriteTimeUtc.Ticks}
        }else{[pscustomobject]@{RelativePath=$relative;Exists=$false;Sha256=$null;Length=0;LastWriteUtcTicks=0}}
    })
}
function SameSnapshot($expected,$actual,[bool]$metadata=$true){
    if(@($expected).Count -ne $known.Count -or @($actual).Count -ne $known.Count){throw 'SETTINGS_SCOPE_CHANGED'}
    foreach($name in $known){
        $a=@($expected|Where-Object RelativePath -CEQ $name);$b=@($actual|Where-Object RelativePath -CEQ $name)
        if($a.Count -ne 1 -or $b.Count -ne 1 -or $a[0].Exists -ne $b[0].Exists -or $a[0].Sha256 -cne $b[0].Sha256 -or ($metadata -and ($a[0].Length -ne $b[0].Length -or $a[0].LastWriteUtcTicks -ne $b[0].LastWriteUtcTicks))){throw 'CONCURRENT_OR_UNOWNED_SETTINGS_CHANGE_REFUSED'}
    }
}
function ValidateBackup($backup){
    if($backup.SchemaVersion -ne 1 -or $backup.Purpose -cne 'A66_NATIVE_PROFILE_BACKUP' -or -not $backup.CaptureComplete -or $backup.UserSid -cne $sid -or $backup.SessionId -ne $session -or [IO.Path]::GetFullPath($backup.ProfileRoot) -ine $profileRoot -or @($backup.Files).Count -ne $known.Count){throw 'PROFILE_BACKUP_BINDING_MISMATCH'}
    foreach($name in $known){
        $row=@($backup.Files|Where-Object RelativePath -CEQ $name)
        if($row.Count -ne 1){throw 'BACKUP_SCOPE_MISMATCH'}
        if($row[0].Exists){$null=ReadPinnedBytes $row[0].BackupFile $row[0].Sha256}
    }
}
function ReadPinnedBytes([string]$path,[string]$sha){$full=Qa $path;if((FileSha $full) -cne $sha){throw 'BACKUP_BYTES_PIN_MISMATCH'};return ,([IO.File]::ReadAllBytes($full))}
function ValidateFinishedOwner($owner,$result){
    if($owner.Purpose -cne 'A66_ROOT_OWNED_NATIVE_MAIN_TREE' -or $owner.TargetKind -cne 'NativeMain' -or -not $owner.RootCreatedProcess -or -not $owner.JobAssignedBeforeResume -or -not $owner.JobMembershipConfirmedBeforeResume -or $owner.NativeValidation.ProfileBackupSha256 -cne $request.BackupSha256 -or $result.TargetKind -cne 'NativeMain' -or $result.RootPid -ne $owner.Pid -or $result.RootProcessStartedUtc -cne $owner.ProcessStartedUtc -or -not $result.RootNaturalExitObserved -or $result.RootExitCode -ne 0 -or $result.CleanupForced -or $result.TimedOut -or $result.FinalJob.ActiveProcesses -ne 0){throw 'CLEAN_OWNED_NATIVE_TREE_EXIT_PROOF_REQUIRED'}
}
$locks=[Collections.Generic.List[IO.FileStream]]::new()
$moves=[Collections.Generic.List[object]]::new()
try{
    NoOwner
    if($Action -eq 'Backup'){
        $files=@(foreach($relative in $known){
            $path=KnownPath $relative
            if(Test-Path -LiteralPath $path){
                $profileInputStream=[IO.FileStream]::new($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
                try{
                    $info=Get-Item -LiteralPath $path
                    $destination=Join-Path $output ('baseline-'+$known.IndexOf($relative)+'.bin')
                    $copy=[IO.FileStream]::new($destination,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
                    try{$profileInputStream.CopyTo($copy)}finally{$copy.Dispose()}
                    [pscustomobject]@{RelativePath=$relative;Exists=$true;Sha256=(FileSha $destination);BackupFile=$destination;Length=$info.Length;LastWriteUtcTicks=$info.LastWriteTimeUtc.Ticks}
                }finally{$profileInputStream.Dispose()}
            }else{[pscustomobject]@{RelativePath=$relative;Exists=$false;Sha256=$null;BackupFile=$null;Length=0;LastWriteUtcTicks=0}}
        })
        $extras=@(ExtraNames);NoOwner;SameSnapshot $files (Snapshot)
        WriteJson 'backup.json' ([ordered]@{SchemaVersion=1;Purpose='A66_NATIVE_PROFILE_BACKUP';UserSid=$sid;SessionId=$session;ProfileRoot=$profileRoot;ObservedUtc=[DateTime]::UtcNow.ToString('O');CaptureComplete=$true;Files=$files;ExtraExternalNames=$extras;Scope='Only five known settings files; no registry/journal/mail/print mutation'})
    }else{
        $backup=ReadPinned $request.BackupFile $request.BackupSha256;ValidateBackup $backup
        if($Action -eq 'SealAfter'){
            $owner=ReadPinned $request.OwnerFile $request.OwnerSha256;$result=ReadPinned $request.RunnerResultFile $request.RunnerResultSha256
            ValidateFinishedOwner $owner $result
            if(([DateTime]::UtcNow-([DateTime]$result.FinishedUtc).ToUniversalTime()).TotalMinutes -gt 2){throw 'FRESH_POSTFLIGHT_REQUIRED'}
            $files=Snapshot;$extras=@(ExtraNames);NoOwner;SameSnapshot $files (Snapshot)
            if($request.OwnedChangesOnlyConfirmed -ne $true){throw 'ROOT_CONFIRMATION_OF_OWNED_POSTFLIGHT_CHANGES_REQUIRED'}
            SameSnapshot $request.ExpectedAfterFiles $files
            if(($extras -join '|') -cne (@($backup.ExtraExternalNames) -join '|')){throw 'UNEXPECTED_EXTERNAL_SETTINGS_FILES_REFUSED'}
            WriteJson 'after.json' ([ordered]@{SchemaVersion=1;Purpose='A66_NATIVE_PROFILE_AFTER';UserSid=$sid;SessionId=$session;ProfileRoot=$profileRoot;ObservedUtc=[DateTime]::UtcNow.ToString('O');BackupFile=$request.BackupFile;BackupSha256=$request.BackupSha256;OwnerFile=$request.OwnerFile;OwnerSha256=$request.OwnerSha256;RunnerResultFile=$request.RunnerResultFile;RunnerResultSha256=$request.RunnerResultSha256;Files=$files;ExtraExternalNames=$extras;OwnedChangesOnlyConfirmed=$true;Attribution='Root attestation and exact expected hashes; filesystem snapshots alone do not prove writer identity'})
        }else{
            $after=ReadPinned $request.AfterFile $request.AfterSha256
            if($after.Purpose -cne 'A66_NATIVE_PROFILE_AFTER' -or $after.UserSid -cne $sid -or $after.SessionId -ne $session -or [IO.Path]::GetFullPath($after.ProfileRoot) -ine $profileRoot -or $after.BackupSha256 -cne $request.BackupSha256){throw 'SEALED_POSTFLIGHT_BINDING_MISMATCH'}
            $owner=ReadPinned $after.OwnerFile $after.OwnerSha256;$result=ReadPinned $after.RunnerResultFile $after.RunnerResultSha256;ValidateFinishedOwner $owner $result
            SameSnapshot $after.Files (Snapshot)
            if((@(ExtraNames) -join '|') -cne (@($after.ExtraExternalNames) -join '|')){throw 'UNEXPECTED_EXTERNAL_SETTINGS_FILES_REFUSED'}
            # Deny writes to all currently existing scoped files for the complete restore. Delete sharing
            # permits our same-volume preservation moves; replacement races are checked again afterward.
            foreach($row in $after.Files|Where-Object Exists){$locks.Add([IO.FileStream]::new((KnownPath $row.RelativePath),[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::Read -bor [IO.FileShare]::Delete)))}
            NoOwner;SameSnapshot $after.Files (Snapshot)
            foreach($relative in $known){
                NoOwner;SameSnapshot $after.Files (Snapshot) # updated expected state below after each owned change
                $original=@($backup.Files|Where-Object RelativePath -CEQ $relative)[0]
                $current=@($after.Files|Where-Object RelativePath -CEQ $relative)[0]
                $path=KnownPath $relative
                if($original.Exists -eq $current.Exists -and $original.Sha256 -ceq $current.Sha256){continue}
                if($current.Exists){
                    $preserved=Qa (Join-Path $output ('preserved-'+$known.IndexOf($relative)+'.bin'))
                    # Both resolved absolute paths were checked above; move one exact file, never recurse.
                    Move-Item -LiteralPath $path -Destination $preserved
                    $moves.Add([pscustomobject]@{RelativePath=$relative;PreservedFile=$preserved;Sha256=(FileSha $preserved)})
                    if((FileSha $preserved) -cne $current.Sha256){throw 'REPLACEMENT_RACE_BYTES_PRESERVED_NO_OVERWRITE'}
                }
                if($original.Exists){
                    $bytes=ReadPinnedBytes $original.BackupFile $original.Sha256
                    $parent=[IO.Path]::GetDirectoryName($path);NoReparse $parent;[IO.Directory]::CreateDirectory($parent)|Out-Null
                    $restore=[IO.FileStream]::new($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
                    try{$restore.Write($bytes,0,$bytes.Length);$restore.Flush($true)}finally{$restore.Dispose()}
                }
                # Advance only this authored row; never accept a fresh whole snapshot that could
                # silently bless a concurrent replacement of another scoped settings file.
                if($original.Exists){
                    $ownedInfo=Get-Item -LiteralPath $path
                    $newExpected=[pscustomobject]@{RelativePath=$relative;Exists=$true;Sha256=$original.Sha256;Length=$bytes.Length;LastWriteUtcTicks=$ownedInfo.LastWriteTimeUtc.Ticks}
                }else{$newExpected=[pscustomobject]@{RelativePath=$relative;Exists=$false;Sha256=$null;Length=0;LastWriteUtcTicks=0}}
                $after.Files=@($after.Files|ForEach-Object{if($_.RelativePath -ceq $relative){$newExpected}else{$_}})
                SameSnapshot $after.Files (Snapshot)
            }
            NoOwner;SameSnapshot $backup.Files (Snapshot) $false
            if((@(ExtraNames) -join '|') -cne (@($backup.ExtraExternalNames) -join '|')){throw 'UNEXPECTED_EXTERNAL_SETTINGS_FILES_REFUSED'}
            WriteJson 'restored.json' ([ordered]@{SchemaVersion=1;Status='EXACT_KNOWN_SETTINGS_BYTES_RESTORED_REQUIRES_REVIEW';UserSid=$sid;SessionId=$session;ProfileRoot=$profileRoot;PreservedChanges=$moves.ToArray();Files=(Snapshot);JournalsRegistryOtherSettingsUntouched=$true;OriginalTimestampsRestored=$false})
        }
    }
}catch{
    WriteJson 'failure.json' ([ordered]@{SchemaVersion=1;Status='FAILED_OR_PARTIAL_NO_BLIND_RETRY';Action=$Action;Error=$_.Exception.Message;PreservedChanges=$moves.ToArray();Scope='Known settings only; inspect preserved bytes and actual current state before recovery'})
    throw
}finally{foreach($held in $locks){$held.Dispose()}}
