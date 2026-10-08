<#
.SYNOPSIS Installs the user's legacy master package on localhost Developer Edition only.
.DESCRIPTION Check-only is the default. -Apply requires an elevated Windows token and SQL sysadmin.
Creates a master backup, preserves supplied procedure bodies, registers local WSC components,
and enables the two server options required by those procedures. Never executes document deletion.
#>
[CmdletBinding()]
param([switch]$Apply,
      [string]$SourceDirectory=(Join-Path $PSScriptRoot '../../../legacy_addons/master'))
$ErrorActionPreference='Stop'
if(-not [Environment]::Is64BitProcess){throw 'Use 64-bit Windows PowerShell.'}
$source=(Resolve-Path -LiteralPath $SourceDirectory).Path
$target='C:\SCRIPTS'
$marker=Join-Path $target 'docview-master-owner.txt'
$identity='DocView-local-master-v1'
$names=@('sp_GetIP','sp_FileSize','sp_CreateDocImage','sp_CopyDocImage','sp_Delete','sp_Delete_Документ')
$encoding=[Text.Encoding]::GetEncoding(1251)
$utf8=[Text.UTF8Encoding]::new($true)
$connection=[Data.SqlClient.SqlConnection]::new('Data Source=localhost;Initial Catalog=master;Integrated Security=True;Connect Timeout=5;Application Name=DocView local master setup')
function Invoke-MasterScalar([string]$Sql){
    $command=$connection.CreateCommand();$command.CommandText=$Sql;$command.CommandTimeout=30
    try{return $command.ExecuteScalar()}finally{$command.Dispose()}
}
function Invoke-MasterCommand([string]$Sql,[int]$Timeout=30){
    $command=$connection.CreateCommand();$command.CommandText=$Sql;$command.CommandTimeout=$Timeout
    try{$null=$command.ExecuteNonQuery()}finally{$command.Dispose()}
}
function Invoke-Registration([string]$RuntimeDirectory,[string]$Component){
    $exe=Join-Path $RuntimeDirectory 'regsvr32.exe';$runtime=Join-Path $RuntimeDirectory 'scrobj.dll'
    $process=Start-Process -FilePath $exe -ArgumentList @('/s','/n',('/i:"'+$Component+'"'),('"'+$runtime+'"')) -PassThru -WindowStyle Hidden
    try{
        if(-not $process.WaitForExit(30000)){$process.Kill();$null=$process.WaitForExit(5000);throw 'WSC registration deadline exceeded.'}
        if($process.ExitCode -ne 0){throw ('WSC registration failed, exit '+$process.ExitCode)}
    }finally{$process.Dispose()}
}
$connection.Open()
try{
    $edition=[string](Invoke-MasterScalar "SELECT CONVERT(nvarchar(100),SERVERPROPERTY('Edition'))")
    if($edition -notlike 'Developer Edition*' -or (Invoke-MasterScalar "SELECT IS_SRVROLEMEMBER('sysadmin')") -ne 1){throw 'Local Developer Edition and Windows-auth sysadmin required.'}
    if((Invoke-MasterScalar "SELECT COUNT(*) FROM sys.databases WHERE name IN (N'Документы',N'Инвентаризация',N'Справочники') AND state=0") -ne 3){throw 'Three local stand databases must be online.'}
    $service=Get-CimInstance Win32_Service -Filter "Name='MSSQLSERVER'"
    if($service.State -ne 'Running' -or $service.StartName -ne 'NT Service\MSSQLSERVER'){throw 'Expected running default SQL service identity required.'}
    $sqlExe=if($service.PathName -match '^"([^"]+)"'){$Matches[1]}else{throw 'Unexpected SQL service path.'}
    if(-not(Test-Path (Join-Path ([IO.Path]::GetDirectoryName($sqlExe)) 'opends60.dll'))){throw 'SQL opends60.dll missing; repair the SQL installation.'}
    foreach($dependency in @('msvcr100.dll','vbscript.dll','scrobj.dll')){if(-not(Test-Path "$env:WINDIR/System32/$dependency")){throw ('Run Install-Dependencies.ps1 -Apply; missing '+$dependency)}}
    $owned=(Test-Path -LiteralPath $marker) -and [IO.File]::ReadAllText($marker).Trim() -eq $identity
    if((Test-Path -LiteralPath $target) -and -not $owned){throw 'C:\SCRIPTS exists without this package marker; preserve it and review first.'}
    if((Test-Path -LiteralPath $target) -and ((Get-Item -LiteralPath $target).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Reparse install directory refused.'}
    $dll=Join-Path $source 'Kesco_XP/_Application/Kesco_XP.x64.dll'
    $bytes=[IO.File]::ReadAllBytes($dll);$pe=[BitConverter]::ToInt32($bytes,60)
    if([BitConverter]::ToUInt16($bytes,$pe+4) -ne 0x8664){throw 'AMD64 Kesco_XP DLL required.'}
    $sql=@{}
    foreach($name in $names){
        $text=[IO.File]::ReadAllText((Join-Path $source ('sql/'+$name+'.sql')),$encoding)
        if($text -match '(?i)\b(TITAN|DIONE)\b'){throw 'Remote SQL server reference remains in source.'}
        if($text -notmatch ('(?i)CREATE\s+PROCEDURE\s+\[dbo\]\.\['+[regex]::Escape($name)+'\]')){throw 'Unexpected SQL object definition.'}
        $sql[$name]=$text
        if(-not $owned -and (Invoke-MasterScalar "SELECT COUNT(*) FROM sys.objects WHERE schema_id=SCHEMA_ID('dbo') AND name=N'$name'") -ne 0){throw ('Existing unowned SQL object: '+$name)}
    }
    if(-not $owned -and (Invoke-MasterScalar "SELECT COUNT(*) FROM sys.objects WHERE name=N'xp_SendIpMessage'") -ne 0){throw 'Existing unowned extended procedure.'}
    foreach($name in @('KescoDocs','KescoProcess','Deleter')){
        $component=[IO.File]::ReadAllText((Join-Path $source ($name+'.wsc')))
        if($component -match '(?i)\b(TITAN|DIONE)\b|kerberos:'){throw 'Remote endpoint or domain delegation remains in WSC.'}
        $null=[xml]$component
        if($name -ne 'Deleter' -and $component -notmatch 'Function StandWmi'){throw 'Local WMI guard missing.'}
    }
    $dllHash=(Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
    if($owned -and (Test-Path (Join-Path $target 'Kesco_XP.dll')) -and (Get-FileHash (Join-Path $target 'Kesco_XP.dll')).Hash -ne $dllHash){throw 'Do not replace a potentially SQL-loaded DLL; schedule explicit unload/restart first.'}
    [pscustomobject]@{Preflight='PASS';SqlEdition=$edition;SqlObjects=7;WscComponents=3;KescoArchitecture='x64';Apply=[bool]$Apply;AdministratorRequired=$true}
    if(-not $Apply){return}
    $admin=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    if(-not $admin.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Preflight passed. Run Install-Master.ps1 -Apply in elevated Windows PowerShell.'}
    $backupRoot=[string](Invoke-MasterScalar "SELECT CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultBackupPath'))")
    if(-not $backupRoot){throw 'SQL default backup directory unavailable.'}
    $backup=Join-Path $backupRoot ('DocViewMasterBefore-'+[DateTime]::UtcNow.ToString('yyyyMMddHHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8)+'.bak')
    Invoke-MasterCommand ("BACKUP DATABASE master TO DISK=N'"+$backup.Replace("'","''")+"' WITH COPY_ONLY, CHECKSUM") 120
    $options=@{};foreach($option in @('show advanced options','Ole Automation Procedures','xp_cmdshell')){$options[$option]=[int](Invoke-MasterScalar "SELECT CONVERT(int,value_in_use) FROM sys.configurations WHERE name=N'$option'")}
    $null=New-Item -ItemType Directory -Path $target -Force
    [IO.File]::WriteAllText($marker,$identity,$utf8)
    $acl=[Security.AccessControl.DirectorySecurity]::new();$acl.SetAccessRuleProtection($true,$false)
    foreach($entry in @(@('S-1-5-18','FullControl'),@('S-1-5-32-544','FullControl'),@('S-1-5-32-545','ReadAndExecute'))){
        $sid=[Security.Principal.SecurityIdentifier]::new($entry[0]);$acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,$entry[1],'ContainerInherit,ObjectInherit','None','Allow'))
    }
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new('NT SERVICE\MSSQLSERVER','ReadAndExecute','ContainerInherit,ObjectInherit','None','Allow'))
    Set-Acl -LiteralPath $target -AclObject $acl
    foreach($name in @('KescoDocs','KescoProcess','Deleter')){Copy-Item -LiteralPath (Join-Path $source ($name+'.wsc')) -Destination (Join-Path $target ($name+'.wsc')) -Force}
    if(-not(Test-Path (Join-Path $target 'Kesco_XP.dll'))){Copy-Item -LiteralPath $dll -Destination (Join-Path $target 'Kesco_XP.dll')}
    Copy-Item -LiteralPath (Join-Path $source 'Kesco_XP/_Application/Kesco_XP.x86.dll') -Destination (Join-Path $target 'Kesco_XP.x86.dll') -Force
    foreach($name in @('KescoDocs','KescoProcess','Deleter')){
        Invoke-Registration "$env:WINDIR/System32" (Join-Path $target ($name+'.wsc'))
        if(Test-Path "$env:WINDIR/SysWOW64/scrobj.dll"){Invoke-Registration "$env:WINDIR/SysWOW64" (Join-Path $target ($name+'.wsc'))}
    }
    Invoke-MasterCommand "EXEC sp_configure 'show advanced options',1; RECONFIGURE; EXEC sp_configure 'Ole Automation Procedures',1; RECONFIGURE; EXEC sp_configure 'xp_cmdshell',1; RECONFIGURE;"
    if($options['show advanced options'] -eq 0){Invoke-MasterCommand "EXEC sp_configure 'show advanced options',0; RECONFIGURE;"}
    Invoke-MasterCommand "IF DATABASE_PRINCIPAL_ID(N'Domain Users') IS NULL CREATE ROLE [Domain Users] AUTHORIZATION dbo;"
    foreach($name in $names){
        foreach($batch in [regex]::Split($sql[$name],'(?im)^\s*GO\s*\r?$')){
            if([string]::IsNullOrWhiteSpace($batch)){continue}
            if($batch -match '(?i)CREATE\s+PROCEDURE' -and (Invoke-MasterScalar "SELECT COUNT(*) FROM sys.objects WHERE schema_id=SCHEMA_ID('dbo') AND name=N'$name'") -ne 0){$batch=[regex]::Replace($batch,'(?i)CREATE\s+PROCEDURE','ALTER PROCEDURE')}
            Invoke-MasterCommand $batch
        }
    }
    if((Invoke-MasterScalar "SELECT COUNT(*) FROM sys.extended_procedures WHERE name=N'xp_SendIpMessage'") -eq 0){Invoke-MasterCommand "EXEC sp_addextendedproc N'xp_SendIpMessage',N'C:\SCRIPTS\Kesco_XP.dll';"}
    if([string](Invoke-MasterScalar "SELECT dll_name FROM sys.extended_procedures WHERE name=N'xp_SendIpMessage'") -ne 'C:\SCRIPTS\Kesco_XP.dll'){throw 'Extended procedure DLL path mismatch.'}
    Invoke-MasterCommand 'GRANT EXECUTE ON dbo.xp_SendIpMessage TO public;'
    [pscustomobject]@{InstalledUtc=[DateTime]::UtcNow;SqlObjects=7;WscComponents=3;KescoSha256=$dllHash;MasterBackup=$backup;PreviousServerOptions=$options;WindowsAuthentication=$true;RemoteEndpointsAllowed=$false;SmokeTests='Pending Test-Master.ps1';DomainUsers='Local stand database role; no domain group or broad role membership created'}|ConvertTo-Json -Depth 4|Set-Content (Join-Path $target 'install-receipt.json') -Encoding UTF8
    Write-Output 'Installed. Run Test-Master.ps1 to verify COM/WMI, file operations and loopback UDP.'
}finally{$connection.Dispose()}
