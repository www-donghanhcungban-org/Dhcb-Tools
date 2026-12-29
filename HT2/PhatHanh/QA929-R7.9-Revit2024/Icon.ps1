$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
function ink($c){[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml("#$c"))}
function box($x,$y,$w,$h,$c,$r=0){
$b=ink $c
if(!$r){$g.FillRectangle($b,$x,$y,$w,$h)}else{
$q=[Drawing.Drawing2D.GraphicsPath]::new();$z=$r*2
$q.AddArc($x,$y,$z,$z,180,90);$q.AddArc(($x+$w-$z),$y,$z,$z,270,90);$q.AddArc(($x+$w-$z),($y+$h-$z),$z,$z,0,90);$q.AddArc($x,($y+$h-$z),$z,$z,90,90);$q.CloseFigure();$g.FillPath($b,$q);$q.Dispose()};$b.Dispose()}
function txt($x,$y,$s,$sz=15,$c='19334A',$bold=0,$face='Segoe UI'){
$f=[Drawing.Font]::new($face,$sz,[Drawing.FontStyle]$bold,[Drawing.GraphicsUnit]::Pixel);$b=ink $c;$g.DrawString([string]$s,$f,$b,[single]$x,[single]$y,[Drawing.StringFormat]::GenericTypographic);$b.Dispose();$f.Dispose()}
function stroke($x,$y,$x2,$y2,$c='DFE6ED',$w=1){$p=[Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml("#$c"),$w);$g.DrawLine($p,$x,$y,$x2,$y2);$p.Dispose()}
$white='FFFFFF'
$im=[Drawing.Bitmap]::new(32,32)
$g=[Drawing.Graphics]::FromImage($im)
$g.SmoothingMode='AntiAlias'
$g.TextRenderingHint='AntiAliasGridFit'
$g.ScaleTransform(0.54,0.54)
$g.TranslateTransform(-15,-8)
box 27 14 32 39 '6A9EC1' 4;box 20 20 32 39 'F3FBFF' 4
stroke 26 26 45 26 '89ACBF' 1.5;stroke 26 31 39 31 '89ACBF' 1.5
box 16 38 31 16 'D94640' 3;txt 21 39 'PDF' 10 $white 1
box 40 46 34 16 '197CC1' 3;txt 45 47 'DWG' 10 $white 1
$g.Dispose()
$im.Save("$PSScriptRoot\Issue.png",[Drawing.Imaging.ImageFormat]::Png)
$im.Dispose()


