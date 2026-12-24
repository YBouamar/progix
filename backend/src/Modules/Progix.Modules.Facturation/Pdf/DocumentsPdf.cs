using System.Globalization;
using MigraDoc.DocumentObjectModel;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Pdf;

/// <summary>
/// Contenu des factures, avoirs, devis, bons de livraison et d'intervention, reçus et documents de vente directe, avec les mentions légales
/// marocaines. La mise en page vient de <see cref="Charte"/>, dans la couleur de la société émettrice. Bibliothèque PDFsharp et MigraDoc, licence MIT.
/// </summary>
public static class DocumentsPdf
{
    private static readonly CultureInfo Fr = new("fr-FR");

    public const string MentionRetard = "En cas de retard de paiement, des pénalités sont exigibles de plein droit au taux légal en vigueur, conformément à l'article 78-2 du Code de Commerce.";
    public const string MentionExoneration = "Facture établie en exonération de la TVA en vertu de l'article 94 du Code Général des Impôts (CGI).";

    internal static string DH(decimal v) => Nb(v) + " DH";
    private static string Nb(decimal v) => v.ToString("N2", Fr).Replace('\u202f', '\u00a0');
    internal static string Date(DateOnly d) => d.ToString("dd/MM/yyyy");

    public static byte[] Facture(Facture f, ParametresEntite e, IReadOnlyList<DateOnly> livraisons, string lienVerification, string? activite = null)
    {
        var acompte = f.Type == TypesFacture.Acompte;
        // Facture sans numéro (société réglée ainsi, BECOMAR) : ni numéro ni information juridique, seulement le nom de la société en en-tête.
        var sobre = f.SansNumero;
        var c = Charte.Ouvrir(e, acompte ? "FACTURE D'ACOMPTE" : "FACTURE", sobre ? "Sans numéro" : f.Numero, $"Émise le {Date(f.DateFacture)}",
            complement: sobre || f.AncienNumero is null ? null : $"Ancien numéro : {f.AncienNumero}", sobre: sobre);

        var refs = new List<(string, string)>();
        if (livraisons.Count > 0 && livraisons.Any(d => d != f.DateFacture)) refs.Add(("Date de livraison", string.Join(", ", livraisons.Distinct().OrderBy(d => d).Select(Date))));
        refs.Add(("Projet", $"{f.ProjetCode} · {f.ProjetLibelle}"));
        if (!acompte) refs.Add((Domain.Facture.LibelleBons(f.Origine), f.Origine));
        c.Parties("Facturé à", f.ClientNom, f.ClientAdresse, f.ClientIdentifiants, refs);

        var autresUnites = f.Lignes.Any(l => l.Unite is not null);
        var t = c.Tableau([(3.6, "Référence", false), (5.9, "Désignation", false), (2.0, autresUnites ? "Qté" : "Qté (m²)", true), (1.9, "P.U. HT", true), (2.6, "Total HT", true), (1.4, "TVA", true)], true);
        var n = 0;
        foreach (var l in f.Lignes.OrderBy(x => x.Ordre))
        {
            // Les lignes de dalle portent « référence · emplacement ».
            var i = l.DalleId is null ? -1 : l.Libelle.IndexOf(" · ", StringComparison.Ordinal);
            Charte.LigneAvecGras(t, 4,
                i > 0 ? l.Libelle[..i] : (++n).ToString("000"),
                i > 0 ? $"{activite ?? "Dalle en béton précontraint par post-tension"}, {l.Libelle[(i + 3)..]}" : l.Libelle,
                l.Surface is null ? "1" : autresUnites ? $"{Nb(l.Surface.Value)} {l.Unite ?? "m²"}" : Nb(l.Surface.Value), Nb(l.PrixM2 ?? l.MontantHT), Nb(l.MontantHT), $"{f.TauxTva:0.##} %");
        }
        // Réajustements de surface (2026-12-17) : rappelés sous le tableau, avec la surface du bon, la surface facturée et leur type.
        if (f.Reajustements.Count > 0)
        {
            var p = c.S.AddParagraph(); p.Format.Font.Size = 8; p.Format.Font.Color = Charte.GrisDoux; p.Format.SpaceBefore = "0.15cm"; p.Format.SpaceAfter = "0.2cm";
            p.AddFormattedText("Surface réajustée : ", new Font(Polices.DemiGras));
            p.AddText(string.Join(" ; ", f.Reajustements.OrderBy(r => r.Reference).Select(r =>
                $"{r.Reference}, {Nb(r.SurfaceOrigine)} m² au bon, {Nb(r.SurfaceReajustee)} m² facturés ({TypesReajustement.Libelles.GetValueOrDefault(r.Type, r.Type).ToLowerInvariant()})")) + ".");
        }

        var totaux = new List<(string, string)>();
        if (f.AcompteDeduit > 0) { totaux.Add(("Total HT des prestations", DH(f.TotalHT))); totaux.Add(("Acompte déjà facturé, déduit", "- " + DH(f.AcompteDeduit))); }
        totaux.Add(("Total général hors taxes (HT)", DH(f.NetHT)));
        totaux.Add(($"Montant de la TVA ({f.TauxTva:0.##} %)", DH(f.Tva)));
        c.Totaux(totaux, "Total toutes taxes comprises (TTC)", DH(f.TotalTTC), "Arrêtée la présente facture à la somme de : ", f.TotalTTC);

        var conditions = new List<(string, string)>
        {
            ("Date limite de paiement", Date(f.Echeance)),
            ("Mode de règlement", f.ModeReglement switch { ModesPaiement.Cheque => "Chèque", ModesPaiement.Effet => "Effet", ModesPaiement.Especes => "Espèces", _ => "Virement bancaire" }),
        };
        if (e.Rib is not null && !sobre) conditions.Add(("Coordonnées bancaires (RIB)", $"{Rib(e.Rib)}{(e.Banque is null ? "" : $" · {e.Banque}")}"));
        var bloc = c.BlocFond("Conditions et modalités de paiement");
        foreach (var (label, valeur) in conditions) Charte.Mention(bloc.AddParagraph(), label, valeur);

        if (!sobre) c.PetiteMention(f.TauxTva == 0 ? $"{MentionExoneration} {MentionRetard}" : MentionRetard);
        c.Signature(f.SignePar ?? "", f.SigneLe ?? f.CreatedAt, lienVerification, "cette facture");
        return c.Rendu();
    }

    public static byte[] Avoir(Avoir a, Facture f, ParametresEntite e, string lienVerification)
    {
        // Avoir sans numéro (société à numérotation manuelle, 2026-12-17), ou avoir d'une facture encore sans numéro : imprimé sans information
        // juridique, comme la facture sans numéro. Une fois l'avoir et sa facture numérotés, l'impression est complète.
        var sobre = a.SansNumero || f.SansNumero;
        var facture = f.SansNumero ? "sans numéro" : f.Numero;
        var c = Charte.Ouvrir(e, a.Annule ? "AVOIR (ANNULÉ)" : "AVOIR", a.SansNumero ? "Sans numéro" : a.Numero, $"Émis le {Date(a.DateAvoir)}",
            complement: a.SansNumero || a.AncienNumero is null ? null : $"Ancien numéro : {a.AncienNumero}", sobre: sobre);
        c.Parties("Client", f.ClientNom, f.ClientAdresse, f.ClientIdentifiants,
            [("Sur la facture", $"{(f.SansNumero ? "Sans numéro" : f.Numero)} du {Date(f.DateFacture)}"), ("Projet", $"{f.ProjetCode} · {f.ProjetLibelle}")]);

        var t = c.Tableau([(13.4, "Désignation", false), (2.6, "Total HT", true), (1.4, "TVA", true)]);
        Charte.LigneAvecGras(t, 1, $"{(a.Total ? "Avoir total" : "Avoir partiel")} sur la facture {facture}. Motif : {a.Motif}", Nb(a.MontantHT), $"{a.TauxTva:0.##} %");
        c.Totaux([("Total hors taxes (HT)", DH(a.MontantHT)), ($"Montant de la TVA ({a.TauxTva:0.##} %)", DH(a.Tva))], "Total de l'avoir (TTC)", DH(a.TotalTTC),
            "Arrêté le présent avoir à la somme de : ", a.TotalTTC);
        if (a.Annule) c.Annulation($"Avoir annulé : {a.MotifAnnulation}");
        c.Signature(a.SignePar ?? "", a.SigneLe ?? a.CreatedAt, lienVerification, "cet avoir");
        return c.Rendu();
    }

    /// <summary>Parties du PDF d'un devis : le devis et ses conditions d'offre ensemble (impression), ou chacun seul (dossier à télécharger).</summary>
    public enum PartieDevis { Tout, DevisSeul, ConditionsSeules }

    public static byte[] Devis(DevisDocument d, ProjetResume p, PartenaireLegal client, ParametresEntite e, string lienVerification, PartieDevis partie = PartieDevis.Tout)
    {
        // Brouillon : document de travail imprimé avant l'envoi, sans signature ni QR code de vérification.
        var brouillon = d.Etat == "brouillon";
        var titre = d.Etat switch { "brouillon" => "DEVIS (BROUILLON)", "annule" => "DEVIS (REJETÉ)", "remplace" => "DEVIS (REMPLACÉ)", "expire" => "DEVIS (EXPIRÉ)", _ => "DEVIS" };
        var c = Charte.Ouvrir(e, titre, $"{d.Numero} · v{d.Version}", $"Du {Date(d.DateDevis)}");
        var s = c.S;
        if (partie != PartieDevis.ConditionsSeules)
        {
            var refs = new List<(string, string)> { ("Valable jusqu'au", Date(d.Echeance)), ("Projet", $"{p.Code} · {p.Libelle}") };
            if (d.Commercial is not null) refs.Add(("Votre interlocuteur", d.Commercial));
            c.Parties("Client", client.Nom, client.Adresse, client.Identifiants, refs);
            if (brouillon)
            {
                var avis = s.AddParagraph("BROUILLON : document de travail non signé, sans valeur contractuelle. Les montants peuvent encore changer avant l'envoi du devis.");
                avis.Format.Font.Bold = true; avis.Format.Font.Color = new Color(0xB4, 0x23, 0x18);
                avis.Format.Shading.Color = new Color(0xFD, 0xEC, 0xEA); avis.Format.Borders.Distance = 5; avis.Format.LeftIndent = 5; avis.Format.RightIndent = 5; avis.Format.SpaceAfter = "0.35cm";
            }

            // Activité hors post-tension (lot 4) : l'objet reprend le libellé de l'activité du projet.
            var objet = s.AddParagraph();
            objet.AddFormattedText("Objet : ", new Font { Color = Charte.GrisDoux });
            objet.AddFormattedText(d.Activite is null ? "dalles en béton précontraint par post-tension, étude et réalisation." : $"{d.Activite}, étude et réalisation.", new Font(Polices.DemiGras));
            objet.Format.SpaceAfter = "0.3cm";

            // Les ratios d'acier (actif, passif) servent au chiffrage interne : ils ne figurent pas sur le devis remis au client.
            var (colonnes, lignes, totaux, remise) = ContenuDevis(d);
            var t = c.Tableau(colonnes, true);
            foreach (var l in lignes) Charte.LigneAvecGras(t, colonnes.Length - 1, l);
            if (remise is not null)
            {
                var info = s.AddParagraph(remise); info.Format.Font.Size = 7.5; info.Format.Font.Color = Charte.Gris; info.Format.SpaceBefore = "0.15cm"; info.Format.LeftIndent = 5;
            }
            c.Totaux(totaux, "Total toutes taxes comprises (TTC)", DH(d.TotalTTC), "Arrêté le présent devis à la somme de : ", d.TotalTTC);

            if (d.Echeances.Count > 0)
            {
                var bloc = c.BlocFond("Modalités de paiement");
                foreach (var x in d.Echeances) Charte.Mention(bloc.AddParagraph(), x.Key, $"{x.Value:0.##} %, soit {DH(Math.Round(d.TotalTTC * x.Value / 100m, 2))} TTC");
            }
            if (!brouillon) c.Signature(d.SignePar ?? "", d.SigneLe ?? DateTime.UtcNow, lienVerification, "ce devis", "Bon pour accord : date, cachet et signature du client");
        }
        if (partie == PartieDevis.DevisSeul) return c.Rendu();

        // Conditions d'offre : elles font partie du devis et sont signées avec lui.
        if (partie == PartieDevis.Tout) s.AddPageBreak();
        c.TitreCorps("CONDITIONS D'OFFRE", "0cm", "0.1cm");
        var refC = s.AddParagraph($"Devis {d.Numero}, version {d.Version}, du {Date(d.DateDevis)}"); refC.Format.Alignment = ParagraphAlignment.Center; refC.Format.Font.Color = Charte.Gris; refC.Format.SpaceAfter = "0.3cm";
        Paragraph Puce(string texte)
        {
            var x = s.AddParagraph("•  " + texte); x.Format.LeftIndent = "0.8cm"; x.Format.FirstLineIndent = "-0.4cm"; x.Format.SpaceBefore = "0.08cm"; x.Format.Alignment = ParagraphAlignment.Justify;
            return x;
        }

        c.Rubrique("Conditions générales :", "0.2cm");
        Puce("Charges d'exploitation et permanentes : suivant le plan de charges transmis lors de la consultation.");
        if (d.Echeances.Count > 0) Puce("Modalités de paiement : " + string.Join(" ; ", d.Echeances.Select(x => $"{x.Value:0.##} % {char.ToLower(x.Key[0])}{x.Key[1..]}")) + ".");
        Puce($"Validité de l'offre : {d.Echeance.DayNumber - d.DateDevis.DayNumber} jours, soit jusqu'au {Date(d.Echeance)}.");
        foreach (var ligne in (d.Modalites ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) Puce(ligne);
        // Seul le ratio passif moyen figure sur le document remis au client : il chiffre les aciers passifs qui restent à sa charge.
        var (commun, exceptions) = d.RatiosPassifsOffre;
        if (commun > 0 || exceptions.Count > 0)
        {
            // Le ratio calculé (ni saisi pour le devis ni pour une dalle commune) est présenté comme une moyenne pondérée.
            var calcule = d.RatioPassifSaisi is not > 0 && d.Lignes.Where(l => l.EtageCommun).All(l => l.RatioPassifMoyen is null);
            var valeurs = new List<string>();
            if (commun > 0) valeurs.Add($"{commun.ToString("N2", Fr)} kg/m²" + (calcule ? ", moyenne pondérée par la surface des dalles" : "") + (exceptions.Count > 0 ? " des étages communs" : ""));
            // Dalles retirées des étages communs : chacune avec son propre ratio, après le ratio moyen.
            valeurs.AddRange(exceptions.Select(x => $"dalle {x.Libelle} : {x.Ratio.ToString("N2", Fr)} kg/m²"));
            // « (sans gaines et sans poutres BA) » en gras, avant la valeur (décidé le 2026-12-01).
            var ratio = Puce(commun > 0 ? "Ratio moyen des aciers passifs " : "Ratio des aciers passifs ");
            ratio.AddFormattedText("(sans gaines et sans poutres BA)", TextFormat.Bold);
            ratio.AddText(" : " + string.Join(" ; ", valeurs) + ".");
        }
        Puce("Quantités : mesurées selon le plan ; seules les ouvertures entourées par des supports (voiles ou poutres) seront déduites.");
        Puce("Modification du prix : ces prix peuvent être modifiés en fonction des cours de la matière première.");
        // Les listes de prestations ci-dessous sont propres à la post-tension : pas de liste type pour les autres activités.
        if (d.Activite is not null) return c.Rendu();

        c.Rubrique("Prestations à notre charge :");
        foreach (var x in new[]
        {
            "Calcul des éléments en post-tension et établissement des plans d'exécution selon l'EC2.",
            "Validation des plans d'exécution PT par le BCT.",
            "Fourniture des torons de diamètre 15,7 mm, classe 1860 TBR, certifiés ASQPE suivant la norme européenne.",
            "Fourniture des ancrages avec agrément suivant les normes européennes.",
            "Fourniture des gaines et accessoires spéciaux pour la post-tension.",
            "Mobilisation d'une ou plusieurs machines de mise en tension et/ou d'une machine d'injection.",
            "Moyens humains pour la mise en place des torons et ancrages, pour la mise en tension et éventuellement l'injection de coulis.",
            "Adjuvants pour injection de coulis de ciment.",
            "Certificat de garantie : fin de travaux.",
        }) Puce(x);

        c.Rubrique("Prestations à la charge du client :");
        foreach (var x in new[]
        {
            "Manutention des matériaux et équipements de post-tension à pied d'œuvre.",
            "Fourniture et pose de tous les aciers passifs.",
            "Béton conforme aux conditions générales et plans d'exécution.",
            "Eau, ciment Portland CPJ 45.",
            "Échafaudage et coffrages nécessaires avec 1,00 m de plateforme libre pour la mise en tension.",
            "Recépage et cachetage avec un mortier de ciment.",
            "Électricité pour la tension et l'injection.",
            "Essais d'écrasement sur éprouvettes cylindriques.",
        }) Puce(x);
        return c.Rendu();
    }

    /// <summary>
    /// Tableau et totaux d'un devis. Remise par dalle (décidée le 2026-12-24) : prix unitaire, remise et prix net de chaque dalle, puis son montant ;
    /// le total hors taxe est la somme de ces montants, la remise totale est rappelée pour information. Sans remise, les colonnes de toujours ;
    /// un devis à l'ancien calcul ou à prix libre garde sa remise unique retirée à la fin.
    /// </summary>
    internal static ((double Largeur, string Titre, bool Droite)[] Colonnes, List<string[]> Lignes, List<(string, string)> Totaux, string? Remise) ContenuDevis(DevisDocument d)
    {
        // Devis à prix libre (autres activités, services) : chaque ligne a son unité (m², forfait, ml, u, h) et sa quantité.
        var unites = d.Activite is not null && d.Lignes.Any(l => l.Unite != "m²");
        var totaux = new List<(string, string)>();
        if (!unites || d.SurfaceTotale > 0) totaux.Add((unites ? "Surface totale des lignes au m²" : "Surface totale", Nb(d.SurfaceTotale) + " m²"));
        if (d.RemiseUnique && d.RemiseTotale > 0)
        {
            totaux.Add(("Total HT avant remise", DH(d.TotalHT)));
            totaux.Add((d.RemiseType switch { "pourcentage" => $"Remise de {Nb(d.RemiseValeur)} %", "montant" => "Remise", _ => $"Remise de {Nb(d.RemiseM2)} DH par m²" }, "- " + DH(d.RemiseTotale)));
        }
        totaux.Add(("Total hors taxes (HT)", DH(d.NetHT)));
        totaux.Add((d.ExonereTva ? "TVA (0 %, client exonéré)" : "Montant de la TVA (20 %)", DH(d.Tva)));
        if (d.RemiseParDalle)
            return ([(3.8, "Référence", false), (4.0, "Désignation", false), (2.1, "Surface (m²)", true), (1.6, "P.U. HT", true), (1.6, "Remise", true), (1.7, "P.U. net", true), (2.6, "Total HT", true)],
                d.Lignes.Select(l => new[] { l.Reference, l.Emplacement, Nb(l.Surface), Nb(l.PrixM2), Nb(l.RemiseM2), Nb(l.PrixNet), Nb(l.MontantNet) }).ToList(), totaux,
                $"Prix et remises en DH hors taxes par m². Remise totale accordée : {DH(d.RemiseTotale)} HT, déjà déduite.");
        return (unites
                ? [(3.6, "Référence", false), (6.2, "Désignation", false), (2.6, "Quantité", true), (2.4, "P.U. HT", true), (2.6, "Total HT", true)]
                : [(4.0, "Référence", false), (7.0, "Désignation", false), (2.2, "Surface (m²)", true), (1.6, "P.U. HT", true), (2.6, "Total HT", true)],
            d.Lignes.Select(l => new[] { l.Reference, l.Emplacement, unites ? $"{Nb(l.Quantite ?? l.Surface)} {l.Unite}" : Nb(l.Surface), Nb(l.PrixM2), Nb(l.MontantHT) }).ToList(), totaux, null);
    }

    public static byte[] Livraison(BonLivraison b, ProjetResume p, PartenaireLegal client, ParametresEntite e, string lienVerification)
    {
        // Bon d'intervention d'un projet de service (lot 5) : mêmes données, intitulés de prestation.
        var bi = b.Intervention;
        var c = Charte.Ouvrir(e, bi ? "BON D'INTERVENTION" : "BON DE LIVRAISON", b.Numero, $"{(bi ? "Intervention du" : "Livré le")} {Date(b.DateLivraison)}",
            complement: b.AncienNumero is null ? null : $"Ancien numéro : {b.AncienNumero}");
        c.Parties("Client", client.Nom, client.Adresse, client.Identifiants, [("Projet", $"{p.Code} · {p.Libelle}")]);

        var t = c.Tableau([(4.2, "Référence", false), (10.4, bi ? "Prestation réalisée" : "Dalle livrée", false), (2.8, "Surface (m²)", true)], true);
        foreach (var l in b.Lignes.OrderBy(x => x.Ordre))
            Charte.Ligne(t, l.Reference, p.HorsPostTension ? $"{p.ActiviteLibelle ?? "Zone"}, {l.Emplacement}" : $"Dalle en béton précontraint par post-tension, {l.Emplacement}", Nb(l.SurfaceAffichee));
        // Surface d'exécution (commandes usine) depuis le 2026-12-17 ; un bon plus ancien garde la surface imprimée à son émission.
        c.Totaux([(bi ? "Nombre de zones" : "Nombre de dalles", b.Lignes.Count.ToString())], bi ? "Surface totale des zones" : "Surface totale livrée", Nb(b.SurfaceAffichee) + " m²");

        c.Signature(b.SignePar ?? "", b.SigneLe ?? b.CreatedAt, lienVerification, bi ? "ce bon d'intervention" : "ce bon de livraison",
            bi ? "Prestation réceptionnée par le client : nom, date, cachet et signature" : "Reçu par le client : nom, date, cachet et signature");
        return c.Rendu();
    }

    /// <summary>Devis, bon de commande, bon de livraison, facture ou avoir d'une vente directe : mêmes en-tête, pied de page, signature et QR code que la post-tension.</summary>
    public static byte[] VenteDirecte(DocumentVentePdf d, ParametresEntite e, string lienVerification)
    {
        var (titre, quoi, pastille) = d.Type switch
        {
            "devis" => ("DEVIS", "ce devis", "Du"), "commande" => ("BON DE COMMANDE", "ce bon de commande", "Du"), "bl" => ("BON DE LIVRAISON", "ce bon de livraison", "Livré le"), "avoir" => ("AVOIR", "cet avoir", "Émis le"), _ => ("FACTURE", "cette facture", "Émise le"),
        };
        var devis = d.Type == "devis";
        var c = Charte.Ouvrir(e, titre + (d.Annule ? " (ANNULÉ)" : ""), d.Numero, $"{pastille} {Date(d.Date)}");
        var refs = new List<(string, string)>();
        if (d.Echeance is not null && d.Type is "devis" or "facture") refs.Add((devis ? "Valable jusqu'au" : "Date limite de paiement", Date(d.Echeance.Value)));
        if (d.Reference is not null) refs.Add((d.Type switch { "avoir" => "Sur la facture", "commande" => "Devis", _ => "Commande" }, d.Reference));
        if (d.ProjetCode is not null) refs.Add(("Projet", d.ProjetCode));
        c.Parties(d.Type is "facture" ? "Facturé à" : "Client", d.ClientNom, d.ClientAdresse, d.ClientIdentifiants, refs);

        var avecPrix = d.Type != "bl";
        var t = avecPrix
            ? c.Tableau([(2.8, "Référence", false), (6.2, "Désignation", false), (2.2, "Quantité", true), (2.0, "P.U. HT", true), (2.8, "Total HT", true), (1.4, "TVA", true)], true)
            : c.Tableau([(3.4, "Référence", false), (10.8, "Désignation", false), (3.2, "Quantité", true)], true);
        foreach (var l in d.Lignes)
        {
            var qte = $"{l.Quantite.ToString("0.####", Fr)} {l.Unite}";
            if (avecPrix) Charte.LigneAvecGras(t, 4, l.Code, l.Designation, qte, Nb(l.PrixUnitaire), Nb(l.MontantHt), $"{d.TauxTva:0.##} %");
            else Charte.Ligne(t, l.Code, l.Designation, qte);
        }
        if (avecPrix)
            c.Totaux([("Total hors taxes (HT)", DH(d.TotalHt)), ($"Montant de la TVA ({d.TauxTva:0.##} %)", DH(d.TotalTva))], d.Type == "avoir" ? "Total de l'avoir (TTC)" : "Total toutes taxes comprises (TTC)", DH(d.TotalTtc),
                d.Type switch { "devis" => "Arrêté le présent devis à la somme de : ", "commande" => "Arrêté le présent bon de commande à la somme de : ", "avoir" => "Arrêté le présent avoir à la somme de : ", _ => "Arrêtée la présente facture à la somme de : " }, d.TotalTtc);
        else c.Totaux([("Nombre de lignes", d.Lignes.Count.ToString())], "Livraison", "Complète les lignes ci-dessus");

        if (d.Notes is not null)
        {
            var n = c.S.AddParagraph(d.Type == "avoir" ? $"Motif : {d.Notes}" : d.Notes);
            n.Format.SpaceBefore = "0.2cm"; n.Format.Font.Italic = true; n.Format.Font.Color = Charte.Gris;
        }
        if (d.Type == "facture") c.PetiteMention(d.TauxTva == 0 ? $"{MentionExoneration} {MentionRetard}" : MentionRetard);
        if (d.Annule) c.Annulation($"Document annulé : {d.MotifAnnulation}");
        // Commande de vente : document interne, jamais signé électroniquement (pas de QR) ; cases d'accord à signer après impression.
        if (d.Type == "commande") { c.Cases("3cm", "Bon pour accord du client : date, cachet et signature", "Cachet de la société"); return c.Rendu(); }
        c.Signature(d.SignePar, d.SigneLe, lienVerification, quoi, d.Type switch { "devis" => "Bon pour accord : date, cachet et signature du client", "bl" => "Reçu par le client : nom, date, cachet et signature", _ => "Cachet de la société" });
        return c.Rendu();
    }

    /// <param name="facture">Facture réglée, pour un règlement saisi avant le suivi par dalle ; sinon null.</param>
    public static byte[] Recu(Encaissement x, Facture? facture, ParametresEntite e, string lienVerification)
    {
        var c = Charte.Ouvrir(e, (x.Remboursement ? "REÇU DE REMBOURSEMENT" : "REÇU DE PAIEMENT") + (x.Annule ? " (ANNULÉ)" : ""), x.NumeroRecu!,
            $"{(x.Remboursement ? "Remboursé le" : "Payé le")} {Date(x.DatePaiement)}", complement: x.AncienNumeroRecu is null ? null : $"Ancien numéro : {x.AncienNumeroRecu}");
        var refs = new List<(string, string)> { ("Projet", $"{x.ProjetCode} · {x.ProjetLibelle}") };
        if (facture is not null) refs.Add((x.Remboursement ? "Trop-perçu sur la facture" : "En règlement de la facture", $"{facture.Numero} du {Date(facture.DateFacture)}"));
        c.Parties("Client", x.ClientNom, x.ClientAdresse, x.ClientIdentifiants, refs);

        var detail = new List<(string, string)> { (x.Remboursement ? "Mode de remboursement" : "Mode de paiement", ModesPaiement.Libelles.GetValueOrDefault(x.Mode, x.Mode)) };
        if (x.Reference is not null) detail.Add((x.Mode == ModesPaiement.Cheque ? "Numéro du chèque" : x.Mode == ModesPaiement.Effet ? "Numéro de l'effet" : "Référence", x.Reference));
        if (x.Banque is not null) detail.Add(("Banque", x.Banque));
        if (x.EcheanceEffet is not null) detail.Add(("Échéance de l'effet", $"{Date(x.EcheanceEffet.Value)}, date à laquelle il est encaissé"));
        var bloc = c.BlocFond(x.Remboursement ? "Détail du remboursement" : "Détail du règlement");
        foreach (var (label, valeur) in detail) Charte.Mention(bloc.AddParagraph(), label, valeur);

        // Répartition entre les dalles du projet.
        if (x.Dalles.Count > 0)
        {
            c.S.AddParagraph().Format.SpaceAfter = "0.3cm";
            var t = c.Tableau([(Charte.Largeur - 4.2, x.Remboursement ? "Dalle concernée" : "Dalle", false), (4.2, "Montant affecté", true)], true);
            foreach (var d in x.Dalles) Charte.LigneAvecGras(t, 1, d.Reference, DH(d.Montant));
        }

        c.Totaux([], x.Remboursement ? "Montant remboursé au client" : "Montant reçu", DH(x.Montant),
            x.Remboursement ? "Remboursé au client la somme de : " : "Reçu la somme de : ", x.Montant);
        if (x.Annule) c.Annulation($"{(x.Remboursement ? "Remboursement" : "Règlement")} annulé : {x.MotifAnnulation}");
        c.Signature(x.SaisiPar, x.SigneLe ?? x.CreatedAt, lienVerification, "ce reçu", x.Remboursement ? "Cachet de la société, et signature du client pour acquit" : "Cachet de la société");
        return c.Rendu();
    }

    /// <summary>Heure légale du Maroc : UTC+1 (le passage à UTC pendant le ramadan n'est pas géré).</summary>
    internal static DateTime Maroc(DateTime utc) => HeureMaroc.Locale(utc);

    /// <summary>RIB marocain groupé : banque, ville, compte, clé.</summary>
    private static string Rib(string rib) => rib.Length == 24 ? $"{rib[..3]} {rib[3..6]} {rib[6..22]} {rib[22..]}" : rib;
}
