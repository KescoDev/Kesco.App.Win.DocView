#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Executable,[Parameter(Mandatory)][string]$Worker,
    [Parameter(Mandatory)][string]$ArchiveRoot,[ValidateSet('TIF','PDF')][string]$Format,
    [Parameter(Mandatory)][int]$Pages,[Parameter(Mandatory)][string]$OutputFile)
$ErrorActionPreference='Stop'
$arguments='"'+[IO.Path]::GetFullPath($Worker)+'" "'+[IO.Path]::GetFullPath($ArchiveRoot)+'" '+$Format+' '+$Pages+' "'+[IO.Path]::GetFullPath($OutputFile)+'"'
$start=[Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath($Executable),$arguments)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$process=[Diagnostics.Process]::Start($start);$identity=$process.StartTime.ToUniversalTime().Ticks
$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
try{
    if(-not $process.WaitForExit(55000)){throw 'Owned two-window benchmark deadline.'}
    [IO.File]::WriteAllText($OutputFile+'.stdout.txt',$stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText($OutputFile+'.stderr.txt',$stderr.GetAwaiter().GetResult())
    if(Test-Path -LiteralPath ($OutputFile+'.failure.txt')){Get-Content -LiteralPath ($OutputFile+'.failure.txt') -Encoding UTF8}
    if($process.ExitCode -ne 0){throw ('Window benchmark failed: '+$OutputFile)}
    $proof=Get-Content -LiteralPath $OutputFile -Raw -Encoding UTF8|ConvertFrom-Json
    if($proof.Result -ne 0 -or ($null -ne $proof.SourceBytesAfterClose -and $proof.SourceBytesAfterClose -ne 0)){throw 'Window benchmark cleanup not proven.'}
}finally{
    if(-not $process.HasExited -and $process.StartTime.ToUniversalTime().Ticks -eq $identity){$process.Kill();$null=$process.WaitForExit(10000)}
    $process.Dispose()
}
