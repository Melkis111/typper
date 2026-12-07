using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Typper
{
    internal sealed class OcrOutcome
    {
        public string Clean;
        public string Raw;
        public int Lines;
    }

    internal static class ScreenOcr
    {
        public static string[] Languages()
        {
            return OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToArray();
        }

        public static OcrOutcome Capture(Rectangle region, string lang)
        {
            Rectangle area = Clamp(region);
            using Bitmap shot = CaptureScreen(area);
            using Bitmap prepared = Prepare(shot);
            return Recognize(prepared, lang);
        }

        public static OcrOutcome FromFile(string path, string lang)
        {
            using Bitmap bmp = new Bitmap(path);
            using Bitmap prepared = Prepare(bmp);
            return Recognize(prepared, lang);
        }

        private static Rectangle Clamp(Rectangle region)
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            int left = Math.Max(region.Left, vs.Left);
            int top = Math.Max(region.Top, vs.Top);
            int right = Math.Min(region.Right, vs.Right);
            int bottom = Math.Min(region.Bottom, vs.Bottom);
            var result = Rectangle.FromLTRB(left, top, right, bottom);
            if (result.Width < 4 || result.Height < 4)
                throw new InvalidOperationException("область OCR пустая или вне экрана");
            return result;
        }

        private static Bitmap CaptureScreen(Rectangle region)
        {
            var bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }
            return bmp;
        }

        private static OcrOutcome Recognize(Bitmap bmp, string lang)
        {
            (string text, int lines) = RecognizeTextAsync(bmp, lang).GetAwaiter().GetResult();
            return new OcrOutcome
            {
                Raw = text,
                Clean = TextCleaner.Clean(text),
                Lines = lines,
            };
        }

        private static async Task<(string Text, int Lines)> RecognizeTextAsync(Bitmap bmp, string lang)
        {
            OcrEngine engine = CreateEngine(lang);

            using var memory = new MemoryStream();
            bmp.Save(memory, ImageFormat.Png);
            byte[] bytes = memory.ToArray();

            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            stream.Seek(0);

            BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
            using SoftwareBitmap software = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            OcrResult result = await engine.RecognizeAsync(software);

            var sb = new StringBuilder();
            int lines = 0;
            foreach (OcrLine line in result.Lines)
            {
                if (line.Text.Length == 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(line.Text);
                lines++;
            }
            return (sb.ToString(), lines);
        }

        private static OcrEngine CreateEngine(string lang)
        {
            OcrEngine engine = null;
            if (!string.IsNullOrEmpty(lang))
            {
                Windows.Globalization.Language language = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l =>
                    l.LanguageTag.Equals(lang, StringComparison.OrdinalIgnoreCase) ||
                    l.LanguageTag.StartsWith(lang + "-", StringComparison.OrdinalIgnoreCase));

                if (language != null && OcrEngine.IsLanguageSupported(language))
                    engine = OcrEngine.TryCreateFromLanguage(language);
            }

            engine ??= OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null)
                throw new InvalidOperationException("OCR недоступен: не установлен языковой пакет распознавания");
            return engine;
        }

        private static Bitmap Prepare(Bitmap source)
        {
            double scale = source.Width < 900 ? 3.0 : source.Width < 1600 ? 2.0 : 1.6;
            if (source.Width * scale > 4800) scale = 4800.0 / source.Width;
            if (scale < 1.0) scale = 1.0;

            int width = Math.Max(1, (int)Math.Round(source.Width * scale));
            int height = Math.Max(1, (int)Math.Round(source.Height * scale));

            using var scaled = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(scaled))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source, new Rectangle(0, 0, width, height));
            }

            BitmapData data = scaled.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            int stride = data.Stride;
            byte[] pixels = new byte[stride * height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            scaled.UnlockBits(data);

            byte[] luma = new byte[width * height];
            int[] histogram = new int[256];

            for (int y = 0; y < height; y++)
            {
                int row = y * stride;
                int index = y * width;
                for (int x = 0; x < width; x++)
                {
                    int p = row + x * 3;
                    int b = pixels[p];
                    int g = pixels[p + 1];
                    int r = pixels[p + 2];
                    int value = (r * 77 + g * 151 + b * 28) >> 8;
                    luma[index + x] = (byte)value;
                    histogram[value]++;
                }
            }

            int background = 0;
            for (int i = 1; i < 256; i++)
            {
                if (histogram[i] > histogram[background]) background = i;
            }

            int[] deviations = new int[256];
            int total = width * height;
            for (int i = 0; i < luma.Length; i++)
            {
                deviations[Math.Abs(luma[i] - background)]++;
            }

            int need = (int)(total * 0.995);
            int accumulated = 0;
            int maxDeviation = 0;
            for (int i = 0; i < 256; i++)
            {
                accumulated += deviations[i];
                if (accumulated >= need)
                {
                    maxDeviation = i;
                    break;
                }
            }

            int threshold = Math.Clamp((int)Math.Round(maxDeviation * 0.16), 10, 45);

            const int padX = 18;
            const int padY = 14;
            var output = new Bitmap(width + padX * 2, height + padY * 2, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(output))
            {
                g.Clear(Color.White);
            }

            BitmapData outData = output.LockBits(
                new Rectangle(0, 0, output.Width, output.Height),
                ImageLockMode.WriteOnly,
                PixelFormat.Format24bppRgb);
            int outStride = outData.Stride;
            byte[] outBytes = new byte[outStride * output.Height];
            for (int i = 0; i < outBytes.Length; i++) outBytes[i] = 255;

            for (int y = 0; y < height; y++)
            {
                int sourceRow = y * width;
                int targetRow = (y + padY) * outStride + padX * 3;
                for (int x = 0; x < width; x++)
                {
                    if (Math.Abs(luma[sourceRow + x] - background) > threshold)
                    {
                        int p = targetRow + x * 3;
                        outBytes[p] = 0;
                        outBytes[p + 1] = 0;
                        outBytes[p + 2] = 0;
                    }
                }
            }

            Marshal.Copy(outBytes, 0, outData.Scan0, outBytes.Length);
            output.UnlockBits(outData);
            return output;
        }
    }
}
