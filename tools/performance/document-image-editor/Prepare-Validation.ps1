<# .SYNOPSIS Formats/verifies/builds only the owned measurement tools against the private pinned baseline; never launches native/GUI measurements. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactRoot)
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactRoot)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP required'}
$baseline=Join-Path $artifact 'source'
if(-not(Test-Path -LiteralPath (Join-Path $baseline 'src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj'))){throw 'Pinned baseline archive missing'}
$pinned=Get-Content -LiteralPath (Join-Path $repository 'docs/audits/document-image-editor-performance/receipt.json') -Raw -Encoding UTF8|ConvertFrom-Json
foreach($file in $pinned.SourceHashes){if((Get-FileHash -LiteralPath (Join-Path $baseline $file.Path) -Algorithm SHA256).Hash -ne $file.Sha256){throw 'Pinned source changed'}}
$session=[Diagnostics.Process]::GetCurrentProcess().SessionId
if(@(Get-CimInstance Win32_Process -Filter "Name='DocView.EditorPerf.Measurement.exe'"|Where-Object SessionId -eq $session).Count){throw 'Owned native run active; do not rebuild its binaries'}
$saved=@{}
foreach($name in @('DocViewBaselineRoot','MSBUILDDISABLENODEREUSE','UseSharedCompilation')){$saved[$name]=[Environment]::GetEnvironmentVariable($name,'Process')}
$success=$false
try{
    $env:DocViewBaselineRoot=$baseline;$env:MSBUILDDISABLENODEREUSE='1';$env:UseSharedCompilation='false'
    foreach($folder in @('Measurement','Supervisor')){
        $project=Join-Path $PSScriptRoot ($folder+'/DocView.EditorPerf.'+$folder+'.csproj')
        $files=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $folder) -Filter '*.cs' -File|ForEach-Object FullName)
        & dotnet format whitespace $project --include $files --no-restore --verbosity quiet
        if($LASTEXITCODE -ne 0){throw 'Focused format failed'}
        & dotnet format whitespace $project --include $files --no-restore --verify-no-changes --verbosity quiet
        if($LASTEXITCODE -ne 0){throw 'Focused format verify failed'}
        & dotnet build $project -c Release --no-restore -p:UseSharedCompilation=false -nodeReuse:false -m:1 -v:q
        if($LASTEXITCODE -ne 0){throw 'Focused build failed'}
    }
    $parseErrors=@()
    Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.ps1' -File|ForEach-Object{
        $tokens=$null;$errors=$null;$null=[Management.Automation.Language.Parser]::ParseFile($_.FullName,[ref]$tokens,[ref]$errors);$parseErrors+=@($errors)
    }
    if($parseErrors.Count){throw 'Owned PowerShell parser errors'}
    $success=$true
}finally{
    foreach($name in $saved.Keys){[Environment]::SetEnvironmentVariable($name,$saved[$name],'Process')}
    $sources=@(Get-ChildItem -LiteralPath $PSScriptRoot -Recurse -File|Where-Object{$_.Extension -in @('.cs','.csproj','.ps1') -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]'}|ForEach-Object{
        [pscustomobject]@{Path=$_.FullName.Substring($repository.Length+1).Replace('\','/');Sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
    [pscustomobject]@{Success=$success;Utc=[DateTime]::UtcNow;FocusedFormat=$success;FocusedVerify=$success;MeasurementReleaseBuild=$success;SupervisorReleaseBuild=$success;PowerShellParse=$success;SourceHashes=$sources;NativeOrGuiStarted=$false;SqlAccess=$false;SchemaChecksRun=$false}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $artifact 'prepared-verification.json') -Encoding UTF8
}
if(-not $success){throw 'Preparation incomplete'}
[pscustomobject]@{Prepared=$true;NativeOrGuiStarted=$false;ArtifactsPrivate=$true}|ConvertTo-Json
