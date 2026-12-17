using System.Runtime.InteropServices;

namespace RuneshapeLens;

// Windows may have no English OCR language pack. Read the English model from
// the executable so a scan never needs a download or a machine-wide install.
internal static class BundledOcr
{
    private const string Library = "libtesseract55.dll";
    private const string Model = "eng.traineddata";
    private static readonly Lazy<byte[]> English = new(() =>
    {
        using var stream = typeof(BundledOcr).Assembly.GetManifestResourceStream(Model)
            ?? throw new InvalidDataException("This build is missing the English reader.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        return bytes;
    });

    internal static bool Available => typeof(BundledOcr).Assembly.GetManifestResourceInfo(Model) != null;

    internal static string Read(Bitmap image)
    {
        var model = English.Value;
        var pixels = Panel.Pixels(image);
        var gray = new byte[image.Width * image.Height];
        for (int i = 0; i < gray.Length; i++) gray[i] = pixels[4 * i + 1];

        var engine = TessBaseAPICreate();
        if (engine == 0) throw new InvalidOperationException("The built-in text reader could not start.");
        try
        {
            const int lstmOnly = 1, singleBlock = 6;
            if (TessBaseAPIInit5(engine, model, model.Length, "eng", lstmOnly, 0, 0, 0, 0, 0, 0) != 0)
                throw new InvalidDataException("The built-in English model could not load.");
            TessBaseAPISetPageSegMode(engine, singleBlock);
            TessBaseAPISetImage(engine, gray, image.Width, image.Height, 1, image.Width);
            var result = TessBaseAPIGetTsvText(engine, 0);
            if (result == 0) return "";
            try { return Marshal.PtrToStringUTF8(result) ?? ""; }
            finally { TessDeleteText(result); }
        }
        finally { TessBaseAPIDelete(engine); }
    }

    [DllImport(Library)] private static extern nint TessBaseAPICreate();
    [DllImport(Library)] private static extern int TessBaseAPIInit5(nint engine, byte[] model, int length,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string language, int mode, nint configs, int configCount,
        nint names, nint values, nuint variableCount, int debug);
    [DllImport(Library)] private static extern void TessBaseAPISetPageSegMode(nint engine, int mode);
    [DllImport(Library)] private static extern void TessBaseAPISetImage(nint engine, byte[] gray, int width, int height,
        int bytesPerPixel, int bytesPerLine);
    [DllImport(Library)] private static extern nint TessBaseAPIGetTsvText(nint engine, int page);
    [DllImport(Library)] private static extern void TessDeleteText(nint text);
    [DllImport(Library)] private static extern void TessBaseAPIDelete(nint engine);
}
