param([Parameter(Mandatory)][string]$ManifestPath,[string]$HookPath)
$ErrorActionPreference='Stop'
if(![IO.Path]::IsPathFullyQualified($ManifestPath)){throw 'Absolute manifest required.'}
$manifest=Get-Content -LiteralPath $ManifestPath -Raw|ConvertFrom-Json
if($manifest.AutoSave -or !$manifest.FillFieldsOnly -or !$manifest.ReadonlyGuard){throw 'Only guarded field-fill hybrid mode is allowed.'}
$application=[IO.Path]::GetFullPath($manifest.ApplicationDirectory)
$exe=Join-Path $application 'DocView.exe'
$hook=if($HookPath){if(![IO.Path]::IsPathFullyQualified($HookPath)){throw 'Absolute reviewed hook path required.'};[IO.Path]::GetFullPath($HookPath)}else{Join-Path $PSScriptRoot 'bin/tiff/Native/Release/net10.0-windows/NormalMainHook.dll'}
foreach($path in @($exe,$hook)){if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw "Required built file missing: $path"}}
if(Test-Path -LiteralPath $manifest.ReceiptDirectory){throw 'Use a fresh receipt directory.'}
if([Environment]::GetEnvironmentVariable('DOTNET_STARTUP_HOOKS')){throw 'Existing startup hooks must not be combined with this exact QA case.'}
foreach($process in Get-Process DocView -ErrorAction SilentlyContinue){try{if($process.Path -eq $exe){throw 'The owned QA Main is already running; close it normally before a fresh hybrid run.'}}catch [System.ComponentModel.Win32Exception]{throw 'Cannot verify existing Main process ownership.'}}
$start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false;$start.WorkingDirectory=$application
foreach($name in @('DOCVIEW_FAX_IN_FOLDER_ID','DOCVIEW_FAX_OUT_FOLDER_ID','DOCVIEW_EWS_ENABLED')){$null=$start.Environment.Remove($name)}
$start.Environment['DOTNET_STARTUP_HOOKS']=$hook;$start.Environment['DOCVIEW_QA_NORMALMAIN_MANIFEST']=[IO.Path]::GetFullPath($ManifestPath)
$process=[Diagnostics.Process]::new();$process.StartInfo=$start
try{
    [IO.Directory]::CreateDirectory($manifest.ReceiptDirectory)|Out-Null
    $null=$process.Start();$ownedPid=$process.Id
    [ordered]@{Pid=$ownedPid;Application=$exe;HookSha256=(Get-FileHash -LiteralPath $hook).Hash;AutoSave=$false;Mode='RootCUA navigation/buttons; in-process field fill only';DeadlineSeconds=900}|ConvertTo-Json|Set-Content (Join-Path $manifest.ReceiptDirectory 'owned-process.json')
    $timedOut=!$process.WaitForExit(900000)
    if($timedOut){$process.Kill($true);$process.WaitForExit()}
    [ordered]@{Pid=$ownedPid;TimedOut=$timedOut;ExitCode=$process.ExitCode;KillScope='Only this owned process tree if deadline exceeded'}|ConvertTo-Json|Set-Content (Join-Path $manifest.ReceiptDirectory 'supervisor.json')
}finally{$process.Dispose()}
