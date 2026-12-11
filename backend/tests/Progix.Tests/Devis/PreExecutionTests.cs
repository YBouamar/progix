using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Devis;

/// <summary>Pré-exécution : chiffrage refait après le devis validé, avec le forfait du devis, et comparé à lui dalle par dalle.</summary>
public class PreExecutionTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    private static DevisEntete DevisValide()
    {
        var d = new DevisEntete
        {
            Numero = "DEV-00012-2026", Version = 2, Etat = EtatsDevis.Valide, Forfait = 160,
            Lignes =
            [
                new LigneDevis { DalleId = A, Reference = "D1", Surface = 100, RatioActif = 4, Systemes = [new SystemeLigne { Torons = 4, Ancrages = 10, Gaine = 200 }] },
                new LigneDevis { DalleId = B, Reference = "D2", Surface = 50, RatioActif = 3 },
            ],
        };
        foreach (var l in d.Lignes) { l.PrixM2 = Calcul.PrixM2(l, d.Forfait); l.MontantHT = l.PrixM2 * l.Surface; }
        d.TotalHT = d.Lignes.Sum(l => l.MontantHT);
        return d;
    }

    private static DalleResume[] Dalles(params (Guid Id, string Ref, decimal Surface)[] x) => x.Select(d => new DalleResume(d.Id, d.Ref, "RDC", d.Surface)).ToArray();

    [Fact]
    public void Elle_reprend_les_ratios_et_systemes_du_devis_et_son_forfait()
    {
        var p = PreExecutions.Initialiser(DevisValide(), Guid.NewGuid(), Dalles((A, "D1", 100), (B, "D2", 50)), "ing");
        Assert.Equal(160, p.Forfait);
        var a = p.Lignes.Single(l => l.DalleId == A);
        Assert.Equal(4, a.RatioActif);
        Assert.Equal(10, a.Systemes.Single().Ancrages);
        // Mêmes quantités, même forfait : aucun écart avec le devis.
        Assert.All(PreExecutions.Ecarts(p, DevisValide().Lignes), e => Assert.Equal(0, e.Ecart));
        Assert.Equal(DevisValide().TotalHT, p.TotalHT);
    }

    [Fact]
    public void Le_forfait_reste_celui_du_devis_meme_si_la_surface_change()
    {
        var p = PreExecutions.Initialiser(DevisValide(), Guid.NewGuid(), Dalles((A, "D1", 100), (B, "D2", 50)), "ing");
        PreExecutions.Synchroniser(p, Dalles((A, "D1", 400), (B, "D2", 50)));
        PreExecutions.Recalculer(p);
        var a = p.Lignes.Single(l => l.DalleId == A);
        // (10×100×4 + 200×3×4) / 400 + 4×12×1,05 + 160 = 16 + 50,4 + 160 = 226,4 → 227.
        Assert.Equal(227, a.PrixM2);
        Assert.Equal(227 * 400m, a.MontantHT);
    }

    [Fact]
    public void Une_dalle_ajoutee_apres_le_devis_part_a_zero_et_compte_entierement_en_ecart_negatif()
    {
        var p = PreExecutions.Initialiser(DevisValide(), Guid.NewGuid(), Dalles((A, "D1", 100), (B, "D2", 50), (C, "D3", 20)), "ing");
        var c = p.Lignes.Single(l => l.DalleId == C);
        Assert.Equal(0, c.RatioActif);
        Assert.Empty(c.Systemes);
        var e = PreExecutions.Ecarts(p, DevisValide().Lignes).Single(x => x.DalleId == C);
        Assert.Null(e.MontantDevis);
        Assert.Equal(-c.MontantHT, e.Ecart);
    }

    [Fact]
    public void Une_dalle_retiree_du_projet_sort_de_la_pre_execution()
    {
        var p = PreExecutions.Initialiser(DevisValide(), Guid.NewGuid(), Dalles((A, "D1", 100), (B, "D2", 50)), "ing");
        PreExecutions.Synchroniser(p, Dalles((A, "D1A", 100)));
        Assert.Single(p.Lignes);
        Assert.Equal("D1A", p.Lignes[0].Reference);
    }

    [Fact]
    public void Un_ratio_actif_plus_fort_que_le_devis_donne_un_ecart_negatif()
    {
        var p = PreExecutions.Initialiser(DevisValide(), Guid.NewGuid(), Dalles((A, "D1", 100), (B, "D2", 50)), "ing");
        p.Lignes.Single(l => l.DalleId == B).RatioActif = 5;
        PreExecutions.Recalculer(p);
        var e = PreExecutions.Ecarts(p, DevisValide().Lignes).Single(x => x.DalleId == B);
        // 3 → 5 kg/m² : + 2 × 12 × 1,05 = + 25,2 DH/m² (prix 198 → 224) sur 50 m².
        Assert.Equal(-26 * 50m, e.Ecart);
    }

    [Fact]
    public void Les_exports_ADAPT_de_la_pre_execution_remplacent_ratios_et_cables_et_un_devis_plus_cher_donne_un_ecart_positif()
    {
        var p = PreExecutions.Initialiser(DevisValide(), Guid.NewGuid(), Dalles((A, "D1", 100), (B, "D2", 50)), "ing");
        var a = p.Lignes.Single(l => l.DalleId == A);
        // PTTotal seul : ratio actif et câbles repris, ratio passif inchangé.
        Assert.True(PreExecutions.ReprendreAdapt(a, new AdaptResume(3, 99, [new SystemeAdaptResume(4, 8, 150)], AvecPt: true, AvecRebar: false)));
        Assert.Equal(3, a.RatioActif);
        Assert.Equal(0, a.RatioPassif);
        Assert.Equal((8m, 150m), (a.Systemes.Single().Ancrages, a.Systemes.Single().Gaine));
        Assert.False(PreExecutions.ReprendreAdapt(p.Lignes.Single(l => l.DalleId == B), null));
        PreExecutions.Recalculer(p);
        Assert.True(PreExecutions.Ecarts(p, DevisValide().Lignes).Single(x => x.DalleId == A).Ecart > 0);
    }
}
