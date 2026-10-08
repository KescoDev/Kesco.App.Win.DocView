<# .SYNOPSIS Finite localhost smoke checks for the installed legacy package. No document deletion or external UDP/WMI. #>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$admin=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if(-not [Environment]::Is64BitProcess -or -not $admin.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Use elevated 64-bit Windows PowerShell for the owned file/ACL smoke fixture.'}
$install='C:\SCRIPTS'
if([IO.File]::ReadAllText((Join-Path $install 'docview-master-owner.txt')).Trim() -ne 'DocView-local-master-v1'){throw 'Install ownership marker missing.'}
$root=Join-Path $install ('test-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
$null=New-Item -ItemType Directory -Path $root
$acl=Get-Acl -LiteralPath $root
$acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new('NT SERVICE\MSSQLSERVER','Modify','ContainerInherit,ObjectInherit','None','Allow'))
Set-Acl -LiteralPath $root -AclObject $acl
foreach($path in @('archive/Temp','archive/0000','copy/0000')){$null=New-Item -ItemType Directory -Path (Join-Path $root $path) -Force}
$inputFile=Join-Path $root 'archive/Temp/probe.tif'
$payload=[byte[]](73,73,42,0,8,0,0,0,0,0,0,0,0,0)
[IO.File]::WriteAllBytes($inputFile,$payload)
$connection=[Data.SqlClient.SqlConnection]::new('Data Source=localhost;Initial Catalog=master;Integrated Security=True;Connect Timeout=5;Workstation ID=127.0.0.1;Application Name=DocView master smoke')
$checks=[Collections.Generic.List[string]]::new();$success=$false;$failure=$null;$udp=$null
function Read-Scalar([string]$Sql){
    $command=$connection.CreateCommand();$command.CommandText=$Sql;$command.CommandTimeout=45
    try{return $command.ExecuteScalar()}finally{$command.Dispose()}
}
try{
    $connection.Open()
    if((Read-Scalar "SELECT COUNT(*) FROM sys.objects WHERE name IN (N'sp_GetIP',N'sp_FileSize',N'sp_CreateDocImage',N'sp_CopyDocImage',N'sp_Delete',N'sp_Delete_Документ',N'xp_SendIpMessage') AND schema_id=SCHEMA_ID('dbo')") -ne 7){throw 'SQL object count mismatch.'}
    $checks.Add('Seven SQL objects')
    foreach($name in @('KescoDocs','KescoProcess','Deleter')){
        $value=Read-Scalar "DECLARE @o int,@hr int; EXEC @hr=sp_OACreate '$name',@o OUTPUT; IF @hr<>0 THROW 51000,'COM creation failed',1; EXEC @hr=sp_OADestroy @o; SELECT @hr;"
        if($value -ne 0){throw 'COM release failed.'};$checks.Add('SQL COM '+$name)
    }
    $value=Read-Scalar "DECLARE @o int,@hr int,@r varchar(40); EXEC @hr=sp_OACreate 'KescoDocs',@o OUTPUT; IF @hr<>0 THROW 51000,'COM creation failed',1; EXEC @hr=sp_OAMethod @o,'IsWorkingTest',@r OUTPUT; EXEC sp_OADestroy @o; IF @hr<>0 THROW 51000,'COM method failed',1; SELECT @r;"
    if($value -ne 'OK'){throw 'WSC method mismatch.'};$checks.Add('KescoDocs IsWorkingTest')
    $value=Read-Scalar "DECLARE @ip varchar(160),@r int; EXEC @r=dbo.sp_GetIP @ip OUTPUT; IF @r<>0 THROW 51000,'GetIP failed',1; SELECT @ip;"
    if(([string]$value).Trim() -ne '127.0.0.1'){throw 'Loopback GetIP mismatch.'};$checks.Add('GetIP numeric localhost client')
    $archive=Join-Path $root 'archive';$copy=Join-Path $root 'copy'
    $size=Read-Scalar "DECLARE @r int; EXEC @r=dbo.sp_FileSize 'localhost','$inputFile'; SELECT @r;"
    if($size -ne $payload.Length){throw 'WMI file size mismatch.'};$checks.Add('SQL WMI FileSize')
    $size=Read-Scalar "DECLARE @r int,@size int,@date datetime; EXEC @r=dbo.sp_CreateDocImage 'localhost','$archive','probe.tif',1,'tif',@size OUTPUT,@date OUTPUT; IF @r<>0 OR @date IS NULL THROW 51000,'CreateDocImage failed',1; SELECT @size;"
    $created=Join-Path $archive '0000/00000001.tif'
    if($size -ne $payload.Length -or -not(Test-Path $created) -or (Test-Path $inputFile)){throw 'CreateDocImage ownership/size mismatch.'};$checks.Add('SQL CreateDocImage owned fixture')
    $null=Read-Scalar "EXEC dbo.sp_CopyDocImage 1,'tif','localhost','$copy','$archive'; SELECT 1;"
    $copied=Join-Path $copy '0000/00000001.tif'
    if(-not(Test-Path $copied) -or (Get-FileHash $created).Hash -ne (Get-FileHash $copied).Hash){throw 'CopyDocImage hash mismatch.'};$checks.Add('SQL CopyDocImage exact bytes')
    $udp=[Net.Sockets.UdpClient]::new([Net.IPEndPoint]::new([Net.IPAddress]::Loopback,0));$udp.Client.ReceiveTimeout=5000
    $port=$udp.Client.LocalEndPoint.Port;$message='DocViewStand-'+[Guid]::NewGuid().ToString('N')
    $result=Read-Scalar "DECLARE @r int,@p int=$port; EXEC @r=dbo.xp_SendIpMessage '127.0.0.1',@p,'$message'; SELECT @r;"
    $remote=[Net.IPEndPoint]::new([Net.IPAddress]::Any,0);$received=$udp.Receive([ref]$remote)
    if($result -ne 0 -or $remote.Address.ToString() -ne '127.0.0.1' -or [Text.Encoding]::ASCII.GetString($received) -ne $message){throw 'UDP exact payload mismatch.'};$checks.Add('Kesco_XP loopback UDP exact payload')
    $null=Read-Scalar "EXEC dbo.sp_Delete 'localhost','Документы','Документы',-1,-1,0,''; SELECT 1;"
    $checks.Add('sp_Delete equal-ID no-op only; cascade deletion not tested')
    $success=$true
}catch{
    $failure=$_.Exception.GetType().Name
    if($_.Exception -is [Data.SqlClient.SqlException]){$failure+=' SQL '+$_.Exception.Number}
    throw
}finally{
    if($udp){$udp.Dispose()};$connection.Dispose()
    [pscustomobject]@{Success=$success;Checks=@($checks);FailureType=$failure;Utc=[DateTime]::UtcNow;SyntheticFixtureRetained=$true;FixtureDirectory=[IO.Path]::GetFileName($root);ExternalNetwork=$false;DocumentRowsDeleted=$false;DestructiveBusinessWorkflow='Not exercised';DefaultHostNameDnsBranch='Not exercised; numeric loopback workstation used'}|ConvertTo-Json -Depth 3|Set-Content (Join-Path $root 'test-receipt.json') -Encoding UTF8
}
Write-Output ('PASS: '+$checks.Count+' checks; synthetic fixture and receipt retained at '+$root)
