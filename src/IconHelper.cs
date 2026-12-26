using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PwaRename
{
    public static class IconHelper
    {
        private static readonly int[] StandardIconSizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        /// <summary>
        /// Loads an ImageSource from .ico, .png, .jpg, .jpeg, .bmp, .webp, .gif, .exe, or .dll.
        /// Loads into memory without locking the underlying file on disk.
        /// </summary>
        public static BitmapSource LoadBitmapFromFile(string filePath, int iconIndex = 0)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return null;

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".exe" || ext == ".dll")
            {
                return ExtractIconFromBinary(filePath, iconIndex);
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                if (bytes.Length == 0) return null;

                using (var ms = new MemoryStream(bytes))
                {
                    var decoder = BitmapDecoder.Create(
                        ms,
                        BitmapCreateOptions.PreservePixelFormat,
                        BitmapCacheOption.OnLoad);

                    if (decoder.Frames == null || decoder.Frames.Count == 0)
                        return null;

                    // For multi-frame .ico, pick the largest highest-bit-depth frame
                    BitmapFrame best = decoder.Frames[0];
                    foreach (var frame in decoder.Frames)
                    {
                        if (frame.PixelWidth > best.PixelWidth ||
                            (frame.PixelWidth == best.PixelWidth && frame.Format.BitsPerPixel > best.Format.BitsPerPixel))
                        {
                            best = frame;
                        }
                    }

                    // Convert to Pbgra32 for consistent rendering and freezing
                    var formatted = new FormatConvertedBitmap(best, PixelFormats.Bgra32, null, 0);
                    formatted.Freeze();
                    return formatted;
                }
            }
            catch
            {
                // Fallback via System.Drawing.Icon for unusual .ico formats
                if (ext == ".ico")
                {
                    try
                    {
                        using (var ico = new Icon(filePath, 256, 256))
                        {
                            var src = Imaging.CreateBitmapSourceFromHIcon(
                                ico.Handle,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            src.Freeze();
                            return src;
                        }
                    }
                    catch { }
                }
                return null;
            }
        }

        private static BitmapSource ExtractIconFromBinary(string binaryPath, int iconIndex)
        {
            IntPtr[] large = new IntPtr[1];
            try
            {
                uint count = ExtractIconEx(binaryPath, iconIndex, large, null, 1);
                if (count > 0 && large[0] != IntPtr.Zero)
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(
                        large[0],
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
            }
            catch { }
            finally
            {
                if (large[0] != IntPtr.Zero)
                    DestroyIcon(large[0]);
            }
            return null;
        }

        /// <summary>
        /// Renders a BitmapSource centered and aspect-fit inside a square targetSize x targetSize canvas,
        /// encoded as PNG bytes.
        /// </summary>
        public static byte[] RenderSquarePngBytes(BitmapSource source, int targetSize)
        {
            if (source == null) throw new ArgumentNullException("source");

            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);

            using (var dc = visual.RenderOpen())
            {
                double srcW = source.PixelWidth;
                double srcH = source.PixelHeight;
                if (srcW <= 0) srcW = targetSize;
                if (srcH <= 0) srcH = targetSize;

                double scale = Math.Min((double)targetSize / srcW, (double)targetSize / srcH);
                double drawW = srcW * scale;
                double drawH = srcH * scale;
                double offsetX = (targetSize - drawW) / 2.0;
                double offsetY = (targetSize - drawH) / 2.0;

                dc.DrawImage(source, new Rect(offsetX, offsetY, drawW, drawH));
            }

            var rtb = new RenderTargetBitmap(targetSize, targetSize, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using (var ms = new MemoryStream())
            {
                encoder.Save(ms);
                return ms.ToArray();
            }
        }

        /// <summary>
        /// Writes a modern multi-resolution Windows .ico file (PNG-compressed entries, 32-bit RGBA)
        /// from any loaded BitmapSource.
        /// </summary>
        public static void SaveAsMultiSizeIco(BitmapSource source, string outputIcoPath)
        {
            if (source == null) throw new ArgumentNullException("source");

            string dir = Path.GetDirectoryName(outputIcoPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var pngEntries = new List<KeyValuePair<int, byte[]>>();
            foreach (int size in StandardIconSizes)
            {
                pngEntries.Add(new KeyValuePair<int, byte[]>(size, RenderSquarePngBytes(source, size)));
            }

            using (var fs = new FileStream(outputIcoPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                // ICONDIR header (6 bytes)
                bw.Write((ushort)0); // Reserved
                bw.Write((ushort)1); // Type: 1 = ICO
                bw.Write((ushort)pngEntries.Count);

                int offset = 6 + (16 * pngEntries.Count);

                // ICONDIRENTRY list (16 bytes each)
                foreach (var entry in pngEntries)
                {
                    int size = entry.Key;
                    byte[] data = entry.Value;
                    bw.Write((byte)(size >= 256 ? 0 : size)); // Width (0 = 256)
                    bw.Write((byte)(size >= 256 ? 0 : size)); // Height (0 = 256)
                    bw.Write((byte)0);   // Color palette count
                    bw.Write((byte)0);   // Reserved
                    bw.Write((ushort)1); // Color planes
                    bw.Write((ushort)32);// Bits per pixel
                    bw.Write((uint)data.Length);
                    bw.Write((uint)offset);
                    offset += data.Length;
                }

                // Image data
                foreach (var entry in pngEntries)
                {
                    bw.Write(entry.Value);
                }
            }
        }

        /// <summary>
        /// Saves a square PNG of exact pixel size (used for updating Chromium Manifest Resources icons).
        /// </summary>
        public static void SaveSquarePng(BitmapSource source, int size, string outputPngPath)
        {
            byte[] bytes = RenderSquarePngBytes(source, size);
            File.WriteAllBytes(outputPngPath, bytes);
        }

        /// <summary>
        /// Exports an icon to .png or .ico cleanly, preserving original file fidelity when format matches.
        /// </summary>
        public static void ExportIconToFile(BitmapSource source, string originalFilePath, string outputPath)
        {
            if (string.IsNullOrEmpty(outputPath)) throw new ArgumentNullException("outputPath");

            string outExt = Path.GetExtension(outputPath).ToLowerInvariant();
            string srcExt = !string.IsNullOrEmpty(originalFilePath) && File.Exists(originalFilePath)
                ? Path.GetExtension(originalFilePath).ToLowerInvariant()
                : "";

            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            if (outExt == ".ico")
            {
                if (srcExt == ".ico" && !string.Equals(originalFilePath, outputPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(originalFilePath, outputPath, true);
                    return;
                }
                if (source == null) throw new InvalidOperationException("当前没有可保存的图标。");
                SaveAsMultiSizeIco(source, outputPath);
                return;
            }

            // Default: PNG export (lossless)
            if (outExt == ".png" && srcExt == ".png" && !string.Equals(originalFilePath, outputPath, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(originalFilePath, outputPath, true);
                return;
            }

            if (source == null) throw new InvalidOperationException("当前没有可保存的图标。");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using (var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                encoder.Save(fs);
            }
        }

        /// <summary>
        /// Creates a clean generated letter avatar when a PWA has no discoverable icon file.
        /// </summary>
        public static BitmapSource CreateFallbackIcon(string name, BrowserKind browser)
        {
            string letter = "?";
            if (!string.IsNullOrWhiteSpace(name))
                letter = name.Trim().Substring(0, 1).ToUpperInvariant();

            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var bgBrush = browser == BrowserKind.Edge
                    ? new LinearGradientBrush(
                        System.Windows.Media.Color.FromRgb(0, 120, 212),
                        System.Windows.Media.Color.FromRgb(16, 163, 189), 45)
                    : new LinearGradientBrush(
                        System.Windows.Media.Color.FromRgb(66, 133, 244),
                        System.Windows.Media.Color.FromRgb(52, 168, 83), 45);

                dc.DrawRoundedRectangle(bgBrush, null, new Rect(4, 4, 120, 120), 26, 26);

#pragma warning disable 0618
                var ft = new FormattedText(
                    letter,
                    System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    56,
                    System.Windows.Media.Brushes.White);
#pragma warning restore 0618

                dc.DrawText(ft, new System.Windows.Point((128 - ft.Width) / 2.0, (128 - ft.Height) / 2.0));
            }

            var rtb = new RenderTargetBitmap(128, 128, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }
    }
}
