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
        public static Bitmap Load(string path, out bool hasAlpha)
        {
            hasAlpha = false;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".webp")
            {
                var bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                using (var temp = Image.FromStream(ms))
                {
                    hasAlpha = ext == ".png";
                    return new Bitmap(temp);
                }
            }

            hasAlpha = true;
            return LoadWithWic(path);
        }

        private static Bitmap LoadWithWic(string path)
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

                    var source = decoder.Frames[0];
                    if (source.PixelWidth <= 0 || source.PixelHeight <= 0 ||
                        source.PixelWidth > 16384 || source.PixelHeight > 16384)
                    {
                        throw new InvalidDataException("Image dimensions are invalid.");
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
