using Progix.Modules.Devis.Domain;

namespace Progix.Tests.Devis;

/// <summary>Prix des poutres (2026-12-31), sur les valeurs du classeur du client.</summary>
public class PoutresTests
{
    private static SystemeLigne S(int torons, decimal ancrages, decimal gaine) => new() { Torons = torons, Ancrages = ancrages, Gaine = gaine };
    private static PoutreLigne P(decimal gaine, decimal poids, string nom = "PPT") => new() { Nom = nom, Poids = poids, Systemes = [S(4, 2, gaine)] };
    private static DevisEntete Devis(params PoutreLigne[] poutres) => new() { ParPoutres = true, Lignes = [new LigneDevis { DalleId = Guid.NewGuid(), Reference = "D1", Surface = 250, RatioActif = 3, Poutres = [.. poutres] }] };

    [Theory]
    [InlineData(28, 129, 6903.50)]
    [InlineData(27, 125, 6747.50)]
    [InlineData(30, 140, 7310.00)]
    public void Les_trois_poutres_du_classeur(decimal gaine, decimal poids, decimal prix) =>
        Assert.Equal(prix, Poutres.Prix([S(4, 2, gaine)], poids, 2.5m));

    [Fact]
    public void La_gaine_d_un_toron_vaut_2_80_les_autres_3_par_toron()
    {
        Assert.Equal(28m, Poutres.Prix([S(1, 0, 10)], 0, 1));
        Assert.Equal(60m, Poutres.Prix([S(2, 0, 10)], 0, 1));
        Assert.Equal(1500m + 450m, Poutres.Prix([S(15, 1, 10)], 0, 1));
        // Les dalles gardent 3 DH/m pour un toron.
        Assert.Equal(4, Calcul.PrixM2([S(1, 0, 10)], 10, 0, 0));
    }

    [Fact]
    public void La_dalle_vaut_la_somme_de_ses_poutres_sans_surface_ratio_ni_forfait()
    {
        var d = Devis(P(28, 129), P(27, 125), P(30, 140));
        d.Lignes[0].Poutres[0].Longueur = 44; // indicative
        Calcul.Recalculer(d, ParametresDevis.ForfaitsParDefaut(), false, 500, 2.5m);
        var l = d.Lignes[0];
        Assert.Equal(20961.00m, l.MontantHT);
        Assert.Equal((0m, 0, 0m, 0m), (l.Surface, l.PrixM2, d.Forfait, d.SurfaceTotale));
        Assert.Equal((20961.00m, 4192.20m, 25153.20m), (d.NetHT, d.Tva, d.TotalTTC));
        // Sans coefficient donné, le devis garde celui de son calcul.
        Calcul.Recalculer(d, ParametresDevis.ForfaitsParDefaut(), false);
        Assert.Equal(20961.00m, d.TotalHT);
        // Sans poutre, le devis vaut 0 : le type d'ouvrage reste libre.
        var vide = Devis();
        Calcul.Recalculer(vide, [], false, coefficient: 2.5m);
        Assert.Equal(0, vide.TotalHT);
        Assert.True(SuppressionDevis.SansDonnees(vide));
        Assert.False(SuppressionDevis.SansDonnees(d));
    }

    [Fact]
    public void Remise_en_dirhams_sur_la_dalle_plafonnee_a_son_prix()
    {
        var d = Devis(P(28, 129));
        d.Lignes[0].RemiseM2 = 903.50m;
        Calcul.Recalculer(d, [], false, coefficient: 2.5m);
        Assert.Equal((6000.00m, 6000.00m, 903.50m), (d.Lignes[0].MontantNet, d.NetHT, d.RemiseTotale));
        Assert.Empty(Remises.Refus(d));
        d.Lignes[0].RemiseM2 = 7000;
        Assert.Contains("DH dépasse son prix", Assert.Single(Remises.Refus(d)));
        Remises.Ramener(d);
        Assert.Equal((6903.50m, 0m), (d.Lignes[0].RemiseM2, d.NetHT));
    }

    [Fact]
    public void Pre_execution_reprend_les_poutres_et_la_comparaison_porte_sur_poids_ancrages_montant()
    {
        var d = Devis(P(28, 129));
        Calcul.Recalculer(d, [], false, coefficient: 2.5m);
        var dalle = new Progix.SharedKernel.DalleResume(d.Lignes[0].DalleId, "D1", "PH", 250, 0, false);
        var pre = PreExecutions.Initialiser(d, Guid.NewGuid(), [dalle], "x");
        Assert.Equal((6903.50m, 0m), (pre.TotalHT, pre.SurfaceTotale));
        Assert.Empty(ComparaisonExecution.Ecarts(ComparaisonExecution.Comparer(d, pre, [dalle])));

        pre.Lignes[0].Poutres[0].Poids = 139;
        PreExecutions.Recalculer(pre);
        Assert.Equal(129, d.Lignes[0].Poutres[0].Poids); // copie : le devis ne bouge pas
        var c = ComparaisonExecution.Comparer(d, pre, [dalle]);
        Assert.Equal((-10m, -315.00m), (c.Dalles[0].Ecart!.Poids, c.Dalles[0].Ecart!.MontantHT));
        Assert.True(c.Dalles[0].Hausse);
        Assert.Equal([NaturesEcart.Prix, NaturesEcart.Poids], ComparaisonExecution.Ecarts(c).Where(e => e.DalleId != Guid.Empty).Select(e => e.Nature));
    }
}
