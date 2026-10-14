[CmdletBinding()]
param([string]$LegacyRoot='C:\docView_migration\docView_old')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$source=Join-Path $LegacyRoot 'Kesco.Lib.Win.Document\Dialogs\SendMessageDialog.resx'
[xml]$xml=Get-Content -LiteralPath $source -Raw -Encoding UTF8
$destination=Join-Path $PSScriptRoot '..\src\DocView.Presentation.Wpf\Assets\Icons'
$records=@()
foreach($name in @('two','one','last','five')) {
    $resource='pictureBox_'+$name+'.Image'
    $bytes=[Convert]::FromBase64String(($xml.root.data | Where-Object name -eq $resource).value)
    if($bytes.Length -gt 65536 -or [Text.Encoding]::ASCII.GetString($bytes,0,6) -ne 'GIF89a'){throw 'Unexpected literal GIF resource'}
    $stream=[IO.MemoryStream]::new($bytes,$false)
    try {
        $image=[Drawing.Image]::FromStream($stream)
        try {
            if($image.Width -ne 24 -or $image.Height -ne 20){throw 'Unexpected message icon dimensions'}
            $file='send-'+$name+'.png';$path=Join-Path $destination $file
            $image.Save($path,[Drawing.Imaging.ImageFormat]::Png)
            $records += [pscustomobject]@{File=$file;Source='Kesco.Lib.Win.Document/Dialogs/SendMessageDialog.resx';Resource=$resource;Sha256=(Get-FileHash -LiteralPath $path).Hash}
        } finally {$image.Dispose()}
    } finally {$stream.Dispose()}
}
$records | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $destination 'send-parity-manifest.json') -Encoding UTF8
