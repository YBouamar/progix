using Progix.Modules.Devis.Domain;

namespace Progix.Tests.Devis;

/// <summary>Prix au m² et totaux du devis (Devis/Domain/Calcul.cs).</summary>
public class CalculTests
{
    private static LigneDevis Ligne(decimal surface = 100, decimal ratioActif = 10) => new()
    {
        Surface = surface, RatioActif = ratioActif,
        Systemes = [new SystemeLigne { Torons = 4, Ancrages = 10, Gaine = 200 }],
    };

    /// <summary>Grille de l'exemple métier : de 0 à 100 m² = 120, de 101 à 2 000 m² = 100, au-delà = 90 (DH/m²).</summary>
    private static readonly List<TrancheForfait> Grille =
        [new() { APartirDe = 2001, Prix = 90 }, new() { APartirDe = 0, Prix = 120 }, new() { APartirDe = 101, Prix = 100 }];

    private static readonly List<TrancheForfait> Simple = [new() { APartirDe = 0, Prix = 100 }];

    [Theory]
    [InlineData(0, 120)]
    [InlineData(100, 120)]
    [InlineData(100.5, 120)]
    [InlineData(101, 100)]
    [InlineData(2000, 100)]
    [InlineData(2001, 90)]
    [InlineData(50000, 90)]
    public void Forfait_selon_la_tranche_de_surface_totale(decimal surface, decimal attendu) =>
        Assert.Equal(attendu, Calcul.Forfait(Grille, surface));

    [Fact]
    public void Grille_vide_donne_la_grille_d_origine()
    {
        Assert.Equal(100, Calcul.Forfait([], 9999));
        Assert.Equal(85, Calcul.Forfait([], 10000));
    }

    [Fact]
    public void Prix_au_m2_partie_entiere_plus_un()
    {
        // (10 × 100 × 4 + 200 × 3 × 4) / 100 = 64 ; 10 × 12 × 1,05 = 126 ; 64 + 126 + 100 = 290, d'où 291.
        Assert.Equal(291, Calcul.PrixM2(Ligne(), 100));
    }

    [Fact]
    public void Prix_au_m2_nul_sans_surface() => Assert.Equal(0, Calcul.PrixM2(Ligne(surface: 0), 100));

    [Fact]
    public void Recalculer_applique_remise_et_tva()
    {
        var d = new DevisEntete { Lignes = [Ligne()] };
        d.Lignes[0].RemiseM2 = 10;
        Calcul.Recalculer(d, Simple, exonereTva: false);
        Assert.Equal(100, d.SurfaceTotale);
        Assert.Equal(100, d.Forfait);
        Assert.Equal(29100, d.TotalHT);
        Assert.Equal(1000, d.RemiseTotale);
        Assert.Equal(28100, d.NetHT);
        Assert.Equal(5620, d.Tva);
        Assert.Equal(33720, d.TotalTTC);
    }

    [Fact]
    public void Client_exonere_tva_a_zero()
    {
        var d = new DevisEntete { Lignes = [Ligne()] };
        Calcul.Recalculer(d, Simple, exonereTva: true);
        Assert.True(d.ExonereTva);
        Assert.Equal(0, d.Tva);
        Assert.Equal(d.NetHT, d.TotalTTC);
    }

    [Fact]
    public void Remise_plafonnee_au_total_ht()
    {
        var d = new DevisEntete { Lignes = [Ligne()] };
        d.Lignes[0].RemiseM2 = 100000;
        Calcul.Recalculer(d, Simple, exonereTva: false);
        Assert.Equal(d.TotalHT, d.RemiseTotale);
        Assert.Equal(0, d.TotalTTC);
    }

    [Fact]
    public void Toutes_les_dalles_prennent_le_forfait_de_la_surface_totale()
    {
        // Deux dalles de 60 m² : 120 m² au total, donc 100 DH/m² pour chacune, et non 120.
        var d = new DevisEntete { Lignes = [Ligne(surface: 60, ratioActif: 0), Ligne(surface: 60, ratioActif: 0)] };
        Calcul.Recalculer(d, Grille, exonereTva: false);
        Assert.Equal(100, d.Forfait);
        Assert.All(d.Lignes, l => Assert.Equal(Calcul.PrixM2(l, 100), l.PrixM2));
    }

    [Fact]
    public void Un_forfait_propre_au_projet_remplace_la_grille()
    {
        // 120 m² : la grille donnerait 100 DH/m², le projet impose 85.
        var d = new DevisEntete { Lignes = [Ligne(surface: 60, ratioActif: 0), Ligne(surface: 60, ratioActif: 0)] };
        Calcul.Recalculer(d, Grille, exonereTva: false, forfaitPropre: 85);
        Assert.Equal(85, d.Forfait);
        Assert.All(d.Lignes, l => Assert.Equal(Calcul.PrixM2(l, 85), l.PrixM2));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Sans_forfait_propre_ou_a_zero_la_grille_s_applique(int? propre)
    {
        var d = new DevisEntete { Lignes = [Ligne(surface: 120, ratioActif: 0)] };
        Calcul.Recalculer(d, Grille, exonereTva: false, forfaitPropre: propre);
        Assert.Equal(100, d.Forfait);
    }

    [Fact]
    public void Echeance_du_devis_selon_la_duree_de_validite()
    {
        var d = new DevisEntete { DateDevis = new DateOnly(2026, 10, 1), DureeValidite = 30 };
        Assert.Equal(new DateOnly(2026, 10, 31), d.Echeance);
    }

    [Fact]
    public void Prix_libre_garde_le_prix_saisi_sans_forfait()
    {
        // Activité hors post-tension : 145,50 DH/m² saisis sur 40 m², 120 DH/m² sur 10 m² ; ni forfait ni formule.
        var d = new DevisEntete { PrixLibre = true, Lignes = [new() { Surface = 40, PrixM2 = 145.50m }, new() { Surface = 10, PrixM2 = 120 }] };
        Calcul.Recalculer(d, Grille, exonereTva: false, forfaitPropre: 85);
        Assert.Equal(0, d.Forfait);
        Assert.Equal(145.50m, d.Lignes[0].PrixM2);
        Assert.Equal(5820m, d.Lignes[0].MontantHT);
        Assert.Equal(7020m, d.TotalHT);
        Assert.Equal(1404m, d.Tva);
        Assert.Equal(8424m, d.TotalTTC);
    }

    [Fact]
    public void Prix_libre_par_unite_et_remise_sur_les_lignes_au_m2()
    {
        // Service : 40 m² à 100 DH, un forfait de 5 000 DH et 12 ml à 250 DH ; remise de 10 DH/m² sur les seules lignes au m².
        var d = new DevisEntete
        {
            PrixLibre = true, RemiseM2 = 10,
            Lignes =
            [
                new() { Surface = 40, PrixM2 = 100 },
                new() { Surface = 120, PrixM2 = 5000, Unite = UnitesLigne.Forfait, Quantite = 1 },
                new() { Surface = 80, PrixM2 = 250, Unite = UnitesLigne.Ml, Quantite = 12 },
            ],
        };
        Calcul.Recalculer(d, [], exonereTva: false);
        Assert.Equal(40, d.SurfaceTotale);
        Assert.Equal([4000m, 5000m, 3000m], d.Lignes.Select(l => l.MontantHT));
        Assert.Equal(12000m, d.TotalHT);
        Assert.Equal(400m, d.RemiseTotale);
        Assert.Equal(11600m, d.NetHT);
    }

    [Theory]
    [InlineData(TypesRemise.Pourcentage, 10, 1200)]
    [InlineData(TypesRemise.Montant, 500, 500)]
    [InlineData(TypesRemise.Montant, 50000, 12000)]
    public void Remise_en_pourcentage_ou_montant_sur_le_total(string type, double valeur, double attendue)
    {
        var d = new DevisEntete { PrixLibre = true, RemiseType = type, RemiseValeur = (decimal)valeur, Lignes = [new() { Surface = 40, PrixM2 = 100 }, new() { Surface = 1, PrixM2 = 8000, Unite = UnitesLigne.Forfait, Quantite = 1 }] };
        Calcul.Recalculer(d, [], exonereTva: false);
        Assert.Equal(12000m, d.TotalHT);
        Assert.Equal((decimal)attendue, d.RemiseTotale);
        Assert.Equal(12000m - (decimal)attendue, d.NetHT);
    }
}
