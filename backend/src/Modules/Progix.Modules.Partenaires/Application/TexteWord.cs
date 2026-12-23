using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Progix.Modules.Partenaires.Application;

/// <summary>Document Word refusé à la lecture, avec un message prêt à afficher.</summary>
public class DocumentWordException(string message) : Exception(message);

/// <summary>Bloc de texte d'un document Word : un paragraphe, ou un tableau (lignes de cellules, chaque cellule en paragraphes).</summary>
public sealed record BlocWord(string? Texte, IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>>? Tableau);

/// <summary>
/// Texte d'un document Word (.docx), lu avec méfiance : seule la partie principale est ouverte, dans des limites de taille, de nombre et de
/// profondeur mesurées pendant la lecture. Aucune entité XML, aucune macro, aucun lien ni aucune autre partie n'est lu. Rien n'est écrit.
/// </summary>
public static class TexteWord
{
    public const int TailleMax = 5 * 1024 * 1024;
    private const int EntreesMax = 500;
    private const int DecompresseMax = 20 * 1024 * 1024;
    private const int ProfondeurMax = 100;
    private const string Illisible = "Le fichier n'a pas pu être lu : vérifiez qu'il s'agit d'un document Word (.docx).";
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    public static IReadOnlyList<BlocWord> Lire(byte[] contenu)
    {
        if (contenu.Length == 0) throw new DocumentWordException("Le fichier est vide.");
        if (contenu.Length > TailleMax) throw new DocumentWordException("Le fichier dépasse 5 Mo.");
        // Ancien format binaire, ou document protégé par un mot de passe.
        if (contenu.AsSpan().StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }))
            throw new DocumentWordException("Ce document est à l'ancien format .doc, ou protégé par un mot de passe : enregistrez-le au format Word (.docx), sans protection.");
        try
        {
            using var zip = new ZipArchive(new MemoryStream(contenu, writable: false), ZipArchiveMode.Read);
            if (zip.Entries.Count > EntreesMax) throw new DocumentWordException("Ce document contient trop d'éléments pour être lu.");
            // La taille annoncée peut mentir : elle écarte les archives piégées déclarées, la lecture bornée écarte les autres.
            if (zip.Entries.Sum(e => Math.Max(0, e.Length)) > 5L * DecompresseMax) throw new DocumentWordException("Ce document est trop volumineux une fois décompressé.");
            var principale = zip.GetEntry("word/document.xml") ?? zip.GetEntry(CheminPrincipal(zip)) ?? throw new DocumentWordException(Illisible);
            var corps = Xml(principale).Root?.Element(W + "body") ?? throw new DocumentWordException(Illisible);
            var blocs = new List<BlocWord>();
            Parcourir(corps, blocs);
            return blocs;
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or IOException or NotSupportedException or ArgumentException) { throw new DocumentWordException(Illisible); }
    }

    /// <summary>Certains logiciels nomment autrement la partie principale : son nom est alors dans les relations du paquet.</summary>
    private static string CheminPrincipal(ZipArchive zip) => zip.GetEntry("_rels/.rels") is not { } rels ? "" :
        Xml(rels).Root?.Elements().FirstOrDefault(r => ((string?)r.Attribute("Type"))?.EndsWith("/officeDocument", StringComparison.Ordinal) == true && (string?)r.Attribute("TargetMode") != "External")
            ?.Attribute("Target")?.Value.TrimStart('/') ?? "";

    private static XDocument Xml(ZipArchiveEntry entree)
    {
        using var clair = new MemoryStream();
        using (var flux = entree.Open())
        {
            var tampon = new byte[81920];
            for (int lu; (lu = flux.Read(tampon)) > 0;)
            {
                if (clair.Length + lu > DecompresseMax) throw new DocumentWordException("Ce document est trop volumineux une fois décompressé.");
                clair.Write(tampon, 0, lu);
            }
        }
        var reglages = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 1024 };
        // Première lecture pour la profondeur : un document imbriqué à l'excès ferait déborder la pile.
        clair.Position = 0;
        using (var lecteur = XmlReader.Create(clair, reglages))
            while (lecteur.Read())
                if (lecteur.Depth > ProfondeurMax) throw new DocumentWordException("La structure de ce document est trop imbriquée pour être lue.");
        clair.Position = 0;
        using var second = XmlReader.Create(clair, reglages);
        return XDocument.Load(second);
    }

    /// <summary>Paragraphes et tableaux dans l'ordre du document, contrôles de contenu et révisions acceptées compris.</summary>
    private static void Parcourir(XElement parent, List<BlocWord> blocs)
    {
        foreach (var e in parent.Elements())
        {
            if (e.Name == W + "p") blocs.Add(new BlocWord(Texte(e), null));
            else if (e.Name == W + "tbl") blocs.Add(new BlocWord(null, Lignes(e)));
            else if (e.Name == W + "sdt" || e.Name == W + "sdtContent" || e.Name == W + "ins" || e.Name == W + "customXml" || e.Name == W + "smartTag") Parcourir(e, blocs);
        }
    }

    private static List<IReadOnlyList<IReadOnlyList<string>>> Lignes(XElement tableau)
    {
        var lignes = new List<IReadOnlyList<IReadOnlyList<string>>>();
        foreach (var tr in Enfants(tableau, W + "tr"))
        {
            var cellules = new List<IReadOnlyList<string>>();
            foreach (var tc in Enfants(tr, W + "tc"))
            {
                cellules.Add(tc.Descendants(W + "p").Where(p => !p.Ancestors().TakeWhile(a => a != tc).Any(a => a.Name == Mc + "Fallback")).Select(Texte).ToList());
                // Une cellule fusionnée garde les colonnes suivantes à leur place.
                var fusion = (int.TryParse((string?)tc.Element(W + "tcPr")?.Element(W + "gridSpan")?.Attribute(W + "val"), out var n) ? n : 1) - 1;
                for (var i = 0; i < Math.Min(fusion, 20); i++) cellules.Add([]);
            }
            lignes.Add(cellules);
        }
        return lignes;
    }

    /// <summary>Lignes ou cellules directes, même enveloppées dans un contrôle de contenu, sans entrer dans un tableau imbriqué.</summary>
    private static IEnumerable<XElement> Enfants(XElement parent, XName nom) => parent.Elements().SelectMany(e =>
        e.Name == nom ? [e] : e.Name == W + "sdt" || e.Name == W + "sdtContent" || e.Name == W + "customXml" ? Enfants(e, nom) : []);

    private static string Texte(XElement p)
    {
        var s = new System.Text.StringBuilder();
        Ecrire(p, s);
        return s.ToString();
    }

    private static void Ecrire(XElement parent, System.Text.StringBuilder s)
    {
        foreach (var e in parent.Elements())
        {
            if (e.Name == W + "t") s.Append(e.Value);
            else if (e.Name == W + "tab" && parent.Name == W + "r") s.Append('\t');
            else if (e.Name == W + "br" || e.Name == W + "cr") s.Append('\n');
            else if (e.Name == W + "noBreakHyphen") s.Append('-');
            // Texte supprimé en suivi des modifications, et second rendu d'une zone de texte : ignorés.
            else if (e.Name != W + "del" && e.Name != W + "moveFrom" && e.Name != Mc + "Fallback" && e.HasElements)
            {
                Ecrire(e, s);
                if (e.Name == W + "p") s.Append('\n');
            }
        }
    }
}
