param([Parameter(Mandatory=$true)][string]$EvidenceRoot,[switch]$SkipBuild)
$ErrorActionPreference='Stop'
$evidence=[IO.Path]::GetFullPath($EvidenceRoot)
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$project=Join-Path $PSScriptRoot 'BrowserProbe\BrowserProbe59.csproj'
if(-not $SkipBuild){
    & dotnet build $project -c Release -p:DocViewTiffBackend=Managed -p:WarningLevel=0 -v quiet *> (Join-Path $evidence 'build.txt')
    if($LASTEXITCODE -ne 0){throw 'Browser probe build failed'}
}
$exe=Join-Path $PSScriptRoot 'BrowserProbe\bin\tiff\Managed\Release\net10.0-windows\BrowserProbe59.exe'
$owned=$null; $identity=$null
try{
    $owned=Start-Process -FilePath $exe -ArgumentList ('"{0}"' -f $evidence) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $evidence 'stdout.txt') -RedirectStandardError (Join-Path $evidence 'stderr.txt')
    $null=$owned.Handle
    $identity=@{Pid=$owned.Id;StartTimeUtcTicks=$owned.StartTime.ToUniversalTime().Ticks;SessionId=$owned.SessionId}
    $identity | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'owned.json') -Encoding UTF8
    if(-not $owned.WaitForExit(95000)){throw 'Owned browser probe exceeded finite supervisor deadline'}
    if($owned.ExitCode -ne 0){throw "Browser probe failed ($($owned.ExitCode)); see failure.txt"}
}finally{
    if($owned -and -not $owned.HasExited){
        $live=Get-Process -Id $identity.Pid -ErrorAction SilentlyContinue
        if($live -and $live.SessionId -eq $identity.SessionId -and $live.StartTime.ToUniversalTime().Ticks -eq $identity.StartTimeUtcTicks){
            & taskkill.exe /PID $identity.Pid /T /F | Out-Null
            $owned.WaitForExit(10000) | Out-Null
        }
    }
    @{Released=($null -eq $owned -or $owned.HasExited);OwnedPid=$identity.Pid;Guard='None';ForeignCleanup=$false} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'release.json') -Encoding UTF8
    if($owned){$owned.Dispose()}
}
