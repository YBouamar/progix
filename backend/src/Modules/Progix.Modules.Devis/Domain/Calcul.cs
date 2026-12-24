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

    /// <summary>Même formule pour toute ligne chiffrée (devis ou pré-exécution).</summary>
    public static int PrixM2(IReadOnlyCollection<SystemeLigne> systemes, decimal surface, decimal ratioActif, decimal forfait)
    {
        if (surface <= 0) return 0;
        var ancrages = systemes.Sum(s => s.Ancrages * 100m * s.Torons);
        var gaines = systemes.Sum(s => s.Gaine * 3m * s.Torons);
        var brut = (ancrages + gaines) / surface + ratioActif * 12m * 1.05m + forfait;
        return (int)Math.Floor(brut) + 1;
    }

    /// <summary>
    /// Totaux d'un devis dont les prix sont connus. Remise par dalle (décidée le 2026-12-24) : le total hors taxe est la somme des montants nets
    /// des lignes, les mêmes que ceux de la facture ; la remise totale n'est donnée que pour information. Prix libre : la remise finale se retire du total.
    /// </summary>
    internal static void Totaliser(DevisEntete d)
    {
        d.TotalHT = d.Lignes.Sum(l => l.MontantHT);
        d.RemiseTotale = d.PrixLibre ? Math.Min(d.TotalHT, Remise(d)) : d.TotalHT - d.Lignes.Sum(l => l.MontantNet);
        d.NetHT = d.TotalHT - d.RemiseTotale;
        d.Tva = d.ExonereTva ? 0 : Math.Round(d.NetHT * TauxTva, 2);
        d.TotalTTC = d.NetHT + d.Tva;
    }

    /// <param name="forfaitPropre">Forfait propre au projet : s'il est renseigné (positif), il remplace la grille.</param>
    /// <summary>Remise finale d'un devis à prix libre (ou émis avant la remise par dalle) : au m² sur la surface totale, en pourcentage du total hors taxe, ou d'un montant.</summary>
    public static decimal Remise(DevisEntete d) => d.RemiseType switch
    {
        TypesRemise.Pourcentage => Math.Round(d.TotalHT * d.RemiseValeur / 100m, 2, MidpointRounding.AwayFromZero),
        TypesRemise.Montant => Math.Round(d.RemiseValeur, 2),
        _ => Math.Round(d.RemiseM2 * d.SurfaceTotale, 2),
    };

    public static void Recalculer(DevisEntete d, IReadOnlyList<TrancheForfait> grille, bool exonereTva, decimal? forfaitPropre = null)
    {
        // Prix libre : seules les lignes au m² comptent dans la surface totale, sur laquelle porte la remise au m².
        d.SurfaceTotale = d.Lignes.Where(l => !d.PrixLibre || l.Unite == UnitesLigne.M2).Sum(l => l.Surface);
        // Prix libre (hors post-tension) : ni forfait ni formule, le prix au m² saisi sur chaque zone est gardé tel quel.
        d.Forfait = d.PrixLibre ? 0 : forfaitPropre is > 0 ? forfaitPropre.Value : Forfait(grille, d.SurfaceTotale);
        foreach (var l in d.Lignes)
        {
            if (!d.PrixLibre) l.PrixM2 = PrixM2(l, d.Forfait);
            l.MontantHT = Math.Round(l.PrixM2 * (d.PrixLibre ? l.Base : l.Surface), 2);
        }
        d.ExonereTva = exonereTva;
        // Un devis au calcul d'avant le 2026-12-24 ne se recalcule qu'en revenant en brouillon : il passe alors à la remise par dalle.
        d.AncienCalcul = false;
        // Prix libre (hors post-tension) : la remise finale du devis reste, dans ses trois formes.
        if (!d.PrixLibre) { d.RemiseType = TypesRemise.M2; d.RemiseM2 = 0; d.RemiseValeur = 0; }
        Totaliser(d);
    }
}
