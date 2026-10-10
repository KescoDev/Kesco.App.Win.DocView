param([Parameter(Mandatory=$true)][string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$files=@(Get-ChildItem -LiteralPath $EvidenceDirectory -Filter '*native.png' | Sort-Object Name)
$sheet=0
for($offset=0;$offset -lt $files.Count;$offset+=4){
    $items=@($files | Select-Object -Skip $offset -First 4)
    $images=@($items | ForEach-Object { [Drawing.Image]::FromFile($_.FullName) })
    $columnWidth=($images | ForEach-Object {$_.Width} | Measure-Object -Maximum).Maximum
    $rowHeight=($images | ForEach-Object {$_.Height} | Measure-Object -Maximum).Maximum+28
    $bitmap=[Drawing.Bitmap]::new([int]($columnWidth*2),[int]($rowHeight*2))
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    $font=New-Object Drawing.Font 'Consolas',10
    try{
        $graphics.Clear([Drawing.Color]::White)
        for($index=0;$index -lt $images.Count;$index++){
            $x=($index%2)*$columnWidth; $y=[Math]::Floor($index/2)*$rowHeight
            $graphics.DrawString($items[$index].Name,$font,[Drawing.Brushes]::Black,$x,$y)
            $graphics.DrawImageUnscaled($images[$index],$x,($y+28))
        }
        $destination=Join-Path $EvidenceDirectory ('review-sheet-'+$sheet+'.png')
        $bitmap.Save($destination,[Drawing.Imaging.ImageFormat]::Png)
        $destination
    }
    finally{ $graphics.Dispose(); $font.Dispose(); $bitmap.Dispose(); foreach($image in $images){$image.Dispose()} }
    $sheet++
}
