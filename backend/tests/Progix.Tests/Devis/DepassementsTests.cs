using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Devis;

/// <summary>Dépassement du devis en pré-exécution (2026-12-25) : ratio passif et ancrages comparés, accord exigé avant l'exécution.</summary>
public class DepassementsTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();
    private static readonly DateTime T0 = new(2026, 12, 25, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DalleResume[] Dalles = [new(A, "D1", "RDC", 100), new(B, "D2", "R+1", 50)];

    private static DevisEntete DevisValide(decimal passifA = 5, decimal passifB = 8)
    {
        var d = new DevisEntete
        {
            Etat = EtatsDevis.Valide, Forfait = 100,
            Lignes =
            [
                new LigneDevis { DalleId = A, Surface = 100, RatioActif = 4, RatioPassif = passifA, Systemes = [new() { Torons = 4, Ancrages = 10, Gaine = 200 }, new() { Torons = 7, Ancrages = 2, Gaine = 40 }] },
                new LigneDevis { DalleId = B, Surface = 50, RatioActif = 3, RatioPassif = passifB, Systemes = [new() { Torons = 4, Ancrages = 6, Gaine = 60 }] },
            ],
        };
        foreach (var l in d.Lignes) { l.PrixM2 = Calcul.PrixM2(l, d.Forfait); l.MontantHT = l.PrixM2 * l.Surface; }
        return d;
    }

    private static ComparaisonProjet Comparer(DevisEntete devis, Action<PreExecution> changer, DalleResume[]? dalles = null)
    {
        var pre = PreExecutions.Initialiser(devis, Guid.NewGuid(), dalles ?? Dalles, "ing");
        changer(pre);
        PreExecutions.Recalculer(pre);
        return ComparaisonExecution.Comparer(devis, pre, dalles ?? Dalles);
    }

    private static LignePreExecution Ligne(PreExecution p, Guid dalle) => p.Lignes.Single(l => l.DalleId == dalle);
    private static ComparaisonDalle Dalle(ComparaisonProjet c, Guid id) => c.Dalles.Single(d => d.DalleId == id);

    [Fact]
    public void Ratio_passif_compare_devis_moins_pre_execution_sans_etre_releve_ni_changer_le_prix()
    {
        var c = Comparer(DevisValide(), p => Ligne(p, A).RatioPassif = 6.5m);
        var a = Dalle(c, A);
        Assert.Equal((5m, 6.5m, -1.5m), (a.Devis!.RatioPassif, a.PreExecution!.RatioPassif, a.Ecart!.RatioPassif));
        Assert.Equal(0, a.Ecart.MontantHT);
        Assert.False(a.Hausse);
        Assert.Empty(ComparaisonExecution.Ecarts(c));
        // Total pondéré par la surface : (5 × 100 + 8 × 50) / 150 contre (6,5 × 100 + 8 × 50) / 150.
        Assert.Equal((6m, 7m), (c.TotalDevis!.RatioPassif, c.TotalPreExecution!.RatioPassif));
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(5, 0)]
    public void Un_ratio_passif_a_zero_d_un_cote_n_est_pas_un_ecart_et_sort_du_total(int devis, int pre)
    {
        var c = Comparer(DevisValide(passifA: devis), p => Ligne(p, A).RatioPassif = pre);
        Assert.Equal(0, Dalle(c, A).Ecart!.RatioPassif);
        // Seule la dalle B est connue des deux côtés.
        Assert.Equal((8m, 8m), (c.TotalDevis!.RatioPassif, c.TotalPreExecution!.RatioPassif));
        Assert.Equal(0, c.EcartTotal!.RatioPassif);
        // Connu nulle part : aucun total, aucun écart.
        var sans = Comparer(DevisValide(0, 0), p => Ligne(p, A).RatioPassif = 6);
        Assert.Equal((0m, 0m), (sans.TotalDevis!.RatioPassif, sans.EcartTotal!.RatioPassif));
    }

    [Fact]
    public void Ancrages_compares_au_total_et_par_type_qui_differe()
    {
        var c = Comparer(DevisValide(), p => Ligne(p, A).Systemes = [new() { Torons = 4, Ancrages = 14, Gaine = 200 }, new() { Torons = 7, Ancrages = 2, Gaine = 40 }, new() { Torons = 5, Ancrages = 1 }]);
        var a = Dalle(c, A);
        Assert.Equal((12m, 17m, -5m), (a.Devis!.Ancrages, a.PreExecution!.Ancrages, a.Ecart!.Ancrages));
        Assert.Equal([new EcartAncrages(4, 10, 14), new EcartAncrages(5, 0, 1)], a.AncragesQuiDifferent);
        Assert.Empty(Dalle(c, B).AncragesQuiDifferent);
        Assert.Equal((18m, 23m), (c.TotalDevis!.Ancrages, c.TotalPreExecution!.Ancrages));
        Assert.Equal([new EcartAncrages(4, 16, 20), new EcartAncrages(5, 0, 1)], c.AncragesQuiDifferent);
    }

    [Fact]
    public void Meme_nombre_d_ancrages_mais_d_autres_types_l_ecart_se_voit_par_type()
    {
        var c = Comparer(DevisValide(), p => Ligne(p, B).Systemes = [new() { Torons = 5, Ancrages = 6, Gaine = 60 }]);
        Assert.Equal(0, Dalle(c, B).Ecart!.Ancrages);
        Assert.Equal([new EcartAncrages(4, 6, 0), new EcartAncrages(5, 0, 6)], Dalle(c, B).AncragesQuiDifferent);
    }

    [Fact]
    public void Ancrages_doubles_les_ancrages_se_comptent_les_torons_se_divisent()
    {
        var dalles = new[] { Dalles[0] with { DoublerAncrages = true }, Dalles[1] };
        var a = Dalle(Comparer(DevisValide(), p => Ligne(p, A).Systemes[0].Ancrages = 12, dalles), A);
        // 12 ancrages au devis : (10 × 4 + 2 × 7) / 2 = 27 torons ; 14 en pré-exécution : 31.
        Assert.Equal((-2m, -4), (a.Ecart!.Ancrages, a.Ecart.Torons));
        Assert.Equal([new EcartAncrages(4, 10, 12)], a.AncragesQuiDifferent);
    }

    private static AccordDepassement Accord(ComparaisonDalle d, DateTime le) =>
        new() { DalleId = d.DalleId, MontantDevis = d.Devis!.MontantHT, MontantPreExecution = d.PreExecution!.MontantHT, ValidePar = "ra", CreatedAt = le };

    [Fact]
    public void Seule_la_dalle_plus_chere_est_a_valider_jusqu_a_l_accord()
    {
        var c = Comparer(DevisValide(), p => { Ligne(p, A).RatioActif = 6; Ligne(p, B).RatioActif = 2; });
        Assert.Equal([A], Depassements.AValider(c, []));
        Assert.Empty(Depassements.AValider(c, [Accord(Dalle(c, A), T0)]));
        // L'accord d'une dalle n'en couvre pas une autre.
        Assert.Equal([A], Depassements.AValider(c, [new AccordDepassement { DalleId = B, MontantDevis = Dalle(c, A).Devis!.MontantHT, MontantPreExecution = Dalle(c, A).PreExecution!.MontantHT }]));
    }

    [Fact]
    public void L_accord_ne_vaut_que_pour_ses_montants_des_deux_cotes()
    {
        var c = Comparer(DevisValide(), p => Ligne(p, A).RatioActif = 6);
        var accord = Accord(Dalle(c, A), T0);
        var plus = Comparer(DevisValide(), p => Ligne(p, A).RatioActif = 7);
        Assert.Equal([A], Depassements.AValider(plus, [accord]));
        // Même une hausse moindre redemande un accord.
        Assert.Equal([A], Depassements.AValider(Comparer(DevisValide(), p => Ligne(p, A).RatioActif = 5), [accord]));
        accord.MontantDevis -= 1;
        Assert.Equal([A], Depassements.AValider(c, [accord]));
        // Le dernier accord fait foi.
        Assert.Empty(Depassements.AValider(plus, [accord, Accord(Dalle(plus, A), T0.AddHours(1))]));
        Assert.Equal([A], Depassements.AValider(plus, [Accord(Dalle(plus, A), T0), new AccordDepassement { DalleId = A, CreatedAt = T0.AddHours(1) }]));
    }

    [Fact]
    public void Dalle_absente_d_un_cote_ou_sans_pre_execution_rien_a_valider()
    {
        var c = Guid.NewGuid();
        var trois = Comparer(DevisValide(), p => { var l = Ligne(p, c); l.RatioActif = 9; }, [.. Dalles, new DalleResume(c, "D3", "R+2", 80)]);
        Assert.Empty(Depassements.AValider(trois, []));
        Assert.Empty(Depassements.AValider(ComparaisonExecution.Comparer(DevisValide(), null, Dalles), []));
    }

    [Fact]
    public void Validation_refusee_sur_des_montants_perimes_ou_sans_depassement_et_sans_citer_de_montant()
    {
        var c = Comparer(DevisValide(), p => Ligne(p, A).RatioActif = 6);
        var a = Dalle(c, A);
        Assert.Null(Depassements.RefusValider(a, a.Devis!.MontantHT, a.PreExecution!.MontantHT));
        Assert.Contains("ont changé", Depassements.RefusValider(a, a.Devis.MontantHT, a.PreExecution.MontantHT - 1));
        Assert.Contains("ont changé", Depassements.RefusValider(a, a.Devis.MontantHT + 1, a.PreExecution.MontantHT));
        var b = Dalle(c, B);
        var refus = Depassements.RefusValider(b, b.Devis!.MontantHT, b.PreExecution!.MontantHT);
        Assert.Contains("ne dépasse pas", refus);
        Assert.StartsWith("R+1", refus);
        Assert.NotNull(Depassements.RefusValider(null, 1, 2));
    }
}
