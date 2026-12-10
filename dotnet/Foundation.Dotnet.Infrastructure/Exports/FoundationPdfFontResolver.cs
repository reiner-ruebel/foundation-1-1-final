using System.Reflection;
using PdfSharp.Fonts;

namespace Foundation.Dotnet.Infrastructure.Exports;

public static class FoundationPdfExportRuntime
{
    public static void EnsureInitialized() => FoundationPdfFontResolver.EnsureInitialized();
}

internal sealed class FoundationPdfFontResolver : IFontResolver
{
    private const string RegularFace = "Foundation.NotoSans.Regular";
    private const string BoldFace = "Foundation.NotoSans.Bold";
    private const string RegularResource = "Foundation.Dotnet.Infrastructure.Exports.Fonts.NotoSans-Regular.ttf";
    private const string BoldResource = "Foundation.Dotnet.Infrastructure.Exports.Fonts.NotoSans-Bold.ttf";
    private static readonly object InitializationLock = new();
    private static readonly Lazy<byte[]> RegularBytes = new(() => ReadResource(RegularResource), true);
    private static readonly Lazy<byte[]> BoldBytes = new(() => ReadResource(BoldResource), true);
    private static bool initialized;

    public static void EnsureInitialized()
    {
        if (initialized)
        {
            return;
        }

        lock (InitializationLock)
        {
            if (initialized)
            {
                return;
            }

            if (GlobalFontSettings.FontResolver is null)
            {
                GlobalFontSettings.FontResolver = new FoundationPdfFontResolver();
            }
            else if (GlobalFontSettings.FontResolver is not FoundationPdfFontResolver)
            {
                throw new InvalidOperationException(
                    "PDFsharp already has a different global font resolver. Register Foundation exports before creating PDF fonts.");
            }

            initialized = true;
        }
    }

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
        new(
            isBold ? BoldFace : RegularFace,
            mustSimulateBold: false,
            mustSimulateItalic: isItalic);

    public byte[]? GetFont(string faceName) => faceName switch
    {
        RegularFace => RegularBytes.Value,
        BoldFace => BoldBytes.Value,
        _ => RegularBytes.Value
    };

    private static byte[] ReadResource(string resourceName)
    {
        using var stream = typeof(FoundationPdfFontResolver).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded PDF font resource '{resourceName}' was not found.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
