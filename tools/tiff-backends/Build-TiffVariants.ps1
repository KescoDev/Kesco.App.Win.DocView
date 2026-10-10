#requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('Managed','Native','Both')][string]$Backend='Managed',[switch]$Interactive,[switch]$Test,
 [string]$PublishRoot,[string]$ArtifactRoot)
$ErrorActionPreference='Stop'
if($Interactive){
 $choice=Read-Host 'TIFF backend: 1 Managed (default), 2 Native, 3 Both'
 switch($choice){'2'{$Backend='Native'}'3'{$Backend='Both'}''{$Backend='Managed'}'1'{$Backend='Managed'}default{throw 'Choose 1, 2 or 3.'}}
}
if(-not $ArtifactRoot){$ArtifactRoot=Join-Path $env:TEMP ('DocView-TiffVariants-'+[guid]::NewGuid().ToString('N'))}
$variants=if($Backend -eq 'Both'){@('Managed','Native')}else{@($Backend)}
foreach($variant in $variants){
 & (Join-Path $PSScriptRoot 'Invoke-TiffTask.ps1') -Case Build -Backend $variant -ArtifactDirectory (Join-Path $ArtifactRoot ($variant+'-build')) -DeadlineSeconds 1800
 if($Test){
  & (Join-Path $PSScriptRoot 'Invoke-TiffTask.ps1') -Case Test -Backend $variant -ArtifactDirectory (Join-Path $ArtifactRoot ($variant+'-test')) -DeadlineSeconds 900 -Filter 'FullyQualifiedName~TiffBackendParityTests|FullyQualifiedName~ImagingTests|FullyQualifiedName~ProcessRendererTests|FullyQualifiedName~LocalImageDiskOutputTests'
 }
 if($PublishRoot){
  $destination=Join-Path $PublishRoot ('DocView-'+$variant+'-'+[guid]::NewGuid().ToString('N'))
  & (Join-Path $PSScriptRoot 'Invoke-TiffTask.ps1') -Case Publish -Backend $variant -ArtifactDirectory (Join-Path $ArtifactRoot ($variant+'-publish')) -Destination $destination -DeadlineSeconds 1800
 }
}
Write-Output ('Evidence: '+$ArtifactRoot)
