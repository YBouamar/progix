using Progix.Modules.Negoce.Domain;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Negoce;

/// <summary>Lot 3 BECOMAR, étape 1 : déclarations de production, rebut et fonctions de l'usine.</summary>
public class ProductionTests
{
    [Fact]
    public void La_production_entre_dans_le_stock_de_BECOMAR() => Assert.Equal(Entites.Bbr, Production.Entite);

    [Theory]
    [InlineData(100, 0, null)]
    [InlineData(0, 5, null)]
    [InlineData(0, 0, "Indiquez la quantité produite")]
    [InlineData(-1, 5, "négatives")]
    public void Les_quantites_sont_controlees(decimal bonne, decimal rebut, string? attendu)
    {
        var refus = Production.Refus(bonne, rebut);
        if (attendu is null) Assert.Null(refus); else Assert.Contains(attendu, refus);
    }

    [Fact]
    public void Le_numero_de_lot_est_automatique_code_date_et_rang() =>
        Assert.Equal("HOU-16-261211-2", Production.NumeroLot("HOU-16", new DateOnly(2026, 12, 11), 2));

    [Fact]
    public void Le_taux_de_rebut_est_la_part_du_rebut_dans_la_production_totale()
    {
        Assert.Equal(5m, Production.Taux(950, 50));
        Assert.Equal(33.3m, Production.Taux(2, 1));
        Assert.Null(Production.Taux(0, 0));
    }

    [Fact]
    public void Le_taux_mensuel_regroupe_par_article_et_par_mois_sans_les_declarations_annulees()
    {
        var hourdis = Guid.NewGuid();
        DeclarationProduction D(int mois, decimal bonne, decimal rebut, bool annule = false) =>
            new() { ArticleId = hourdis, Designation = "Hourdis 16", DateProduction = new DateOnly(2026, mois, 3), QuantiteBonne = bonne, QuantiteRebut = rebut, Annule = annule };
        var taux = Production.TauxParMois([D(11, 900, 100), D(11, 1000, 0), D(11, 500, 500, annule: true), D(12, 90, 10)]);
        Assert.Equal(2, taux.Count);
        Assert.Equal((1900m, 100m, 5m), (taux[0].Bonne, taux[0].Rebut, taux[0].Taux!.Value));
        Assert.Equal((12, 10m), (taux[1].Mois, taux[1].Taux!.Value));
    }

    [Fact]
    public void Les_trois_fonctions_de_l_usine_arrivent_avec_la_version_4()
    {
        Assert.True(Droits.VersionCatalogue >= 4);
        foreach (var r in new[] { Roles.ResponsableProduction, Roles.ResponsableQualite, Roles.Magasinier })
        {
            Assert.Equal(4, Droits.FonctionsAjoutees[r]);
            Assert.NotNull(Roles.Find(r));
        }
        var rp = Droits.Origine(Roles.ResponsableProduction);
        Assert.Equal(Droits.Modification, rp.Niveau(Droits.ProductionDeclarations));
        Assert.Equal(Droits.Autorise, rp.Niveau(Droits.ProductionAnnulation));
        Assert.Equal(Droits.Consultation, Droits.Origine(Roles.ResponsableQualite).Niveau(Droits.ProductionDeclarations));
        // Le magasinier a les droits du gestionnaire de stock sur le négoce.
        foreach (var f in Droits.Catalogue.Where(f => f.Groupe == Droits.GroupeNegoce))
            Assert.Equal(Droits.Origine(Roles.GestionnaireStock).Niveau(f.Code), Droits.Origine(Roles.Magasinier).Niveau(f.Code));
    }

    [Fact]
    public void Les_chemins_de_la_production_relevent_de_leurs_fonctionnalites()
    {
        Assert.Equal(Droits.ProductionDeclarations, ControleDroits.Resoudre("POST", "/api/negoce/production/declarations")!.Value.Fonctionnalite);
        Assert.Equal(Droits.ProductionLignes, ControleDroits.Resoudre("POST", "/api/negoce/production/lignes")!.Value.Fonctionnalite);
        // La liste des lignes se lit avec la consultation des déclarations (formulaire de déclaration).
        Assert.Equal(Droits.ProductionDeclarations, ControleDroits.Resoudre("GET", "/api/negoce/production/lignes")!.Value.Fonctionnalite);
    }
}

/// <summary>Lot 3 BECOMAR, étape 2 : essais du laboratoire sur les lots.</summary>
public class EssaisTests
{
    private static TypeEssai T(decimal? min, decimal? max, params Guid[] categories) => new() { Nom = "Essai", Minimum = min, Maximum = max, CategorieIds = [.. categories] };

    [Theory]
    [InlineData(25.0, null, 30.0, true)]
    [InlineData(25.0, null, 24.9, false)]
    [InlineData(-5.0, 5.0, 5.0, true)]
    [InlineData(-5.0, 5.0, -6.0, false)]
    [InlineData(null, 10.0, 10.1, false)]
    public void Avec_des_bornes_la_conformite_se_calcule(double? min, double? max, double valeur, bool attendu)
    {
        var (conforme, refus) = Essais.Evaluer(T((decimal?)min, (decimal?)max), (decimal)valeur, conformeSaisi: !attendu);
        Assert.Null(refus);
        Assert.Equal(attendu, conforme);
    }

    [Fact]
    public void Avec_des_bornes_la_valeur_est_obligatoire() => Assert.Contains("obligatoire", Essais.Evaluer(T(25, null), null, true).Refus);

    [Fact]
    public void Sans_borne_le_laboratoire_dit_si_c_est_conforme()
    {
        Assert.Equal(false, Essais.Evaluer(T(null, null), null, false).Conforme);
        Assert.Contains("Indiquez", Essais.Evaluer(T(null, null), 3, null).Refus);
    }

    [Fact]
    public void Un_type_sans_categorie_s_applique_a_tout_article()
    {
        var hourdis = Guid.NewGuid();
        Assert.True(Essais.SAppliqueA(T(null, null), Guid.NewGuid()));
        Assert.True(Essais.SAppliqueA(T(null, null, hourdis), hourdis));
        Assert.False(Essais.SAppliqueA(T(null, null, hourdis), Guid.NewGuid()));
    }

    [Fact]
    public void Un_lot_est_non_conforme_des_qu_un_essai_actif_l_est()
    {
        Assert.Equal(Essais.SansEssai, Essais.Statut([]));
        Assert.Equal(Essais.Conforme, Essais.Statut([new EssaiLot { Conforme = true }, new EssaiLot { Conforme = false, Annule = true }]));
        Assert.Equal(Essais.NonConforme, Essais.Statut([new EssaiLot { Conforme = true }, new EssaiLot { Conforme = false }]));
    }

    [Fact]
    public void La_liste_de_depart_a_des_bornes_coherentes() =>
        Assert.All(Essais.Depart, t => Assert.True(t.Min is null || t.Max is null || t.Min <= t.Max));
}
