using Progix.SharedKernel;

namespace Progix.Tests.Devis;

/// <summary>
/// Ratios passifs des conditions de l'offre (décidé le 2026-12-01) : moyenne pondérée sur les étages communs,
/// dalles retirées des étages communs annoncées à part avec leur propre ratio.
/// </summary>
public class RatiosPassifsOffreTests
{
    private static DevisDocumentLigne Ligne(string reference, decimal surface, decimal ratioPassif, decimal? propre = null, bool commun = true, string emplacement = "") =>
        new(reference, emplacement, surface, 0, ratioPassif, 100, surface * 100, propre, commun);

    private static DevisDocument Devis(decimal? saisi, params DevisDocumentLigne[] lignes) =>
        new(Guid.NewGuid(), "DEV-1", 1, "e", Guid.NewGuid(), "brouillon", "Brouillon", default, default, null, lignes,
            lignes.Sum(l => l.Surface), 0, 0, 0, 0, false, 0, 0, [], null, null, null, null, saisi);

    [Fact]
    public void Tous_etages_communs_un_seul_ratio_la_moyenne_ponderee()
    {
        // (10 × 100 + 20 × 300) / 400 = 17,5.
        var d = Devis(null, Ligne("01A", 100, 10), Ligne("02A", 300, 20));
        Assert.Equal(17.5m, d.RatioPassifMoyen);
        var (commun, exceptions) = d.RatiosPassifsOffre;
        Assert.Equal(17.5m, commun);
        Assert.Empty(exceptions);
    }

    [Fact]
    public void Ratio_saisi_pour_l_offre_compte_dans_la_moyenne()
    {
        // 02A garde sa place dans les étages communs avec son ratio saisi : (10 × 100 + 14 × 100) / 200 = 12.
        var (commun, exceptions) = Devis(null, Ligne("01A", 100, 10), Ligne("02A", 100, 20, 14)).RatiosPassifsOffre;
        Assert.Equal(12m, commun);
        Assert.Empty(exceptions);
    }

    [Fact]
    public void Dalle_retiree_des_etages_communs_annoncee_a_part_et_hors_moyenne()
    {
        var d = Devis(null, Ligne("01A", 100, 10), Ligne("02A", 100, 12), Ligne("03A", 400, 30, commun: false, emplacement: "A · I · Terrasse"));
        // La terrasse ne pèse pas dans la moyenne : (10 + 12) / 2 = 11.
        Assert.Equal(11m, d.RatioPassifMoyen);
        var (commun, exceptions) = d.RatiosPassifsOffre;
        Assert.Equal(11m, commun);
        Assert.Equal([("A · I · Terrasse", 30m)], exceptions);
    }

    [Fact]
    public void Dalle_hors_etages_communs_avec_ratio_saisi()
    {
        var (_, exceptions) = Devis(null, Ligne("01A", 100, 10), Ligne("02A", 100, 20, 25, commun: false)).RatiosPassifsOffre;
        // Sans libellé, la référence désigne la dalle ; son ratio saisi pour l'offre l'emporte sur celui d'ADAPT.
        Assert.Equal([("02A", 25m)], exceptions);
    }

    [Fact]
    public void Ratio_saisi_pour_le_devis_reste_le_ratio_commun()
    {
        var (commun, exceptions) = Devis(15, Ligne("01A", 100, 10), Ligne("02A", 100, 20, commun: false)).RatiosPassifsOffre;
        Assert.Equal(15m, commun);
        Assert.Equal([("02A", 20m)], exceptions);
    }

    [Fact]
    public void Aucun_etage_commun_seulement_les_dalles()
    {
        var (commun, exceptions) = Devis(null, Ligne("01A", 100, 10, commun: false), Ligne("02A", 100, 20, commun: false)).RatiosPassifsOffre;
        Assert.Equal(0m, commun);
        Assert.Equal([("01A", 10m), ("02A", 20m)], exceptions);
    }
}
