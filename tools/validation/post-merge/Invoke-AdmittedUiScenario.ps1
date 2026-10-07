<# Launches an existing finite UI supervisor only after kernel job admission. The caller owns the stand lease. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$AdmissionFile,[Parameter(Mandatory)][string]$ScriptPath,
    [Parameter(Mandatory)][string]$ArtifactDirectory,[int]$TimeoutSeconds=600,[int]$StepTimeoutSeconds=65)
$ErrorActionPreference='Stop'
$watch=[Diagnostics.Stopwatch]::StartNew()
while(-not [IO.File]::Exists($AdmissionFile)){
    if($watch.Elapsed.TotalSeconds -ge 30){throw 'Job admission deadline exceeded'}
    Start-Sleep -Milliseconds 20
}
& (Join-Path $PSScriptRoot '../../Invoke-DocViewUiScenario.ps1') -ScriptPath $ScriptPath -ArtifactDirectory $ArtifactDirectory -TimeoutSeconds $TimeoutSeconds -StepTimeoutSeconds $StepTimeoutSeconds
