[CmdletBinding()]
param([string]$LegacyRoot='C:\docView_migration\docView_old')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$source=Join-Path $LegacyRoot 'Kesco.Lib.Win.Document/Controls/DocControl.resx'
$destination=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src/DocView.Presentation.Wpf/Assets/Icons'))
[xml]$xml=Get-Content -LiteralPath $source -Raw -Encoding UTF8
$data=[Convert]::FromBase64String(($xml.root.data | Where-Object {$_.name -eq 'varImageList.ImageStream'}).value)
$positions=@(for($i=5;$i -lt $data.Length-4;$i++){if($data[$i] -eq 77 -and $data[$i+1] -eq 83 -and $data[$i+2] -eq 70 -and $data[$i+3] -eq 116){$i}})
if($positions.Count -ne 1){throw 'UNEXPECTED_LITERAL_ATLAS'}
$offset=$positions[0];$length=[BitConverter]::ToInt32($data,$offset-5)
if($data[$offset-1] -ne 2 -or $offset+$length -ne $data.Length-1 -or $data[-1] -ne 11){throw 'UNEXPECTED_LITERAL_BOUNDS'}
$decoded=[Collections.Generic.List[byte]]::new()
for($i=$offset+4;$i -lt $offset+$length;$i+=2){
 if($i+1 -ge $offset+$length -or $decoded.Count+$data[$i] -gt 65536){throw 'INVALID_BOUNDED_RLE'}
 for($j=0;$j -lt $data[$i];$j++){$decoded.Add($data[$i+1])}
}
$atlas=$decoded.ToArray()
if([BitConverter]::ToUInt16($atlas,0) -ne 0x4c49){throw 'INVALID_ATLAS'}
$count=[BitConverter]::ToUInt16($atlas,4);$color=28
if($atlas[$color] -ne 66 -or $atlas[$color+1] -ne 77){throw 'INVALID_COLOR_BMP'}
$mask=$color+54+1024+[BitConverter]::ToInt32($atlas,$color+18)*[BitConverter]::ToInt32($atlas,$color+22)
$width=[BitConverter]::ToInt32($atlas,$color+18);$height=[BitConverter]::ToInt32($atlas,$color+22)
if($count -ne 22 -or $width -ne 64 -or $height -lt 80 -or $height -gt 256 -or
 [BitConverter]::ToUInt16($atlas,$color+28) -ne 8 -or [BitConverter]::ToUInt16($atlas,$mask+28) -ne 1 -or
 [BitConverter]::ToInt32($atlas,$mask+18) -ne $width -or [BitConverter]::ToInt32($atlas,$mask+22) -ne $height){throw 'UNEXPECTED_TREE_ATLAS_GEOMETRY'}
$pixels=$color+[BitConverter]::ToInt32($atlas,$color+10);$maskPixels=$mask+[BitConverter]::ToInt32($atlas,$mask+10)
$records=@()
for($index=0;$index -lt $count;$index++){
 $bitmap=[Drawing.Bitmap]::new(16,16,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
 try{
  for($y=0;$y -lt 16;$y++){for($x=0;$x -lt 16;$x++){
   $ax=($index%4)*16+$x;$ay=[int][Math]::Floor($index/4)*16+$y;$row=$height-1-$ay
   $palette=$color+54+4*$atlas[$pixels+$row*$width+$ax]
   $transparent=($atlas[$maskPixels+$row*($width/8)+[int][Math]::Floor($ax/8)] -band (128 -shr ($ax%8))) -ne 0
   $alpha=if($transparent){0}else{255}
   $bitmap.SetPixel($x,$y,[Drawing.Color]::FromArgb($alpha,$atlas[$palette+2],$atlas[$palette+1],$atlas[$palette]))
  }}
  $file='variant-{0:00}.png' -f $index;$path=Join-Path $destination $file
  $bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)
  $records+=[pscustomobject]@{File=$file;Index=$index;Sha256=(Get-FileHash -LiteralPath $path).Hash}
 }finally{$bitmap.Dispose()}
}
$manifest=[pscustomobject]@{Source='Kesco.Lib.Win.Document/Controls/DocControl.resx';Resource='varImageList.ImageStream';
 MappingSource='Kesco.Lib.Win.Document/Items/VarListItem/VariantType.cs';DeserializedObjects=$false;Images=$records}
[IO.File]::WriteAllText((Join-Path $destination 'variant-parity-manifest.json'),(ConvertTo-Json $manifest -Depth 4),[Text.UTF8Encoding]::new($false))
$manifest | Select-Object Source,Resource,DeserializedObjects
