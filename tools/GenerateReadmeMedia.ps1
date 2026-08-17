param(
    [string]$PreviewDirectory = (Join-Path $PSScriptRoot '..\artifacts\ui-preview'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\docs\images')
)

Add-Type -AssemblyName System.Drawing

$resolvedPreviewDirectory = [System.IO.Path]::GetFullPath($PreviewDirectory)
$resolvedOutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
[System.IO.Directory]::CreateDirectory($resolvedOutputDirectory) | Out-Null

$mediaFiles = [ordered]@{
    'meowssh-day.png' = 'meowssh-workbench-day.png'
    'meowssh-night.png' = 'meowssh-workbench-night.png'
    'meowssh-terminal.png' = 'meowssh-terminal.png'
    'meowssh-terminal-search.png' = 'meowssh-terminal-search.png'
}

foreach ($mediaFile in $mediaFiles.GetEnumerator()) {
    $sourcePath = Join-Path $resolvedPreviewDirectory $mediaFile.Key
    if (-not [System.IO.File]::Exists($sourcePath)) {
        throw "Missing UI preview: $sourcePath. Run the headless UI tests first."
    }

    [System.IO.File]::Copy(
        $sourcePath,
        (Join-Path $resolvedOutputDirectory $mediaFile.Value),
        $true)
}

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$markPath = Join-Path $repositoryRoot 'src\MeowSSH.App\Assets\Brand\meowssh-mark.png'
$nightPreviewPath = Join-Path $resolvedPreviewDirectory 'meowssh-night.png'
$bannerPath = Join-Path $resolvedOutputDirectory 'meowssh-banner.png'

$banner = [System.Drawing.Bitmap]::new(1600, 640, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($banner)
$mark = [System.Drawing.Image]::FromFile($markPath)
$nightPreview = [System.Drawing.Image]::FromFile($nightPreviewPath)
$backgroundBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 9, 20, 47))
$panelBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 14, 27, 51))
$shadowBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(105, 0, 0, 0))
$accentBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 229, 111, 167))
$whiteBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 245, 247, 251))
$secondaryBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 174, 190, 212))
$badgeBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 20, 39, 68))
$borderPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255, 60, 81, 112), 2)
$titleFont = [System.Drawing.Font]::new('Segoe UI', 52, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$subtitleFont = [System.Drawing.Font]::new('Microsoft YaHei UI', 25, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
$bodyFont = [System.Drawing.Font]::new('Segoe UI', 18, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
$badgeFont = [System.Drawing.Font]::new('Segoe UI', 15, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)

try {
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit

    $graphics.FillRectangle($backgroundBrush, 0, 0, 1600, 640)
    $graphics.FillRectangle($panelBrush, 0, 0, 584, 640)
    $graphics.FillRectangle($accentBrush, 72, 334, 52, 5)
    $graphics.DrawImage($mark, 72, 80, 96, 96)
    $graphics.DrawString('MeowSSH', $titleFont, $whiteBrush, 72, 205)
    $graphics.DrawString('轻巧、克制的跨平台 SSH 工作台', $subtitleFont, $whiteBrush, 72, 275)
    $graphics.DrawString('SESSION LIBRARY  ·  MULTI-TAB TERMINAL  ·  SEARCH', $bodyFont, $secondaryBrush, 72, 365)

    $badges = @('AVALONIA', '.NET 8', 'DAY / NIGHT')
    $badgeX = 72
    foreach ($badge in $badges) {
        $badgeSize = $graphics.MeasureString($badge, $badgeFont)
        $badgeWidth = [int][Math]::Ceiling($badgeSize.Width) + 26
        $graphics.FillRectangle($badgeBrush, $badgeX, 432, $badgeWidth, 36)
        $graphics.DrawRectangle($borderPen, $badgeX, 432, $badgeWidth, 36)
        $graphics.DrawString($badge, $badgeFont, $secondaryBrush, $badgeX + 13, 440)
        $badgeX += $badgeWidth + 10
    }

    $graphics.FillRectangle($shadowBrush, 606, 42, 962, 586)
    $graphics.FillRectangle($badgeBrush, 594, 30, 962, 586)
    $graphics.DrawRectangle($borderPen, 594, 30, 962, 586)
    $graphics.DrawImage($nightPreview, 606, 42, 938, 572)

    $banner.Save($bannerPath, [System.Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $badgeFont.Dispose()
    $bodyFont.Dispose()
    $subtitleFont.Dispose()
    $titleFont.Dispose()
    $borderPen.Dispose()
    $badgeBrush.Dispose()
    $secondaryBrush.Dispose()
    $whiteBrush.Dispose()
    $accentBrush.Dispose()
    $shadowBrush.Dispose()
    $panelBrush.Dispose()
    $backgroundBrush.Dispose()
    $nightPreview.Dispose()
    $mark.Dispose()
    $graphics.Dispose()
    $banner.Dispose()
}
