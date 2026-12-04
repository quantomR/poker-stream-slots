# Генерира app.ico за PokerStreamSlots: мрежа 2×2 от зелени покер маси, едната с червена рамка и точка
# („на стрийма“). Размери 16..256, PNG-кодирани.
#   powershell -ExecutionPolicy Bypass -File installer\make-icon.ps1 src\app.ico
Add-Type -AssemblyName System.Drawing

function New-RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $d = [math]::Max(1, $r * 2)
  $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure(); return $p
}

$sizes = 256, 64, 48, 32, 16
$pngs = foreach ($s in $sizes) {
  $bmp = New-Object System.Drawing.Bitmap $s, $s
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'
  $g.Clear([System.Drawing.Color]::Transparent)

  # фон: тъмен заоблен квадрат (прозорецът за стрийма)
  $bg = New-RoundRect 0 0 ($s - 1) ($s - 1) ($s * 0.18)
  $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(21, 26, 34))), $bg)

  # 2×2 слота
  $pad = $s * 0.12; $gap = [math]::Max(1, $s * 0.06)
  $cell = ($s - 2 * $pad - $gap) / 2
  $felt = [System.Drawing.Color]::FromArgb(31, 138, 76)
  $feltLight = [System.Drawing.Color]::FromArgb(52, 178, 104)
  $red = [System.Drawing.Color]::FromArgb(229, 57, 53)
  for ($i = 0; $i -lt 4; $i++) {
    $x = $pad + ($i % 2) * ($cell + $gap); $y = $pad + [math]::Floor($i / 2) * ($cell + $gap)
    $slot = New-RoundRect $x $y $cell $cell ($cell * 0.18)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(36, 43, 54))), $slot)
    if ($s -ge 32) {
      # овална маса в слота
      $ox = $x + $cell * 0.12; $oy = $y + $cell * 0.26; $ow = $cell * 0.76; $oh = $cell * 0.48
      $g.FillEllipse((New-Object System.Drawing.SolidBrush $felt), $ox, $oy, $ow, $oh)
      $g.DrawEllipse((New-Object System.Drawing.Pen $feltLight, ([math]::Max(1, $s * 0.012))), $ox, $oy, $ow, $oh)
    } else {
      $g.FillPath((New-Object System.Drawing.SolidBrush $felt), $slot)
    }
    if ($i -eq 0) {
      # слот 1 е „на стрийма“: червена рамка + точка
      $pen = New-Object System.Drawing.Pen $red, ([math]::Max(1, $s * 0.035))
      $g.DrawPath($pen, $slot)
      $dot = [math]::Max(3, $s * 0.11)
      $g.FillEllipse((New-Object System.Drawing.SolidBrush $red), ($x + $cell - $dot * 0.9), ($y - $dot * 0.1), $dot, $dot)
    }
  }
  $g.Dispose()
  $ms = New-Object System.IO.MemoryStream; $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
  , $ms.ToArray()
}

$out = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($k = 0; $k -lt $sizes.Count; $k++) {
  $s = $sizes[$k]; $d = $pngs[$k]
  $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
  $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
  $w.Write([uint32]$d.Length); $w.Write([uint32]$off); $off += $d.Length
}
foreach ($d in $pngs) { $w.Write($d) }
[System.IO.File]::WriteAllBytes($args[0], $out.ToArray())

# преглед (за README и т.н.)
if ($args.Count -gt 1) { [System.IO.File]::WriteAllBytes($args[1], $pngs[0]) }
