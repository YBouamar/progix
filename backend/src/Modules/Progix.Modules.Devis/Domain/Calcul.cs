namespace Progix.Modules.Devis.Domain;

/// <summary>
/// Calcul du prix d'un devis.
/// Prix au m² = ENT((Σ ancrages × 100 × torons + Σ gaines × 3 × torons) / surface + ratio actif × 12 × 1,05 + forfait) + 1.
/// </summary>
public static class Calcul
{
    public const decimal TauxTva = 0.20m;

    /// <summary>
    /// Forfait en DH/m² : la tranche de la grille du Paramétrage qui contient la surface totale du devis
    /// (la dernière tranche dont le seuil « à partir de » est atteint). Sous le premier seuil, la première tranche s'applique.
    /// </summary>
    public static decimal Forfait(IReadOnlyList<TrancheForfait> grille, decimal surfaceTotale)
    {
        var tranches = grille.OrderBy(t => t.APartirDe).ToList();
        if (tranches.Count == 0) tranches = ParametresDevis.ForfaitsParDefaut();
        return (tranches.LastOrDefault(t => t.APartirDe <= surfaceTotale) ?? tranches[0]).Prix;
    }

    public static int PrixM2(LigneDevis l, decimal forfait) => PrixM2(l.Systemes, l.Surface, l.RatioActif, forfait);

    /// <summary>Même formule sur des systèmes quelconques : sert aussi à chiffrer une commande usine face au devis (2026-12-17).</summary>
    public static int PrixM2(IReadOnlyList<SystemeLigne> systemes, decimal surface, decimal ratioActif, decimal forfait)
    {
        if (surface <= 0) return 0;
        var ancrages = systemes.Sum(s => s.Ancrages * 100m * s.Torons);
        var gaines = systemes.Sum(s => s.Gaine * 3m * s.Torons);
        var brut = (ancrages + gaines) / surface + ratioActif * 12m * 1.05m + forfait;
        return (int)Math.Floor(brut) + 1;
    }

    /// <summary>
    /// Totaux d'un devis dont les prix sont connus. Remise par dalle (décidée le 2026-12-24) : le total hors taxe est la somme des montants nets
    /// des lignes, les mêmes que ceux de la facture ; la remise totale n'est donnée que pour information.
    /// </summary>
    internal static void Totaliser(DevisEntete d)
    {
        d.TotalHT = d.Lignes.Sum(l => l.MontantHT);
        d.NetHT = d.Lignes.Sum(l => l.MontantNet);
        d.RemiseTotale = d.TotalHT - d.NetHT;
        d.Tva = d.ExonereTva ? 0 : Math.Round(d.NetHT * TauxTva, 2);
        d.TotalTTC = d.NetHT + d.Tva;
    }

    /// <param name="forfaitPropre">Forfait propre au projet : s'il est renseigné (positif), il remplace la grille.</param>
    /// <param name="coefficient">Coefficient des poutres en vigueur ; absent : celui que le devis porte déjà.</param>
    public static void Recalculer(DevisEntete d, IReadOnlyList<TrancheForfait> grille, bool exonereTva, decimal? forfaitPropre = null, decimal? coefficient = null)
    {
        if (d.ParPoutres) { RecalculerPoutres(d, exonereTva, coefficient); return; }
        d.CoefficientPoutre = 0;
        foreach (var l in d.Lignes) { l.ParPoutres = false; l.Poutres = []; }
        d.SurfaceTotale = d.Lignes.Sum(l => l.Surface);
        d.Forfait = forfaitPropre is > 0 ? forfaitPropre.Value : Forfait(grille, d.SurfaceTotale);
        foreach (var l in d.Lignes)
        {
            l.PrixM2 = PrixM2(l, d.Forfait);
            l.MontantHT = Math.Round(l.PrixM2 * l.Surface, 2);
        }
        d.ExonereTva = exonereTva;
        // Un devis au calcul d'avant le 2026-12-24 ne se recalcule qu'en revenant en brouillon : il passe alors à la remise par dalle.
        d.AncienCalcul = false;
        d.RemiseM2 = 0;
        Totaliser(d);
    }

    /// <summary>Devis de poutres : ni surface, ni ratio, ni forfait ; le montant d'une dalle est la somme de ses poutres.</summary>
    private static void RecalculerPoutres(DevisEntete d, bool exonereTva, decimal? coefficient)
    {
        d.CoefficientPoutre = coefficient ?? (d.CoefficientPoutre > 0 ? d.CoefficientPoutre : Poutres.CoefficientParDefaut);
        d.SurfaceTotale = 0; d.Forfait = 0; d.RatioPassifSaisi = null;
        foreach (var l in d.Lignes)
        {
            l.ParPoutres = true;
            l.Surface = 0; l.PrixM2 = 0; l.RatioActif = 0; l.RatioPassif = 0; l.RatioPassifMoyen = null; l.EtageCommun = true; l.Systemes = [];
            l.MontantHT = Poutres.Chiffrer(l.Poutres, d.CoefficientPoutre);
        }
        d.ExonereTva = exonereTva;
        d.AncienCalcul = false;
        d.RemiseM2 = 0;
        Totaliser(d);
    }
}
