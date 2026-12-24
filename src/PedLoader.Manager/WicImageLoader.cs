using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PedLoader.Manager
{
    /// <summary>
    /// Decodes standard images (.png, .jpg, .jpeg, .bmp) and .webp via .NET Framework 4.8's
    /// built-in WIC wrapper (PresentationCore) with zero hand-rolled COM vtables and zero
    /// external packages.
    /// </summary>
    internal static class WicImageLoader
    {
        private const long MaxFileBytes = 50L * 1024 * 1024;
        private const int MaxDimension = 8192;
        private const long MaxPixels = 64L * 1000 * 1000;
        private const int ExifOrientationId = 0x0112;

        public static Bitmap Load(string path, out bool hasAlpha, int maxSide = 0)
        {
            hasAlpha = false;
            var info = new FileInfo(path);
            if (info.Length <= 0) throw new InvalidDataException("Image file is empty.");
            if (info.Length > MaxFileBytes) throw new InvalidDataException("Image file is too large (max 50 MB).");

            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".webp")
            {
                var bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                using (var temp = Image.FromStream(ms))
                {
                    ValidateDimensions(temp.Width, temp.Height);
                    hasAlpha = ext == ".png";
                    var bmp = new Bitmap(temp);
                    ApplyExifOrientation(temp, bmp);
                    return bmp;
                }
            }

            hasAlpha = true;
            return LoadWithWic(path, maxSide);
        }

        private static void ValidateDimensions(int width, int height)
        {
            if (width <= 0 || height <= 0 ||
                width > MaxDimension || height > MaxDimension ||
                (long)width * height > MaxPixels)
            {
                throw new InvalidDataException("Image dimensions are invalid or too large (max 8192px / 64 MP).");
            }
        }

        private static void ApplyExifOrientation(Image source, Bitmap target)
        {
            try
            {
                var prop = Array.Find(source.PropertyItems, p => p.Id == ExifOrientationId);
                if (prop == null || prop.Value == null || prop.Value.Length < 2) return;
                int orientation = BitConverter.ToUInt16(prop.Value, 0);
                switch (orientation)
                {
                    case 2: target.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                    case 3: target.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 4: target.RotateFlip(RotateFlipType.Rotate180FlipX); break;
                    case 5: target.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                    case 6: target.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                    case 7: target.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                    case 8: target.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
            }
            catch
            {
                // Ignore malformed EXIF metadata.
            }
        }

        private static Bitmap LoadWithWic(string path, int maxSide)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                {
                    var decoder = BitmapDecoder.Create(
                        ms,
                        BitmapCreateOptions.PreservePixelFormat,
                        BitmapCacheOption.OnLoad);

                    if (decoder.Frames.Count == 0)
                        throw new InvalidDataException("Image contains no frames.");

                    BitmapSource source = decoder.Frames[0];
                    ValidateDimensions(source.PixelWidth, source.PixelHeight);

                    if (maxSide > 0)
                    {
                        int longest = Math.Max(source.PixelWidth, source.PixelHeight);
                        if (longest > maxSide)
                        {
                            double scale = (double)maxSide / longest;
                            var transformed = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                            transformed.Freeze();
                            source = transformed;
                        }
                    }

                    var converted = new FormatConvertedBitmap();
                    converted.BeginInit();
                    converted.Source = source;
                    converted.DestinationFormat = PixelFormats.Pbgra32;
                    converted.EndInit();
                    converted.Freeze();

                    int w = converted.PixelWidth;
                    int h = converted.PixelHeight;
                    int stride = w * 4;
                    var pixels = new byte[stride * h];
                    converted.CopyPixels(pixels, stride, 0);

                    var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly,
                        System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    try
                    {
                        for (int y = 0; y < h; y++)
                        {
                            Marshal.Copy(pixels, y * stride, IntPtr.Add(data.Scan0, y * data.Stride), stride);
                        }
                    }
                    finally
                    {
                        bmp.UnlockBits(data);
                    }

                    return bmp;
                }
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is FileFormatException || ex is COMException)
            {
                throw new NotSupportedException(
                    "Could not decode .webp image. Install the Microsoft WebP Image Extension from the Microsoft Store or use .png/.jpg.", ex);
            }
        }
    }
}
