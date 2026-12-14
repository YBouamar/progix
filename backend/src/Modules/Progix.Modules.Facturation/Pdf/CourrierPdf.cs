using System.Globalization;
using MigraDoc.DocumentObjectModel;
using Progix.Modules.Facturation.Domain;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>Bordereaux de plans et attestation de conformité, d'après les modèles de l'entreprise.</summary>
public static class CourrierPdf
{
    private static readonly CultureInfo Fr = new("fr-FR");

    public static byte[] Generer(Courrier c, ParametresEntite e, string lienVerification)
    {
        var type = c.Type == TypesCourrier.Attestation ? "ATTESTATION" : c.Type == TypesCourrier.BordereauBct ? "BORDEREAU D'ENVOI" : "BORDEREAU DE DÉPÔT";
        var ch = Charte.Ouvrir(e, c.Annule ? $"{type} (ANNULÉ)" : type, c.Numero, $"Le {c.DateCourrier:dd/MM/yyyy}");
        var s = ch.S;
        var date = s.AddParagraph($"{c.Lieu}, le {c.DateCourrier:dd/MM/yyyy}"); date.Format.Alignment = ParagraphAlignment.Right; date.Format.Font.Size = 10;
        void Champ(string label, string? valeur)
        {
            if (string.IsNullOrWhiteSpace(valeur)) return;
            var x = s.AddParagraph(); x.Format.Font.Size = 10; x.Format.SpaceBefore = "0.35cm";
            x.AddFormattedText($"{label} : ", TextFormat.Bold); x.AddText(valeur);
        }
        void Titre(string texte)
        {
            ch.TitreCorps(texte, "0.6cm", "0.4cm");
        }
        if (c.Annule)
        {
            ch.Annulation($"COURRIER ANNULÉ : {c.MotifAnnulation}").Format.SpaceBefore = "0.2cm";
        }
        var reference = $"{c.Numero}{(c.Modification ? "   ·   MODIFICATION" : "")}{(c.AncienNumero is null ? "" : $"   ·   ancien numéro {c.AncienNumero}")}";

        if (c.Type == TypesCourrier.Attestation)
        {
            Titre("ATTESTATION DE CONFORMITÉ");
            Champ("N/Réf", reference);
            Champ("Objet", c.Objet);
            Champ("Entreprise de construction", c.Entreprise);
            var intro = s.AddParagraph($"Nous soussignés, {e.RaisonSociale}, attestons par la présente que les dalles suivantes :"); intro.Format.Font.Size = 10; intro.Format.SpaceBefore = "0.6cm"; intro.Format.Alignment = ParagraphAlignment.Justify;
            foreach (var l in c.Lignes)
            {
                var x = s.AddParagraph($"•  {l.Designation}{(l.Reference is null ? "" : $" ({l.Reference})")}."); x.Format.Font.Size = 10; x.Format.LeftIndent = "1cm"; x.Format.SpaceBefore = "0.12cm";
            }
            var corps = s.AddParagraph("ont été réalisées par notre procédé en post-tension. Les plans d'exécution ont reçu le visa favorable du Bureau de Contrôle Technique " + c.Bct
                + ". L'installation, la mise en tension et l'injection ont été réalisées par nos équipes conformément aux plans et selon les règles de l'art et normes en vigueur. "
                + "En ce sens, les dalles ne présentent aucun risque de ruine dans la limite de leur utilisation prévue aux plans d'exécution.");
            corps.Format.Font.Size = 10; corps.Format.SpaceBefore = "0.4cm"; corps.Format.Alignment = ParagraphAlignment.Justify;
            var fin = s.AddParagraph("Cette attestation est délivrée à l'intéressé pour servir et faire valoir ce que de droit."); fin.Format.Font.Size = 10; fin.Format.SpaceBefore = "0.4cm"; fin.Format.SpaceAfter = "0.3cm";
            ch.Signature(c.SignePar ?? "", c.SigneLe ?? c.CreatedAt, lienVerification, "cette attestation");
            ch.Cases("3cm", "Responsable étude : signature", "Responsable d'exécution : signature");
            return ch.Rendu();
        }

        var bct = c.Type == TypesCourrier.BordereauBct;
        Titre(bct ? "BORDEREAU D'ENVOI" : $"BORDEREAU DE DÉPÔT : {c.Numero}");
        if (bct || c.Modification || c.AncienNumero is not null) Champ("Réf", reference);
        if (bct) Champ("Bureau de contrôle", c.Bct);
        Champ("Bureau d'études", c.Bet);
        Champ("Objet", c.Objet);
        Champ("ETP", c.Entreprise);
        Champ("Projet", c.Ville);
        var p = s.AddParagraph("Nous vous prions de trouver ci-dessous :"); p.Format.Font.Size = 10; p.Format.SpaceBefore = "0.6cm"; p.Format.SpaceAfter = "0.2cm";

        var colonnes = bct ? new (double, string, bool)[] { (5.4, "Plan n°", false), (7.2, "Désignation", false), (2.0, "Nombre", true), (2.8, "Surface en m²", true) }
                           : [(6.0, "Plan n°", false), (9.0, "Désignation", false), (2.4, "Nombre", true)];
        var t = ch.Tableau(colonnes, true);
        foreach (var l in c.Lignes)
        {
            var cellules = new List<string> { l.NumeroPlan ?? "", l.Designation, l.Nombre.ToString() };
            if (bct) cellules.Add(l.Surface is null ? "" : l.Surface.Value.ToString("N2", Fr).Replace('\u202f', '\u00a0'));
            Charte.Ligne(t, [.. cellules]);
        }
        var bonne = s.AddParagraph("Nous vous en souhaitons une bonne réception."); bonne.Format.Font.Size = 10; bonne.Format.SpaceBefore = "0.6cm"; bonne.Format.SpaceAfter = "0.3cm";
        ch.Signature(c.SignePar ?? "", c.SigneLe ?? c.CreatedAt, lienVerification, "ce bordereau", "La Direction : cachet et signature");
        ch.Cases("3cm", "Reçu par : nom, date et signature");
        return ch.Rendu();
    }
}
