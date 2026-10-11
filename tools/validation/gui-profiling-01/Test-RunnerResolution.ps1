$ErrorActionPreference='Stop'
$root=Join-Path $env:TEMP ('DocView-RunnerResolutionTest-'+[guid]::NewGuid().ToString('N'))
$tool=Join-Path $root 'tool';$evidence=Join-Path $root 'evidence';$null=[IO.Directory]::CreateDirectory((Join-Path $tool 'Runner/bin/Release/net10.0-windows'))
[IO.File]::WriteAllText((Join-Path $tool 'Runner/bin/Release/net10.0-windows/Runner.exe'),'STALE')
$global:DocViewResolutionTestMode='success';$global:DocViewResolutionTestBuilds=0
function dotnet {
    $Arguments=@($args)
    $global:DocViewResolutionTestBuilds++;$out=$Arguments[[Array]::IndexOf($Arguments,'-o')+1]
    if($global:DocViewResolutionTestMode -eq 'success'){
        [IO.File]::WriteAllText((Join-Path $out 'Runner.exe'),'FRESH')
        [IO.File]::WriteAllText((Join-Path $out 'Runner.dll'),'EXACT_ASSEMBLY')
    }
    $global:LASTEXITCODE=$(if($global:DocViewResolutionTestMode -eq 'failed'){1}else{0})
}
$resolve=Join-Path $PSScriptRoot 'Resolve-ProfileRunner.ps1'
$a=& $resolve -ToolDirectory $tool -EvidenceDirectory $evidence
$b=& $resolve -ToolDirectory $tool -EvidenceDirectory $evidence
if($a.Executable -eq $b.Executable -or (Get-Content $a.Executable -Raw) -ne 'FRESH'){throw 'Stale/shared source output selected'}
$global:DocViewResolutionTestMode='empty';try{$null=& $resolve -ToolDirectory $tool -EvidenceDirectory $evidence;throw 'NOT_REJECTED'}catch{if($_.Exception.Message -eq 'NOT_REJECTED'){throw 'Absent new output fell back to stale EXE'}}
$global:DocViewResolutionTestMode='failed';try{$null=& $resolve -ToolDirectory $tool -EvidenceDirectory $evidence;throw 'NOT_REJECTED'}catch{if($_.Exception.Message -eq 'NOT_REJECTED'){throw 'Failed build fell back to stale EXE'}}
$count=$global:DocViewResolutionTestBuilds;$explicit=& $resolve -ToolDirectory $tool -EvidenceDirectory $evidence -RunnerExecutable $a.Executable
if($global:DocViewResolutionTestBuilds -ne $count -or $explicit.AssemblyHash -ne $a.AssemblyHash){throw 'Explicit runner not pinned'}
[IO.File]::WriteAllText((Join-Path $tool 'automation-manifest.json'),'{}')
try{$null=& $resolve -ToolDirectory $tool -EvidenceDirectory $evidence;throw 'NOT_REJECTED'}catch{if($_.Exception.Message -eq 'NOT_REJECTED'){throw 'Broken SDK-free bundle fell back to source/stale runner'}}
if($global:DocViewResolutionTestBuilds -ne $count){throw 'Bundle unexpectedly invoked SDK'}
'PASS: unique fresh output, failed/empty builds reject stale EXE, explicit assembly hash pinned, broken bundle never invokes SDK'
