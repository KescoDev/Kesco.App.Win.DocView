<# .SYNOPSIS Repairs only the legacy IPv4 minimum-length check in localhost master, preserving a private definition backup. Windows elevation is not required; SQL sysadmin is. #>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$connection=[Data.SqlClient.SqlConnection]::new('Data Source=localhost;Initial Catalog=master;Integrated Security=True;Connect Timeout=5;Application Name=DocView GetIP repair')
$connection.Open()
try{
    $command=$connection.CreateCommand();$command.CommandTimeout=15
    $command.CommandText="SELECT CASE WHEN CONVERT(nvarchar(100),SERVERPROPERTY('Edition')) LIKE 'Developer Edition%' AND IS_SRVROLEMEMBER('sysadmin')=1 THEN 1 ELSE 0 END"
    if($command.ExecuteScalar() -ne 1){throw 'Local Developer Edition / SQL sysadmin required.'}
    $command.CommandText="SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.sp_GetIP'))"
    $definition=[string]$command.ExecuteScalar()
    $before='LEN(@HostName) BETWEEN 11 AND 15';$after='LEN(@HostName) BETWEEN 7 AND 15'
    if($definition.Contains($before)){
        $backup=Join-Path $env:TEMP ('docview-getip-before-'+[Guid]::NewGuid().ToString('N')+'.sql')
        [IO.File]::WriteAllText($backup,$definition,[Text.UTF8Encoding]::new($true))
        $updated=$definition.Replace($before,$after)
        $updated=[regex]::Replace($updated,'(?i)\bCREATE\s+PROCEDURE\b','ALTER PROCEDURE')
        $command.CommandText=$updated;$null=$command.ExecuteNonQuery()
    }elseif(-not $definition.Contains($after)){throw 'Unexpected definition; no automatic replacement.'}
    $command.Dispose()
}finally{$connection.Dispose()}
# These HOST_NAME values exercise parsing only: no DNS or UDP is invoked.
foreach($address in @('1.1.1.1','127.0.0.1','192.168.1.1','255.255.255.255')){
    $builder=[Data.SqlClient.SqlConnectionStringBuilder]::new('Data Source=localhost;Initial Catalog=master;Integrated Security=True;Connect Timeout=5;Pooling=False')
    $builder['Workstation ID']=$address
    $connection=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
    try{
        $connection.Open();$command=$connection.CreateCommand();$command.CommandTimeout=10
        $command.CommandText="DECLARE @ip varchar(160),@r int; EXEC @r=dbo.sp_GetIP @ip OUTPUT; IF @r<>0 THROW 51000,'GetIP failed',1; SELECT @ip;"
        if(([string]$command.ExecuteScalar()).Trim() -ne $address){throw 'IPv4 regression mismatch.'}
        $command.Dispose()
    }finally{$connection.Dispose()}
}
Write-Output 'PASS: sp_GetIP IPv4 lengths 7/9/11/15; private original definition preserved when changed.'
