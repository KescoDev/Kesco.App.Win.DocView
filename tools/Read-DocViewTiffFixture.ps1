<#
.SYNOPSIS
Independent Windows WIC reader for small B12 TIFF fixtures; not an application codec.
.DESCRIPTION
The calling test owns a finite child-process deadline. Only files inside its
docview-edit-native-* TEMP tree are accepted, with bounded file/frame/pixel sizes.
Returns raw BGRA pixels and density without using LibTiff.NET or DocView imaging.
#>
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Path)
$ErrorActionPreference='Stop'
$target=[IO.Path]::GetFullPath($Path)
$root=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
if(-not $target.StartsWith($root,[StringComparison]::OrdinalIgnoreCase)){throw 'Expected a temporary fixture'}
$relative=$target.Substring($root.Length)
if($relative.Split('\')[0] -notmatch '^docview-edit-native-[0-9a-f]{32}$'){throw 'Expected an owned B12 fixture tree'}
if((Get-Item -LiteralPath $target).Length -gt 8388608){throw 'Independent fixture reader file limit'}
Add-Type -AssemblyName PresentationCore
$stream=[IO.File]::OpenRead($target)
try{
    $decoder=[Windows.Media.Imaging.TiffBitmapDecoder]::new($stream,[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnDemand)
    if($decoder.Frames.Count -gt 16){throw 'Independent fixture reader page limit'}
    $frames=@(foreach($frame in $decoder.Frames){
        if([long]$frame.PixelWidth*$frame.PixelHeight -gt 2097152){throw 'Independent fixture reader pixel limit'}
        $converted=[Windows.Media.Imaging.FormatConvertedBitmap]::new($frame,[Windows.Media.PixelFormats]::Bgra32,$null,0)
        $stride=$frame.PixelWidth*4;$pixels=[byte[]]::new($stride*$frame.PixelHeight)
        $converted.CopyPixels($pixels,$stride,0)
        [pscustomobject]@{Width=$frame.PixelWidth;Height=$frame.PixelHeight;DpiX=$frame.DpiX;DpiY=$frame.DpiY;Pixels=[Convert]::ToBase64String($pixels)}
    })
    [pscustomobject]@{Reader='Windows WIC';Frames=$frames}|ConvertTo-Json -Depth 4 -Compress
}finally{$stream.Dispose()}
