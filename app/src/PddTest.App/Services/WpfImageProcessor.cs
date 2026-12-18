using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PddTest.Core.Common;
using PddTest.Core.Media;

namespace PddTest.App.Services
{
    /// <summary>
    /// Thumbnails with WPF imaging: the image is decoded at a reduced width (DecodePixelWidth) so large photos
    /// are never held in memory at full size. Transparent images are flattened onto white.
    /// </summary>
    public sealed class WpfImageProcessor : IImageProcessor
    {
        private readonly ILog _log;
        private readonly Lazy<bool> _webp;

        public WpfImageProcessor(ILog log)
        {
            _log = log;
            _webp = new Lazy<bool>(DetectWebp);
        }

        public bool CanDecodeWebp => _webp.Value;

        public (int width, int height)? CreateThumbnail(string imagePath, string thumbPath, int maxWidth)
        {
            try
            {
                int w, h;
                using (var fs = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    w = decoder.Frames[0].PixelWidth;
                    h = decoder.Frames[0].PixelHeight;
                }
                if (w <= 0 || h <= 0) return null;

                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(imagePath, UriKind.Absolute);
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (w > maxWidth) bi.DecodePixelWidth = maxWidth;
                bi.EndInit();
                bi.Freeze();

                var flat = FlattenOnWhite(bi);
                var enc = new JpegBitmapEncoder { QualityLevel = 82 };
                enc.Frames.Add(BitmapFrame.Create(flat));
                var tmp = thumbPath + ".tmp";
                using (var outFs = File.Create(tmp)) enc.Save(outFs);
                if (File.Exists(thumbPath)) File.Delete(thumbPath);
                File.Move(tmp, thumbPath);
                return (w, h);
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is FileFormatException || ex is IOException || ex is ArgumentException
                                       || ex is InvalidOperationException || ex is UnauthorizedAccessException || ex is System.Runtime.InteropServices.COMException)
            {
                _log.Warn("Image could not be decoded: " + ex.GetType().Name);
                return null;
            }
        }

        private static BitmapSource FlattenOnWhite(BitmapSource src)
        {
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            for (int i = 0; i < px.Length; i += 4)
            {
                int a = px[i + 3];
                if (a == 255) continue;
                px[i] = (byte)((px[i] * a + 255 * (255 - a)) / 255);
                px[i + 1] = (byte)((px[i + 1] * a + 255 * (255 - a)) / 255);
                px[i + 2] = (byte)((px[i + 2] * a + 255 * (255 - a)) / 255);
                px[i + 3] = 255;
            }
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
            result.Freeze();
            return result;
        }

        /// <summary>The WebP WIC codec (Windows "Webp Image Extensions") registers this decoder CLSID.</summary>
        private static bool DetectWebp()
        {
            try
            {
                using var k = Registry.ClassesRoot.OpenSubKey(@"CLSID\{7693E886-51C9-4070-8419-9F70738EC8FA}");
                return k != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Loads an image for display, decoded at most at <paramref name="maxWidth"/> pixels wide.</summary>
        public static BitmapImage? LoadForDisplay(string path, int maxWidth)
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.UriSource = new Uri(path, UriKind.Absolute);
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (maxWidth > 0) bi.DecodePixelWidth = maxWidth;
                bi.EndInit();
                bi.Freeze();
                // Do not upscale small images.
                if (maxWidth > 0 && bi.PixelWidth >= maxWidth)
                {
                    using var fs = File.OpenRead(path);
                    var d = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (d.Frames[0].PixelWidth < maxWidth) return LoadForDisplay(path, 0);
                }
                return bi;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
