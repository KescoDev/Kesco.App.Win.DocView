param([string]$OutputDirectory = (Join-Path $PSScriptRoot '../../../docs/audits/agent-b-native-contracts-fax-2026-10-10/source'))
$ErrorActionPreference='Stop'
$out=[IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($out) | Out-Null
$utf8=[Text.UTF8Encoding]::new($false)
$sources=@(
 'C:\docView_migration\legacy_addons\master\KescoDocs.wsc',
 'C:\SCRIPTS\KescoDocs.wsc',
 'C:\docView_migration\legacy_addons\master\Deleter.wsc',
 'C:\docView_migration\legacy_addons\master\sql\sp_CreateDocImage.sql',
 'C:\docView_migration\legacy_addons\master\sql\sp_CopyDocImage.sql',
 'C:\docView_migration\legacy_addons\master\Kesco_XP\Kesco_XP.x64\proc.cpp',
 'C:\docView_migration\legacy_addons\master\Kesco_XP\Kesco_XP.x64\Kesco_XP.def',
 'C:\docView_migration\legacy_addons\master\Kesco_XP\_Application\Kesco_XP.x64.dll',
 'C:\docView_migration\docView_old\Kesco.Lib.Win.Data\DALC\Documents\DocImageDALC.cs',
 'C:\docView_migration\docView_old\Kesco.Lib.Win.Document\Dialogs\AddDBDocDialog.cs',
 'C:\docView_migration\docView_old\Kesco.Lib.Win.Document\Controls\DocControlImageEditor.cs',
 'C:\docView_migration\docView_old\Kesco.Lib.Win.Document\Controls\DocControl.cs',
 'C:\docView_migration\docView_old\Kesco.Lib.Win.Data\DALC\Directory\FaxRecipientDALC.cs',
 'C:\docView_migration\docView_old\Kesco.Lib.Win.Data\DALC\Corporate\PhoneDALC.cs',
 'C:\docView_migration\docView_old\Kesco.Lib.Win.Document\Blocks\PersonSearchBlock.cs')
$files=@(foreach($path in $sources){
 if(Test-Path -LiteralPath $path -PathType Leaf){$file=Get-Item -LiteralPath $path; [ordered]@{path=$path;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash;bytes=$file.Length;version=$file.VersionInfo.FileVersion}}
 else{[ordered]@{path=$path;missing=$true}}
})
$definitions=@()
foreach($database in @('Документы','master')){
 $connection=[Data.SqlClient.SqlConnection]::new("Server=localhost;Database=$database;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.AgentB.NativeContracts.ReadOnly")
 try{
  $connection.Open(); $command=$connection.CreateCommand();$command.CommandTimeout=15
  $names=if($database -eq 'master'){@('dbo.sp_CreateDocImage','dbo.sp_CopyDocImage','dbo.sp_Delete','dbo.sp_Delete_Документ','dbo.sp_SendFax','dbo.xp_SendIpMessage')}else{@('dbo.sp_ИзображенияДокументов_InsUpd','dbo.sp_Delete_ИзображениеДокумента')}
  foreach($name in $names){
   $command.Parameters.Clear();$command.CommandText='SELECT OBJECT_DEFINITION(OBJECT_ID(@Name));'
   [void]$command.Parameters.Add('@Name',[Data.SqlDbType]::NVarChar,256);$command.Parameters['@Name'].Value=$name
   $value=$command.ExecuteScalar()
   if($null -eq $value -or $value -is [DBNull]){$definitions += [ordered]@{database=$database;name=$name;sourceAvailable=$false};continue}
   $bytes=$utf8.GetBytes([string]$value);$sha=[Security.Cryptography.SHA256]::Create()
   try{$hash=([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-','')}finally{$sha.Dispose()}
   $file=$database+'-'+$name.Replace('.','-')+'.sql'
   $export=([string]$value -notmatch '(?i)(password|pwd|user\s*id)\s*=')
   if($export){[IO.File]::WriteAllText((Join-Path $out $file),[string]$value,$utf8)}
   $definitions += [ordered]@{database=$database;name=$name;sourceAvailable=$true;sha256=$hash;file=$(if($export){$file}else{$null});exported=$export;bytes=$bytes.Length}
  }
  $command.Dispose()
 }catch{$definitions += [ordered]@{database=$database;readFailure=$_.Exception.GetType().Name}}
 finally{$connection.Dispose()}
}
$registration=@()
foreach($hive in @('Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Classes','Registry::HKEY_CURRENT_USER\SOFTWARE\Classes')){
 try{$class=(Get-ItemProperty -LiteralPath ($hive+'\KescoDocs\CLSID') -ErrorAction Stop).'(default)';$url=(Get-ItemProperty -LiteralPath ($hive+'\CLSID\'+$class+'\ScriptletURL') -ErrorAction Stop).'(default)';$registration += [ordered]@{hive=$hive;class=$class;scriptlet=$url}}
 catch{$registration += [ordered]@{hive=$hive;observation=$_.Exception.GetType().Name}}
}
$result=[ordered]@{utc=[DateTime]::UtcNow.ToString('O');readOnly=$true;sqlTarget='localhost';files=$files;definitions=$definitions;registration=$registration}
[IO.File]::WriteAllText((Join-Path $out 'inventory.json'),($result|ConvertTo-Json -Depth 8),$utf8)
Write-Output (Join-Path $out 'inventory.json')
