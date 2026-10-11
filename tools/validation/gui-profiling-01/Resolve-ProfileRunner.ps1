[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$ToolDirectory,[Parameter(Mandatory=$true)][string]$EvidenceDirectory,[string]$RunnerExecutable)
$ErrorActionPreference='Stop'
if($RunnerExecutable){$runner=[IO.Path]::GetFullPath($RunnerExecutable)}
elseif(Test-Path (Join-Path $ToolDirectory 'automation-manifest.json')){
    $runner=Join-Path $ToolDirectory 'Runner/published/Runner.exe'
}else{
    # A unique explicit output belongs to this build: never infer SDK output paths or find an old EXE.
    $output=Join-Path ([IO.Path]::GetFullPath($EvidenceDirectory)) ('SourceRunner-'+[guid]::NewGuid().ToString('N'))
    $null=[IO.Directory]::CreateDirectory($output)
    $project=Join-Path $ToolDirectory 'Runner/Runner.csproj'
    $build=@(& dotnet build $project -c Release -o $output '-p:DocViewTiffBackend=Managed' --nologo)
    if($LASTEXITCODE -ne 0){throw 'Profiling runner build failed; stale output is never used'}
    $build|Set-Content (Join-Path $output 'build.txt') -Encoding UTF8
    $runner=Join-Path $output 'Runner.exe'
}
$runner=[IO.Path]::GetFullPath($runner)
$assembly=Join-Path ([IO.Path]::GetDirectoryName($runner)) 'Runner.dll'
if(!(Test-Path -LiteralPath $runner) -or !(Test-Path -LiteralPath $assembly)){throw 'Exact runner EXE/assembly missing'}
[pscustomobject]@{Executable=$runner;Assembly=$assembly;ExecutableHash=(Get-FileHash $runner).Hash;AssemblyHash=(Get-FileHash $assembly).Hash;Selection=$(if($RunnerExecutable){'EXPLICIT'}elseif(Test-Path (Join-Path $ToolDirectory 'automation-manifest.json')){'VERIFIED_BUNDLE'}else{'UNIQUE_SOURCE_BUILD'})}
