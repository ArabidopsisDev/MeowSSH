param(
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\src\MeowSSH.App\Assets\Brand\meowssh-mark.png'),
    [string]$IconOutputPath = (Join-Path $PSScriptRoot '..\src\MeowSSH.App\Assets\Brand\meowssh.ico')
)

Add-Type -AssemblyName System.Drawing

$bitmap = [System.Drawing.Bitmap]::new(256, 256, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$path = [System.Drawing.Drawing2D.GraphicsPath]::new()
$catBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 229, 111, 167))
$glyphPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255, 67, 199, 222), 16)

try {
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.Clear([System.Drawing.Color]::FromArgb(255, 9, 20, 47))

    $path.StartFigure()
    $path.AddLine(46, 103, 46, 48)
    $path.AddLine(46, 48, 88, 80)
    $path.AddBezier(88, 80, 105, 73, 151, 73, 168, 80)
    $path.AddLine(168, 80, 210, 48)
    $path.AddLine(210, 48, 210, 103)
    $path.AddBezier(210, 103, 220, 118, 219, 171, 194, 193)
    $path.AddBezier(194, 193, 169, 215, 87, 215, 62, 193)
    $path.AddBezier(62, 193, 37, 171, 36, 118, 46, 103)
    $path.CloseFigure()
    $graphics.FillPath($catBrush, $path)

    $glyphPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $glyphPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $glyphPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $graphics.DrawLines($glyphPen, [System.Drawing.Point[]]@(
        [System.Drawing.Point]::new(82, 116),
        [System.Drawing.Point]::new(116, 145),
        [System.Drawing.Point]::new(82, 174)
    ))
    $graphics.DrawLine($glyphPen, 136, 174, 174, 174)

    $resolvedOutput = [System.IO.Path]::GetFullPath($OutputPath)
    [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($resolvedOutput)) | Out-Null
    $bitmap.Save($resolvedOutput, [System.Drawing.Imaging.ImageFormat]::Png)

    $iconImages = foreach ($size in @(16, 24, 32, 48, 64, 128, 256)) {
        $iconBitmap = [System.Drawing.Bitmap]::new(
            $size,
            $size,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $iconGraphics = [System.Drawing.Graphics]::FromImage($iconBitmap)
        $iconStream = [System.IO.MemoryStream]::new()

        try {
            $iconGraphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $iconGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $iconGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $iconGraphics.DrawImage($bitmap, 0, 0, $size, $size)
            $iconBitmap.Save($iconStream, [System.Drawing.Imaging.ImageFormat]::Png)

            [pscustomobject]@{
                Size = $size
                Data = $iconStream.ToArray()
            }
        }
        finally {
            $iconStream.Dispose()
            $iconGraphics.Dispose()
            $iconBitmap.Dispose()
        }
    }

    $resolvedIconOutput = [System.IO.Path]::GetFullPath($IconOutputPath)
    [System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($resolvedIconOutput)) | Out-Null
    $iconFile = [System.IO.File]::Create($resolvedIconOutput)
    $iconWriter = [System.IO.BinaryWriter]::new($iconFile)

    try {
        $iconWriter.Write([uint16]0)
        $iconWriter.Write([uint16]1)
        $iconWriter.Write([uint16]$iconImages.Count)

        $imageOffset = 6 + (16 * $iconImages.Count)
        foreach ($iconImage in $iconImages) {
            $dimension = if ($iconImage.Size -eq 256) { 0 } else { $iconImage.Size }
            $iconWriter.Write([byte]$dimension)
            $iconWriter.Write([byte]$dimension)
            $iconWriter.Write([byte]0)
            $iconWriter.Write([byte]0)
            $iconWriter.Write([uint16]1)
            $iconWriter.Write([uint16]32)
            $iconWriter.Write([uint32]$iconImage.Data.Length)
            $iconWriter.Write([uint32]$imageOffset)
            $imageOffset += $iconImage.Data.Length
        }

        foreach ($iconImage in $iconImages) {
            $iconWriter.Write($iconImage.Data)
        }
    }
    finally {
        $iconWriter.Dispose()
        $iconFile.Dispose()
    }
}
finally {
    $glyphPen.Dispose()
    $catBrush.Dispose()
    $path.Dispose()
    $graphics.Dispose()
    $bitmap.Dispose()
}
