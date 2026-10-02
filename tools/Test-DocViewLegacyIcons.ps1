<#
.SYNOPSIS
Checks reviewed PNG provenance, alpha and bounded legacy pixel extraction failures.
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
if(-not ('DocViewLegacyIconPixels' -as [type])){Add-Type -Path (Join-Path $PSScriptRoot 'LegacyIconPixels.cs') -ReferencedAssemblies PresentationCore,WindowsBase,System.Xaml}
$assets=Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\Assets\Legacy'
$manifest=Get-Content -LiteralPath (Join-Path $assets 'manifest.json') -Raw -Encoding UTF8|ConvertFrom-Json
if($manifest.Version -ne 1 -or $manifest.Icons.Count -ne 50){throw 'Unexpected icon inventory'}
$transparent=0
foreach($entry in $manifest.Icons){
    if($entry.File -notmatch '^(toolbar-\d\d|undo|redo)\.png$'){throw 'Non-allowlisted icon path'}
    $p=Join-Path $assets $entry.File
    if((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash -ne $entry.Sha256){throw "Icon hash mismatch: $($entry.File)"}
    $bytes=[IO.File]::ReadAllBytes($p);[DocViewLegacyIconPixels]::ValidatePng($bytes)
    $stream=[IO.MemoryStream]::new($bytes,$false)
    try{
        $decoder=[Windows.Media.Imaging.BitmapDecoder]::Create($stream,[Windows.Media.Imaging.BitmapCreateOptions]::IgnoreColorProfile,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $frame=[Windows.Media.Imaging.FormatConvertedBitmap]::new($decoder.Frames[0],[Windows.Media.PixelFormats]::Bgra32,$null,0)
        $pixels=[byte[]]::new(1024);$frame.CopyPixels($pixels,64,0)
        for($i=3;$i -lt $pixels.Length;$i+=4){if($pixels[$i] -eq 0){$transparent++;break}}
    }finally{$stream.Dispose()}
}
if($transparent -lt 40){throw 'Transparency masks were lost'}
$legacy=Join-Path $PSScriptRoot '..\..\docView_old\Kesco.App.Win.DocView\Forms\MainFormDialog.resx'
$settings=[Xml.XmlReaderSettings]::new();$settings.DtdProcessing='Prohibit';$settings.XmlResolver=$null;$settings.MaxCharactersInDocument=2097152
$reader=[Xml.XmlReader]::Create($legacy,$settings);$xml=[Xml.XmlDocument]::new();$xml.XmlResolver=$null
try{$xml.Load($reader)}finally{$reader.Dispose()}
$original=[Convert]::FromBase64String($xml.SelectSingleNode('/root/data[@name="toolbarImageList.ImageStream"]/value').InnerText)
$null=[DocViewLegacyIconPixels]::Payload($original)
function Reject([byte[]]$Value,[string]$Case){$rejected=$false;try{$null=[DocViewLegacyIconPixels]::Payload($Value)}catch{$rejected=$true};if(-not $rejected){throw "Unsafe envelope accepted: $Case"}}
$changed=[byte[]]$original.Clone();$changed[0]=1;Reject $changed 'unknown root record'
$changed=[byte[]]$original.Clone();$changed[24]=88;Reject $changed 'different serialized assembly metadata'
$changed=[byte[]]$original.Clone();$changed[$changed.Length-1]=0;Reject $changed 'missing message terminator'
Reject ([byte[]]$original[0..80]) 'truncated metadata'
Reject ([byte[]]::new(65537)) 'oversized envelope'
Reject ([byte[]]($original+@(11))) 'trailing record'
[pscustomobject]@{Success=$true;Icons=50;IconsWithTransparency=$transparent;RejectedMalformedEnvelopes=6;LegacyTypesInstantiated=0}
