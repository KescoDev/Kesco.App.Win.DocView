[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactDirectory)
$ErrorActionPreference='Stop'
$evidence=[IO.Path]::GetFullPath($ArtifactDirectory)
if(Test-Path -LiteralPath $evidence){throw 'Fresh artifact directory required'}
New-Item -ItemType Directory -Path $evidence|Out-Null
$hostExe=Join-Path $PSScriptRoot 'FixtureHost\bin\tiff\Native\Release\net10.0-windows\FixtureHost.exe'
$inspectorExe=Join-Path $PSScriptRoot 'Inspector\bin\tiff\Native\Release\net10.0-windows\Inspector.exe'
$node=Join-Path $env:LOCALAPPDATA 'DocViewDevTools\node-v24.22.1-win-x64\node.exe'
function Inspect-Owned([int]$TargetPid,[string]$Backend,[string]$Name,[long]$Handle){
    $info=[Diagnostics.ProcessStartInfo]::new($inspectorExe)
    $info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
    foreach($arg in @([string]$TargetPid,$Backend,(Join-Path $evidence $Name),[string]$Handle)){$info.ArgumentList.Add($arg)}
    $inspection=[Diagnostics.Process]::Start($info)
    try{
        $stdout=$inspection.StandardOutput.ReadToEndAsync();$stderr=$inspection.StandardError.ReadToEndAsync()
        $timedOut=!$inspection.WaitForExit(30000)
        if($timedOut){$inspection.Kill($true);$inspection.WaitForExit()}
        [IO.File]::WriteAllText((Join-Path $evidence ($Name+'-inspector.stdout.txt')),$stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText((Join-Path $evidence ($Name+'-inspector.stderr.txt')),$stderr.GetAwaiter().GetResult())
        if($timedOut -or $inspection.ExitCode -ne 0){throw "Read-only inspector failed/blocked ($Backend); inspect own logs. No physical screenshot PASS claimed."}
    }finally{$inspection.Dispose()}
}
function Invoke-Fixture([string]$Name,[int]$Shift){
    $hostOutput=Join-Path $evidence ($Name+'-host')
    $info=[Diagnostics.ProcessStartInfo]::new($hostExe)
    $info.UseShellExecute=$false;$info.CreateNoWindow=$true
    $info.ArgumentList.Add($hostOutput);$info.ArgumentList.Add([string]$Shift)
    $owned=[Diagnostics.Process]::Start($info)
    try{
        $watch=[Diagnostics.Stopwatch]::StartNew();$ready=Join-Path $hostOutput 'ready.json'
        while(-not(Test-Path -LiteralPath $ready)){
            if($owned.HasExited -or $watch.Elapsed.TotalSeconds -gt 30){throw 'Owned product fixture readiness failed'}
            Start-Sleep -Milliseconds 50
        }
        $identity=Get-Content -LiteralPath $ready -Raw|ConvertFrom-Json
        if($identity.Pid -ne $owned.Id){throw 'Fixture process identity mismatch'}
        Inspect-Owned $owned.Id UIA3 $Name $identity.WindowHandle
        if($Name -eq 'baseline'){
            Inspect-Owned $owned.Id UIA3 'repeat' $identity.WindowHandle
            Inspect-Owned $owned.Id UIA2 'baseline-uia2' $identity.WindowHandle
        }
    }finally{
        if(-not $owned.HasExited){
            [IO.File]::WriteAllText((Join-Path $hostOutput 'close.request'),'Owned fixture close')
            if(-not $owned.WaitForExit(15000)){$owned.Kill($true);$owned.WaitForExit();throw 'Owned fixture exceeded close deadline'}
        }
        [pscustomobject]@{Name=$Name;Pid=$owned.Id;ExitCode=$owned.ExitCode;OwnedProcessOnly=$true}|ConvertTo-Json|Set-Content (Join-Path $evidence ($Name+'-supervisor.json')) -Encoding utf8
    }
}
Invoke-Fixture baseline 0
Invoke-Fixture shifted 6
& $node (Join-Path $PSScriptRoot 'smoke.mjs') (Join-Path $evidence 'baseline') (Join-Path $evidence 'repeat') (Join-Path $evidence 'shifted') (Join-Path $evidence 'report')
if($LASTEXITCODE){throw 'Same/shifted product-view smoke failed'}
