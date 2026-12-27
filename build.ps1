$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$fxDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"

if (-not (Test-Path $csc)) {
    throw "未找到 .NET Framework 4.x 编译器: $csc"
}

# Generate a clean embedded app.ico using WPF if not already present
$appIcoPath = Join-Path $root "app.ico"
if (-not (Test-Path $appIcoPath)) {
    Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
    $sizes = @(16, 24, 32, 48, 64, 128, 256)
    $entries = New-Object System.Collections.Generic.List[object]

    foreach ($sz in $sizes) {
        $visual = New-Object System.Windows.Media.DrawingVisual
        $dc = $visual.RenderOpen()
        $s = $sz / 64.0
        $bg = New-Object System.Windows.Media.LinearGradientBrush(
            [System.Windows.Media.Color]::FromRgb(37, 99, 235),
            [System.Windows.Media.Color]::FromRgb(14, 165, 233), 45)
        $dc.DrawRoundedRectangle($bg, $null, (New-Object System.Windows.Rect((4*$s), (4*$s), (56*$s), (56*$s))), (14*$s), (14*$s))
        $white = [System.Windows.Media.Brushes]::White
        $softWhite = New-Object System.Windows.Media.SolidColorBrush([System.Windows.Media.Color]::FromArgb(145, 255, 255, 255))
        $dc.DrawRoundedRectangle($white, $null, (New-Object System.Windows.Rect((16*$s), (16*$s), (13*$s), (13*$s))), (3.5*$s), (3.5*$s))
        $dc.DrawRoundedRectangle($white, $null, (New-Object System.Windows.Rect((35*$s), (16*$s), (13*$s), (13*$s))), (3.5*$s), (3.5*$s))
        $dc.DrawRoundedRectangle($white, $null, (New-Object System.Windows.Rect((16*$s), (35*$s), (13*$s), (13*$s))), (3.5*$s), (3.5*$s))
        $dc.DrawRoundedRectangle($softWhite, $null, (New-Object System.Windows.Rect((35*$s), (35*$s), (13*$s), (13*$s))), (3.5*$s), (3.5*$s))
        $dc.Close()

        $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($sz, $sz, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
        $rtb.Render($visual)
        $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
        $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
        $ms = New-Object System.IO.MemoryStream
        $enc.Save($ms)
        $entries.Add(@{ Size = $sz; Bytes = $ms.ToArray() })
        $ms.Dispose()
    }

    $fs = [System.IO.File]::Open($appIcoPath, [System.IO.FileMode]::Create)
    $bw = New-Object System.IO.BinaryWriter($fs)
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$entries.Count)
    $offset = 6 + 16 * $entries.Count
    foreach ($e in $entries) {
        $b = if ($e.Size -ge 256) { [byte]0 } else { [byte]$e.Size }
        $bw.Write($b); $bw.Write($b); $bw.Write([byte]0); $bw.Write([byte]0)
        $bw.Write([uint16]1); $bw.Write([uint16]32)
        $bw.Write([uint32]$e.Bytes.Length)
        $bw.Write([uint32]$offset)
        $offset += $e.Bytes.Length
    }
    foreach ($e in $entries) { $bw.Write($e.Bytes) }
    $bw.Dispose(); $fs.Dispose()
}

$outExe = Join-Path $root "PWA-Rename.exe"
$manifest = Join-Path $root "app.manifest"
$sources = @(
    (Join-Path $root "src\AssemblyInfo.cs"),
    (Join-Path $root "src\Models.cs"),
    (Join-Path $root "src\ShellLinkHelper.cs"),
    (Join-Path $root "src\IconHelper.cs"),
    (Join-Path $root "src\MsixHelper.cs"),
    (Join-Path $root "src\PwaService.cs"),
    (Join-Path $root "src\ThemeManager.cs"),
    (Join-Path $root "src\MainWindow.cs"),
    (Join-Path $root "src\App.cs")
)

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu",
    "/utf8output",
    "/out:$outExe",
    "/win32manifest:$manifest",
    "/win32icon:$appIcoPath",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\PresentationFramework.dll",
    "/r:$wpfDir\WindowsBase.dll",
    "/r:$fxDir\System.Xaml.dll",
    "/r:$fxDir\System.Drawing.dll",
    "/r:$fxDir\System.Web.Extensions.dll"
) + $sources

Write-Host "正在编译 PWA-Rename.exe ..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

$info = Get-Item $outExe
Write-Host ("编译成功: {0} ({1:N1} KB)" -f $info.FullName, ($info.Length / 1024.0))
