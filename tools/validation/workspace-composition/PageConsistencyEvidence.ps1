<#
.SYNOPSIS
Reads unmodified synthetic screenshots to identify the actually painted page.
.DESCRIPTION
Demo renderer encodes the zero-based page in the green grid channel (100/140/180).
Only the clipped main image rectangle is examined; thumbnails and UI text are excluded.
The caller owns UIA sampling/capture ordering. This reader cannot prove production codec fidelity.
#>
function Get-DocViewSyntheticPaintEvidence {
    param([Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][int]$Left,[Parameter(Mandatory)][int]$Top,
        [Parameter(Mandatory)][int]$Right,[Parameter(Mandatory)][int]$Bottom)
    Add-Type -AssemblyName PresentationCore
    $stream=[IO.File]::OpenRead($Path)
    try {
        $decoder=[Windows.Media.Imaging.BitmapDecoder]::Create($stream,[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $frame=[Windows.Media.Imaging.FormatConvertedBitmap]::new($decoder.Frames[0],[Windows.Media.PixelFormats]::Bgra32,$null,0)
        $width=$frame.PixelWidth;$height=$frame.PixelHeight
        if($Left -lt 0 -or $Top -lt 0 -or $Right -gt $width -or $Bottom -gt $height -or $Right -le $Left -or $Bottom -le $Top){throw 'Invalid image-only pixel region'}
        $pixels=[byte[]]::new($width*$height*4);$frame.CopyPixels($pixels,$width*4,0)
        $counts=@(0,0,0)
        for($y=$Top;$y -lt $Bottom;$y++) {for($x=$Left;$x -lt $Right;$x++) {
            $offset=($y*$width+$x)*4
            # Original image10010 has B200/R180. Tolerance excludes interpolated background edges.
            if([math]::Abs([int]$pixels[$offset]-200) -le 5 -and [math]::Abs([int]$pixels[$offset+2]-180) -le 5){
                for($index=0;$index -lt 3;$index++){if([math]::Abs([int]$pixels[$offset+1]-(100+40*$index)) -le 2){$counts[$index]++}}
            }
        }}
        $candidates=@(0..2|Where-Object {$counts[$_] -ge 1000})
        if($candidates.Count -ne 1){throw 'Painted page marker absent or mixed; UIA alone cannot accept this frame'}
        [pscustomobject]@{Page=1+$candidates[0];MarkerCounts=$counts;PixelWidth=$width;PixelHeight=$height;Sha256=(Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant();Region=@($Left,$Top,$Right,$Bottom)}
    }finally{$stream.Dispose()}
}

<#
.SYNOPSIS
Hashes an unmodified pixel rectangle for exact historical/current footer comparison.
.DESCRIPTION
This does not rewrite/crop any PNG. Matching glyph pixels tie the historical screenshot
to a current UIA-confirmed footer without claiming OCR or trusting a transcribed caption.
#>
function Get-DocViewPixelRegionHash {
    param([Parameter(Mandatory)][string]$Path,[int]$Left,[int]$Top,[int]$Width,[int]$Height)
    Add-Type -AssemblyName PresentationCore
    $stream=[IO.File]::OpenRead($Path)
    try{
        $decoder=[Windows.Media.Imaging.BitmapDecoder]::Create($stream,[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        $frame=[Windows.Media.Imaging.FormatConvertedBitmap]::new($decoder.Frames[0],[Windows.Media.PixelFormats]::Bgra32,$null,0)
        $pixels=[byte[]]::new($Width*$Height*4)
        $frame.CopyPixels([Windows.Int32Rect]::new($Left,$Top,$Width,$Height),$pixels,$Width*4,0)
        $hash=[Security.Cryptography.SHA256]::Create()
        try{([BitConverter]::ToString($hash.ComputeHash($pixels))).Replace('-','').ToLowerInvariant()}finally{$hash.Dispose()}
    }finally{$stream.Dispose()}
}
