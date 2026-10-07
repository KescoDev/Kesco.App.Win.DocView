<#
.SYNOPSIS
Finite B-UI-05 detached layout check; no shared GUI, SQL, HWND or input automation.
.DESCRIPTION
Real assigned Views are measured without Window.Show or popup opening. Raster DPI
is simulated. Private compiler/probe processes have finite deadlines and only their
own trees are cleaned up. Failed first artifacts are retained; use a fresh directory.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [Parameter(Mandatory)][string]$BinaryDirectory,
    [Parameter(Mandatory)][ValidateSet('before','after')][string]$Mode,
    [Parameter(Mandatory)][string]$BinarySourceSha,
    [switch]$PrepareOnly
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\CompletedDialogStandGuard.ps1"
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
if((Test-Path -LiteralPath $ArtifactDirectory) -and @(Get-ChildItem -LiteralPath $ArtifactDirectory -Force).Count){throw 'USE_FRESH_LAYOUT_ARTIFACTS'}
$null=New-Item -ItemType Directory -Path $ArtifactDirectory -Force
$hostPath=Join-Path $repository ('src\DocView.Presentation.Wpf\bin\MetadataHosts\bu05'+[guid]::NewGuid().ToString('N').Substring(0,10))
$null=New-Item -ItemType Directory -Path $hostPath
$source=Join-Path $PSScriptRoot 'DialogAdaptationLayoutProbe.cs'
$references=foreach($dll in Get-ChildItem -LiteralPath $BinaryDirectory -Filter '*.dll' | Where-Object {$_.Name -like 'DocView.*' -or $_.Name -like 'Microsoft.Extensions.*'}){
    '<Reference Include="'+[Security.SecurityElement]::Escape($dll.BaseName)+'"><HintPath>'+[Security.SecurityElement]::Escape($dll.FullName)+'</HintPath></Reference>'
}
$project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><UseSharedCompilation>false</UseSharedCompilation><AssemblyName>DocView.DialogAdaptationLayout</AssemblyName></PropertyGroup><ItemGroup>'+($references -join '')+'<Compile Include="'+[Security.SecurityElement]::Escape($source)+'" /></ItemGroup></Project>'
$projectPath=Join-Path $hostPath 'layout.csproj'
[IO.File]::WriteAllText($projectPath,$project,[Text.UTF8Encoding]::new($false))
Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'project-location.json') ([pscustomobject]@{Project=$projectPath;IgnoredPrivateHost=$true;Gui=$false;Sql=$false})
if($PrepareOnly){return}
$identities=[Collections.Generic.List[object]]::new()
function Run-Owned([string]$File,[string]$Arguments,[string]$Label,[int]$TimeoutSeconds){
    $start=[Diagnostics.ProcessStartInfo]::new($File,$Arguments)
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$repository
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=$null
    try{
        $process=[Diagnostics.Process]::Start($start);$null=$process.Handle
        $identities.Add((Get-CompletedDialogOwnIdentity $process.Id $Label))
        $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
        if(-not $process.WaitForExit($TimeoutSeconds*1000)){throw 'OWN_LAYOUT_DEADLINE'}
        # Compiler output stays private; probe output has no document/user data.
        [IO.File]::WriteAllText((Join-Path $ArtifactDirectory ($Label+'.stdout.log')),$stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText((Join-Path $ArtifactDirectory ($Label+'.stderr.log')),$stderr.GetAwaiter().GetResult())
        if(-not $process.HasExited -or $process.ExitCode -ne 0){throw 'OWN_LAYOUT_PROCESS_FAILED'}
    }finally{
        if($process){
            if(-not $process.HasExited){& taskkill.exe /PID $process.Id /T /F > $null;if(-not $process.WaitForExit(5000) -or -not $process.HasExited){throw 'OWN_LAYOUT_CLEANUP_INCOMPLETE'}}
            $process.Dispose()
        }
    }
}
try{
    Run-Owned (Get-Command dotnet.exe).Source ('build "'+$projectPath+'" -c Release --nologo -v minimal --disable-build-servers') 'compiler' 180
    $exe=Join-Path $hostPath 'bin\Release\net10.0-windows\DocView.DialogAdaptationLayout.exe'
    Run-Owned $exe ('"'+[IO.Path]::GetFullPath($ArtifactDirectory)+'" '+$Mode+' '+$BinarySourceSha) 'probe' 90
    $remaining=@(foreach($identity in $identities){
        $row=Get-CimInstance Win32_Process -Filter ('ProcessId='+$identity.Id) -Property ProcessId,SessionId,CreationDate -OperationTimeoutSec 5 -ErrorAction Stop
        if($row -and ($null -eq $row.CreationDate -or $null -eq $row.SessionId)){throw 'OWN_FINAL_IDENTITY_UNREADABLE'}
        if($row -and $row.CreationDate.ToUniversalTime().Ticks -eq $identity.CreatedUtcTicks -and $row.SessionId -eq $identity.SessionId){$identity}
    })
    if(@($remaining).Count){throw 'OWN_LAYOUT_PROCESS_REMAINS'}
    Save-CompletedDialogGuardJson (Join-Path $ArtifactDirectory 'run-receipt.json') ([pscustomobject]@{Success=$true;Kind='SIMULATED_LAYOUT';Mode=$Mode;SourceSha=(git -C $repository rev-parse HEAD);TrackedWorkingTreeDirty=@(git -C $repository status --porcelain --untracked-files=no).Count -gt 0;BinarySourceSha=$BinarySourceSha;ProbeSourceSha256=(Get-FileHash -LiteralPath $source).Hash;WrapperSourceSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash;WpfBinarySha256=(Get-FileHash -LiteralPath (Join-Path $BinaryDirectory 'DocView.Presentation.Wpf.dll')).Hash;OwnProcessCount=$identities.Count;ActualExited=$true;RemainingOwnNativeIdentities=0;SharedLeaseUsed=$false;Gui=$false;Sql=$false;NativeDpiAcceptance=$false;FinishedUtc=[DateTime]::UtcNow.ToString('o')})
}catch{
    $first=Join-Path $ArtifactDirectory 'first-wrapper-failure.json'
    if(-not (Test-Path -LiteralPath $first)){Save-CompletedDialogGuardJson $first ([pscustomobject]@{FailureType=$_.Exception.GetType().Name;Gui=$false;Sql=$false;ObservedUtc=[DateTime]::UtcNow.ToString('o')})}
    throw
}
