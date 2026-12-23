using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

internal struct VendorOcrWord
{
    public readonly string Text;
    public readonly Rectangle Bounds;

    public VendorOcrWord(string text, Rectangle bounds)
    {
        Text = text;
        Bounds = bounds;
    }
}

internal sealed class VendorOcrLine
{
    public readonly string Text;
    public readonly Rectangle Bounds;
    public readonly VendorOcrWord[] Words;

    public VendorOcrLine(string text, Rectangle bounds, VendorOcrWord[] words)
    {
        Text = text;
        Bounds = bounds;
        Words = words;
    }
}

internal static class VendorOcr
{
    // The desktop runtime projects IAsyncOperation at runtime, while the inbox
    // WinMD files declare it in a separate assembly from the extension method.
    private static readonly MethodInfo AsTask = typeof(System.WindowsRuntimeSystemExtensions).GetMethods()
        .Single(method => method.Name == "AsTask" && method.IsGenericMethodDefinition &&
            method.GetParameters().Length == 1 &&
            method.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1");

    public static async Task<VendorOcrLine[]> ReadAsync(Bitmap image)
    {
        if (image == null)
            throw new ArgumentNullException("image");

        try
        {
            return await RecognizeAsync(image).ConfigureAwait(false);
        }
        catch (COMException error)
        {
            throw Unavailable(error);
        }
        catch (TypeLoadException error)
        {
            throw Unavailable(error);
        }
        catch (FileNotFoundException error)
        {
            throw Unavailable(error);
        }
        catch (UnauthorizedAccessException error)
        {
            throw Unavailable(error);
        }
        catch (PlatformNotSupportedException error)
        {
            throw Unavailable(error);
        }
        catch (TargetInvocationException error)
        {
            throw Unavailable(error.InnerException ?? error);
        }
    }

    private static InvalidOperationException Unavailable(Exception error)
    {
        return new InvalidOperationException("Windows text recognition is unavailable on this system.", error);
    }

    private static async Task<VendorOcrLine[]> RecognizeAsync(Bitmap image)
    {
        OcrEngine engine = OcrEngine.TryCreateFromLanguage(new Language("en-US"));
        if (engine == null)
            throw new InvalidOperationException("Windows text recognition requires an installed English OCR language pack.");

        int maximumDimension = (int)OcrEngine.MaxImageDimension;
        if (maximumDimension <= 0)
            throw new InvalidOperationException("Windows text recognition reported an invalid image size limit.");

        double scale = Math.Min(1.0, (double)maximumDimension / Math.Max(image.Width, image.Height));
        int targetWidth = Math.Max(1, (int)(image.Width * scale));
        int targetHeight = Math.Max(1, (int)(image.Height * scale));

        using (var encoded = new MemoryStream())
        {
            if (targetWidth == image.Width && targetHeight == image.Height)
                image.Save(encoded, ImageFormat.Png);
            else
            {
                using (var resized = new Bitmap(image, targetWidth, targetHeight))
                    resized.Save(encoded, ImageFormat.Png);
            }

            using (var stream = new InMemoryRandomAccessStream())
            {
                using (var writer = new DataWriter(stream))
                {
                    writer.WriteBytes(encoded.ToArray());
                    await WaitFor<uint>(writer.StoreAsync()).ConfigureAwait(false);
                    writer.DetachStream();
                }
                stream.Seek(0);
                var decoder = await WaitFor<BitmapDecoder>(BitmapDecoder.CreateAsync(stream)).ConfigureAwait(false);
                using (var bitmap = await WaitFor<SoftwareBitmap>(
                    decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore)).ConfigureAwait(false))
                {
                    var result = await WaitFor<OcrResult>(engine.RecognizeAsync(bitmap)).ConfigureAwait(false);
                    if (result == null)
                        throw new InvalidOperationException("Windows text recognition returned no result.");

                    return ReadLines(result, (double)image.Width / targetWidth, (double)image.Height / targetHeight);
                }
            }
        }
    }

    private static Task<T> WaitFor<T>(object operation)
    {
        return (Task<T>)AsTask.MakeGenericMethod(typeof(T)).Invoke(null, new[] { operation });
    }

    private static VendorOcrLine[] ReadLines(OcrResult result, double xScale, double yScale)
    {
        var lines = new List<VendorOcrLine>();
        foreach (OcrLine line in result.Lines)
        {
            Rectangle bounds = Rectangle.Empty;
            var words = new List<VendorOcrWord>();
            foreach (OcrWord word in line.Words)
            {
                var wordBounds = word.BoundingRect;
                var box = Rectangle.FromLTRB(
                    (int)Math.Floor(wordBounds.Left * xScale),
                    (int)Math.Floor(wordBounds.Top * yScale),
                    (int)Math.Ceiling(wordBounds.Right * xScale),
                    (int)Math.Ceiling(wordBounds.Bottom * yScale));
                bounds = bounds.IsEmpty ? box : Rectangle.Union(bounds, box);
                words.Add(new VendorOcrWord(word.Text, box));
            }
            if (!bounds.IsEmpty && !string.IsNullOrWhiteSpace(line.Text))
                lines.Add(new VendorOcrLine(line.Text, bounds, words.ToArray()));
        }
        return lines.ToArray();
    }
}
