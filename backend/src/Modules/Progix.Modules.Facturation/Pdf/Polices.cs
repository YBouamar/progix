using System.Reflection;
using PdfSharp.Fonts;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>
/// Polices embarquées (IBM Plex Sans et IBM Plex Mono, licence SIL OFL 1.1, voir Polices/LICENCE-IBM-Plex.txt) : le conteneur de l'API
/// n'a aucune police système. Les graisses fines et demi-grasses sont des familles à part, MigraDoc ne connaissant que gras et italique.
/// </summary>
public sealed class Polices : IFontResolver
{
    public const string Famille = "IBM Plex Sans";
    public const string Fine = "IBM Plex Sans Light";
    public const string DemiGras = "IBM Plex Sans SemiBold";
    public const string Chasse = "IBM Plex Mono";
    private static readonly object Verrou = new();

    public static void Installer()
    {
        lock (Verrou) { if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new Polices(); }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) => familyName switch
    {
        Fine => new("IBMPlexSans-Light"),
        DemiGras => new("IBMPlexSans-SemiBold"),
        Chasse => new("IBMPlexMono-Medium"),
        // Toute autre famille (styles par défaut de MigraDoc) retombe sur IBM Plex Sans.
        _ => new($"IBMPlexSans-{(bold, italic) switch { (true, true) => "BoldItalic", (true, false) => "Bold", (false, true) => "Italic", _ => "Regular" }}"),
    };

    public byte[]? GetFont(string faceName)
    {
        var asm = Assembly.GetExecutingAssembly();
        var nom = asm.GetManifestResourceNames().First(n => n.EndsWith($".{faceName}.ttf", StringComparison.Ordinal));
        using var flux = asm.GetManifestResourceStream(nom)!;
        using var ms = new MemoryStream();
        flux.CopyTo(ms);
        return ms.ToArray();
    }
}
