using System.IO.Compression;
using System.Security;
using System.Text;

namespace Progix.Tests.Partenaires;

/// <summary>Documents Word fabriqués par les tests, sur le modèle exact des deux documents de l'entreprise. Toutes les données sont inventées.</summary>
internal static class DocumentsFabriques
{
    private const string Espace = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"";

    /// <summary>Paragraphe coupé en plusieurs morceaux, comme Word le fait au fil des corrections. « \n » : retour à la ligne, « \t » : tabulation.</summary>
    public static string P(string texte)
    {
        var s = new StringBuilder("<w:p>");
        foreach (var morceau in texte.Chunk(7))
        {
            s.Append("<w:r>");
            var t = new StringBuilder();
            void Vider() { if (t.Length > 0) s.Append($"<w:t xml:space=\"preserve\">{SecurityElement.Escape(t.ToString())}</w:t>"); t.Clear(); }
            foreach (var c in morceau)
                if (c is '\n' or '\t') { Vider(); s.Append(c == '\n' ? "<w:br/>" : "<w:tab/>"); }
                else t.Append(c);
            Vider();
            s.Append("</w:r>");
        }
        return s.Append("</w:p>").ToString();
    }

    /// <summary>Tableau : une cellule par texte, « | » sépare ses paragraphes.</summary>
    public static string T(params string[][] lignes) => "<w:tbl><w:tblPr/>" + string.Concat(lignes.Select(l =>
        "<w:tr>" + string.Concat(l.Select(c => "<w:tc><w:tcPr/>" + string.Concat(c.Split('|').Select(P)) + "</w:tc>")) + "</w:tr>")) + "</w:tbl>";

    public static byte[] Docx(string corps, string partie = "word/document.xml", string prologue = "", params (string Nom, byte[] Contenu)[] autres) =>
        Zip([(partie, Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"UTF-8\"?>{prologue}<w:document {Espace}><w:body>{corps}<w:sectPr/></w:body></w:document>")), .. autres]);

    public static byte[] Zip(params (string Nom, byte[] Contenu)[] parties)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (nom, contenu) in parties)
            {
                using var f = zip.CreateEntry(nom, CompressionLevel.Optimal).Open();
                f.Write(contenu);
            }
        return ms.ToArray();
    }

    public static readonly string[][] PartenairesVides =
    [
        ["", "Adresse", "Tel", "Email"],
        ["|Bureau d’études techniques|", "|", "|", "|"],
        ["|Bureau de contrôle|", "|", "|", "|"],
        ["||Architecte|", "", "", ""],
        ["|Laboratoire|", "", "", ""],
    ];

    public static byte[] Fiche(string[][] valeurs, string[][]? partenaires = null, string titre = "\nCONSTRUCTION DE ") => Docx(
        P("") + P("FICHE DE RENSEIGNEMENT CLIENT") + P("") + P("Titre du Projet :") + P(titre) + P(" ") + P("Renseignements Administratifs :") + P("")
        + T([["Raison Sociale", "Adresse", "N° Registre de commerce", "N° ICE"], .. valeurs]) + P("") + P("Renseignements sur le projet :") + P("")
        + T(partenaires ?? PartenairesVides) + P(""));

    public const string Fournisseur = "La société EXEMPLE PRECONTRAINTE, sise à 1 rue des Essais Casablanca, RC : 99999 -Berrechid ICE : 009999999000099.";

    public const string Personne = "Mr SAMIR TESTAOUI-EXEMPLE  de nationalité Marocaine, né le 05-03-1980, à LYON FRANCE, demeurant à\u00a0RES IMAGINAIRE IMM 9 APPT Z99 CASA titulaire de CIN°ZZ123456.";

    public static readonly string[] Oeuvre =
    [
        "\t\tBUREAU D’ETUDES TECHNIQUES\u00a0: BET", "\t\tSTRUCTINVENT ", "\t\tTel: 06-00-00-00-01", "\t\tBUREAU DE CONTROLE : BCT", "\t\tCONTROLINVENT",
        "\t\tARCHITECTE\u00a0: ", "LINA MODELE( ATELIER FICTIF)", "Tel: 06-00-00-00-02", "LABORATOIRE\u00a0: ", "LABOFICTIF", "\t\tTel: 06-00-00-00-03",
    ];

    public static byte[] Contrat(string personne = Personne, string fournisseur = Fournisseur, string[]? oeuvre = null) => Docx(string.Concat(new[]
    {
        "CONTRAT", "Entre :", fournisseur, "Ci-après dénommée «\u00a0Le Fournisseur »", "D’une part ;", "Et :", personne, "Ci-après dénommée «\u00a0CLIENT. »      ", "D’autre part.\t",
        "Il a été convenu et arrête ce qui suit", "Le «\u00a0Fournisseur\u00a0» a pris connaissance que la maitrise d’œuvre du projet est composée de\u00a0:",
    }.Concat(oeuvre ?? Oeuvre).Concat(
    [
        "", "ARTICLE 1\u00a0: OBJET DU CONTRAT", "Les travaux s’inscrivent dans le cadre des planchers en post tension, du projet de\u00a0:",
        "      «\u00a0CONSTRUCTION D’UNE VILLA-VILLA  MODELE A  BOUSKOURA»", "ARTICLE  2\u00a0:  MISSIONS", "La mission confiée au Fournisseur consiste en\u00a0: Tel: 06-99-99-99-99",
    ]).Select(P)) + T(["Pour le « Client »||Signature", "Pour le « Fournisseur »||Signature"]));
}
