<#
.SYNOPSIS
Imports reviewed legacy command pixels as WPF PNG resources without object deserialization.
.DESCRIPTION
Offline tool for the exact pinned source checkout. A closed bounded reader extracts
one byte-array record, ImageList palette pixels and transparency mask. No legacy
assembly, ResourceReader, BinaryFormatter or WinForms object is created. Output is
fixed inside the modern source tree. PNGs and provenance are reviewable build inputs.
#>
[CmdletBinding()]
param([string]$LegacyDirectory=(Join-Path $PSScriptRoot '..\..\docView_old'))
$ErrorActionPreference='Stop'
$legacy=[IO.Path]::GetFullPath($LegacyDirectory)
$revision=& git -C $legacy rev-parse HEAD
if($LASTEXITCODE -ne 0 -or $revision -ne 'cda8bc4eb27e7c72189ed40781b1d10cbebf1537'){throw 'Unexpected legacy baseline'}
Add-Type -AssemblyName PresentationCore,WindowsBase
if(-not ('DocViewLegacyIconPixels' -as [type])){Add-Type -Path (Join-Path $PSScriptRoot 'LegacyIconPixels.cs') -ReferencedAssemblies PresentationCore,WindowsBase,System.Xaml}
$output=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\Assets\Legacy'))
$null=New-Item -ItemType Directory -Path $output -Force
$relative='Kesco.App.Win.DocView/Forms/MainFormDialog.resx'
$source=Join-Path $legacy $relative
if((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne 'B4F2E85A3A35F30C029065004938B7071A2E9E68BB67AF63B5DD9FDFD514D7D8'){throw 'Unreviewed ImageList source changes'}
if((Get-Item -LiteralPath $source).Length -gt 2097152){throw 'RESX size limit'}
$settings=[Xml.XmlReaderSettings]::new();$settings.DtdProcessing='Prohibit';$settings.XmlResolver=$null;$settings.MaxCharactersInDocument=2097152
$reader=[Xml.XmlReader]::Create($source,$settings);$xml=[Xml.XmlDocument]::new();$xml.XmlResolver=$null
try{$xml.Load($reader)}finally{$reader.Dispose()}
$nodes=$xml.SelectNodes('/root/data[@name="toolbarImageList.ImageStream"]')
if($nodes.Count -ne 1 -or $nodes[0].GetAttribute('mimetype') -ne 'application/x-microsoft.net.object.binary.base64'){throw 'Unexpected ImageStream node'}
$encoded=$nodes[0].SelectSingleNode('value').InnerText;if($encoded.Length -gt 65536){throw 'Encoded resource size limit'}
$payload=[DocViewLegacyIconPixels]::Payload([Convert]::FromBase64String($encoded))
[DocViewLegacyIconPixels]::Export($payload,$output)
$entries=[Collections.Generic.List[object]]::new()
for($index=0;$index -lt 48;$index++){
    $name='toolbar-{0:D2}.png' -f $index
    $commands=@($xml.SelectNodes('/root/data')|Where-Object {$_.GetAttribute('name') -like '*.ImageIndex' -and $_.SelectSingleNode('value').InnerText -eq [string]$index}|ForEach-Object {$_.GetAttribute('name')})
    $entries.Add([pscustomobject]@{File=$name;Source=$relative;Resource='toolbarImageList.ImageStream';Index=$index;Commands=$commands;Sha256=(Get-FileHash -LiteralPath (Join-Path $output $name) -Algorithm SHA256).Hash})
}
foreach($command in @('Undo','Redo')){
    $relativeFile="Kesco.App.Win.DocView/Resources/Images/Image$command.bmp";$input=Join-Path $legacy $relativeFile
    $expected=if($command -eq 'Undo'){'12F63BAD85129E417558DC05268D8B5462A4CA3E893CE28ACA39CE309A5E9A09'}else{'7AD5C5B1A5E036A3F38464C317AD1B24F05200A4673665990C2D251561AB85F4'}
    if((Get-FileHash -LiteralPath $input -Algorithm SHA256).Hash -ne $expected){throw 'Unreviewed undo/redo source changes'}
    $bytes=[IO.File]::ReadAllBytes($input);[DocViewLegacyIconPixels]::ValidatePng($bytes)
    $name=$command.ToLowerInvariant()+'.png';[IO.File]::WriteAllBytes((Join-Path $output $name),$bytes)
    $entries.Add([pscustomobject]@{File=$name;Source=$relativeFile;Resource="Image$command";Index=$null;Commands=@($command.ToLowerInvariant()+'Button.Image');Sha256=(Get-FileHash -LiteralPath $input -Algorithm SHA256).Hash})
}
$manifest=[pscustomobject]@{Version=1;LegacyCommit=$revision;ImageListSourceSha256=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash;Width=16;Height=16;Method='Closed bounded literal record reader; palette plus transparency mask; no type instantiation';Icons=$entries}
[IO.File]::WriteAllText((Join-Path $output 'manifest.json'),($manifest|ConvertTo-Json -Depth 7),[Text.UTF8Encoding]::new($false))
Write-Host 'INFO: Imported 50 reviewed 16x16 PNG resources with provenance; no legacy objects instantiated.'
