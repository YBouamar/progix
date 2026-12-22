using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>Mise en page commune des fiches de chantier : en-tête de l'entité, repères du chantier, tableau de la fiche, synthèse et signatures.</summary>
public static class FichePdf
{
    public static byte[] Generer(FicheChantier f, ProjetResume p, string client, ParametresEntite e, SignatureFiche signature, string lienVerification)
    {
        var ch = Charte.Ouvrir(e, "FICHE DE CHANTIER", f.Reference, f.FaitLe is null ? null : $"Le {HeureMaroc.Locale(f.FaitLe.Value):dd/MM/yyyy}");
        var s = ch.S;
        var trait = Charte.Filet;
        ch.TitreCorps(f.Titre, "0cm", "0.3cm");

        // Repères : deux colonnes de « libellé : valeur ».
        var reperes = new List<KeyValuePair<string, string>>
        {
            new("Client", client), new("Chantier", p.Libelle), new("Projet", p.Code), new("Dalle", f.Reference),
            new("Réalisée par", f.FaitPar ?? ""), new("Date", f.FaitLe is null ? "" : HeureMaroc.Locale(f.FaitLe.Value).ToString("dd/MM/yyyy")),
        };
        reperes.AddRange(f.Entete);
        var r = s.AddTable(); r.Borders.Width = 0.75; r.Borders.Color = trait; r.LeftPadding = 7; r.RightPadding = 7; r.Rows.LeftIndent = 0;
        var demi = (Charte.Largeur / 2).ToString(CultureInfo.InvariantCulture);
        r.AddColumn($"{demi}cm"); r.AddColumn($"{demi}cm");
        var utiles = reperes.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToList();
        for (var i = 0; i < utiles.Count; i += 2)
        {
            var row = r.AddRow(); row.TopPadding = 4; row.BottomPadding = 4;
            for (var j = 0; j < 2 && i + j < utiles.Count; j++)
            {
                var x = row.Cells[j].AddParagraph(); x.AddFormattedText($"{utiles[i + j].Key} : ", new Font { Color = Charte.GrisDoux }); x.AddFormattedText(utiles[i + j].Value, new Font(Polices.DemiGras));
            }
        }
        s.AddParagraph().Format.SpaceAfter = "0.25cm";

        // Tableau : la première colonne prend la place restante quand elle porte un libellé long.
        var n = f.Colonnes.Count;
        var large = f.Type == "auto-controle";
        var t = s.AddTable(); t.Borders.Width = 0.75; t.Borders.Color = trait; t.LeftPadding = 4; t.RightPadding = 4; t.Rows.LeftIndent = 0;
        double[] largeurs = large ? [7.2, 1.1, 1.1, 1.1, Charte.Largeur - 10.5] : Enumerable.Repeat(Charte.Largeur / n, n).ToArray();
        for (var i = 0; i < n; i++) t.AddColumn($"{largeurs[i].ToString(CultureInfo.InvariantCulture)}cm").Format.Alignment = large && i is 0 or 4 ? ParagraphAlignment.Left : ParagraphAlignment.Center;
        var h = t.AddRow(); h.HeadingFormat = true; h.Shading.Color = ch.Clair; h.TopPadding = 5; h.BottomPadding = 5; h.VerticalAlignment = VerticalAlignment.Center;
        // Un tableau très large passe dans une police plus petite.
        if (n > 9) t.Format.Font.Size = 8;
        for (var i = 0; i < n; i++) { var x = h.Cells[i].AddParagraph(f.Colonnes[i]); x.Format.Font.Color = ch.Fonce; x.Format.Font.Name = Polices.DemiGras; x.Format.Font.Size = n > 9 ? 7.5 : 8.5; }
        foreach (var ligne in f.Lignes)
        {
            var row = t.AddRow(); row.TopPadding = 4; row.BottomPadding = 4;
            if (ligne.Count == 1)
            {
                // Titre de section sur toute la largeur.
                row.Cells[0].MergeRight = n - 1; row.Shading.Color = ch.Clair;
                var x = row.Cells[0].AddParagraph(ligne[0]); x.Format.Font.Name = Polices.DemiGras; x.Format.Alignment = ParagraphAlignment.Left; x.Format.Font.Color = ch.Fonce;
                continue;
            }
            for (var i = 0; i < Math.Min(n, ligne.Count); i++)
            {
                var x = row.Cells[i].AddParagraph(ligne[i]);
                if (ligne[i] is "X" or "Non") x.Format.Font.Bold = true;
            }
        }
        if (f.Lignes.Count == 0) { var vide = t.AddRow(); vide.Cells[0].MergeRight = n - 1; vide.Cells[0].AddParagraph("Aucune ligne saisie."); }

        if (f.Synthese.Any(x => !string.IsNullOrWhiteSpace(x.Value)))
        {
            var bloc = ch.BlocFond("Synthèse");
            foreach (var x in f.Synthese.Where(x => !string.IsNullOrWhiteSpace(x.Value))) Charte.Mention(bloc.AddParagraph(), x.Key, x.Value);
        }
        if (!string.IsNullOrWhiteSpace(f.Remarque))
        {
            var rem = s.AddParagraph(); rem.Format.SpaceBefore = "0.25cm"; rem.AddFormattedText("Remarque : ", TextFormat.Bold); rem.AddText(f.Remarque);
        }

        ch.Signature(signature.SignePar, signature.SigneLe, lienVerification, "cette fiche", $"Exécution, {e.RaisonSociale} : nom, date et signature");
        // Signature de l'entreprise ou du chantier : celle saisie au doigt sur la tablette si elle existe, sinon une case à signer.
        s.AddParagraph().Format.SpaceAfter = "0.2cm";
        var c = s.AddTable(); c.KeepTogether = true; c.Borders.Width = 0.75; c.Borders.Color = ch.Fonce; c.LeftPadding = 8; c.RightPadding = 8; c.Rows.LeftIndent = 0;
        c.AddColumn($"{Charte.Largeur.ToString(CultureInfo.InvariantCulture)}cm");
        var ligneC = c.AddRow(); ligneC.Height = "3cm"; ligneC.TopPadding = 8;
        var lib = ligneC.Cells[0].AddParagraph($"{(f.Type == "auto-controle" ? "Chantier" : "Entreprise, client")} : nom, date et signature{(string.IsNullOrWhiteSpace(f.ClientNom) ? "" : $" · {f.ClientNom}")}");
        lib.Format.Font.Size = 8; lib.Format.Font.Name = Polices.DemiGras; lib.Format.Font.Color = Charte.GrisDoux;
        const string prefixe = "data:image/png;base64,";
        if (f.ClientSignature is { Length: > 0 } sig && sig.StartsWith(prefixe))
        {
            var img = ligneC.Cells[0].AddParagraph().AddImage("base64:" + sig[prefixe.Length..]); img.LockAspectRatio = true; img.Height = "2cm";
        }
        return ch.Rendu();
    }
}
