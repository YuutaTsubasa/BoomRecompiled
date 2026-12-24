# Rasterize the three static Rubik faces from Expo Google Fonts for SDL.
# Run on Windows. Keep the corresponding OFL notice beside the atlas.
param([Parameter(Mandatory)][string]$Source)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$dest = Join-Path $PSScriptRoot '../src/Boom.Launcher/Fonts'
$faces = '600SemiBold', '800ExtraBold', '900Black_Italic'
$letters = -join [char[]](@(32..126) + @(0x2019,0x201c,0x201d,0x2026,0x2013,0x2014,0xd7))
$em = 72
$cell = 108
# Leave space for negative side bearings, especially the italic j.
$pad = 18
$baseline = 76
$columns = 18
$rows = [int][Math]::Ceiling($letters.Length * $faces.Length / $columns)
$image = [Drawing.Bitmap]::new($columns * $cell, $rows * $cell)
$graphics = [Drawing.Graphics]::FromImage($image)
$graphics.Clear([Drawing.Color]::Transparent)
$graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAlias
$format = [Drawing.StringFormat]::GenericTypographic.Clone()
$format.FormatFlags = $format.FormatFlags -bor [Drawing.StringFormatFlags]::MeasureTrailingSpaces
$advance = [Collections.Generic.List[double]]::new()
try {
    foreach ($name in $faces) {
        $collection = [Drawing.Text.PrivateFontCollection]::new()
        $font = $null
        try {
            $file = Join-Path $Source "Rubik_$name.ttf"
            $collection.AddFontFile((Resolve-Path -LiteralPath $file).Path)
            $family = $collection.Families[0]
            if ($family.Name -notlike 'Rubik*') { throw "Unexpected font in $file" }
            $style = if ($name.EndsWith('_Italic')) { [Drawing.FontStyle]::Italic } else { [Drawing.FontStyle]::Regular }
            $font = [Drawing.Font]::new($family, $em, $style, [Drawing.GraphicsUnit]::Pixel)
            $ascent = $em * $family.GetCellAscent($style) / $family.GetEmHeight($style)
            foreach ($c in $letters.ToCharArray()) {
                $x = ($advance.Count % $columns) * $cell + $pad
                $y = [Math]::Floor($advance.Count / $columns) * $cell + $baseline - $ascent
                $graphics.DrawString([string]$c, $font, [Drawing.Brushes]::White, [Drawing.PointF]::new($x, $y), $format)
                $advance.Add([Math]::Round($graphics.MeasureString([string]$c, $font, 1000, $format).Width, 2))
            }
        } finally {
            if ($font) { $font.Dispose() }
            $collection.Dispose()
        }
    }
    $metadata = [ordered]@{
        Em = $em; Cell = $cell; Columns = $columns; Pad = $pad; Baseline = $baseline
        Letters = $letters; Advance = $advance
    }
    $image.Save((Join-Path $dest 'UiFont.png'), [Drawing.Imaging.ImageFormat]::Png)
    [IO.File]::WriteAllText((Join-Path $dest 'UiFont.json'), ($metadata | ConvertTo-Json -Compress))
    $license = Get-Content -LiteralPath (Join-Path $Source 'OFL.txt') -Encoding utf8
    [IO.File]::WriteAllLines((Join-Path $dest 'OFL.txt'), [string[]]$license.TrimEnd())
} finally {
    $graphics.Dispose()
    $image.Dispose()
    $format.Dispose()
}
