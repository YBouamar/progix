using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Fabrication des zones des autres activités (lot 4, étape 4) : quantités prévues, lots rattachés, couverture.</summary>
public class FabricationZoneTests
{
    private static readonly Guid Dalle = Guid.NewGuid(), A = Guid.NewGuid(), B = Guid.NewGuid();

    private static LotProduction Lot(string statut = "conforme", Guid? article = null, decimal bonne = 100) =>
        new(Guid.NewGuid(), "DAL-20-261210-1", article ?? A, "DAL-20", "Dalle alvéolée 20", "m²", new DateOnly(2026, 12, 10), bonne, statut);

    private static BesoinZone Besoin(Guid article, decimal q) => new() { DalleId = Dalle, ArticleId = article, Designation = "Dalle alvéolée 20", Unite = "m²", Quantite = q };
    private static LotZone Pris(Guid article, decimal q) => new() { DalleId = Dalle, ArticleId = article, Quantite = q };

    [Fact]
    public void Sans_quantite_prevue_la_zone_n_est_pas_couverte() => Assert.False(FabricationZone.Couverte([], [Pris(A, 50)]));

    [Fact]
    public void Couverte_quand_chaque_article_prevu_est_couvert()
    {
        List<BesoinZone> besoins = [Besoin(A, 60), Besoin(B, 10)];
        Assert.False(FabricationZone.Couverte(besoins, [Pris(A, 40), Pris(A, 20)]));
        Assert.True(FabricationZone.Couverte(besoins, [Pris(A, 40), Pris(A, 20), Pris(B, 10)]));
    }

    [Theory]
    [InlineData("non_conforme")]
    [InlineData("sans_essai")]
    public void Seul_un_lot_conforme_se_rattache(string statut) =>
        Assert.Contains("seul un lot conforme", FabricationZone.RefusRattachement(Lot(statut), [A], Besoin(A, 60), 0, 100, 10));

    [Fact]
    public void Article_hors_activite_refuse() =>
        Assert.Contains("n'est pas un article", FabricationZone.RefusRattachement(Lot(article: B), [A], Besoin(B, 60), 0, 100, 10));

    [Fact]
    public void Quantite_prevue_exigee_avant_le_rattachement() =>
        Assert.Contains("quantité prévue", FabricationZone.RefusRattachement(Lot(), [A], null, 0, 100, 10));

    [Fact]
    public void Ni_plus_que_le_libre_du_lot_ni_plus_que_le_reste_a_couvrir()
    {
        Assert.Contains("plus que 30", FabricationZone.RefusRattachement(Lot(), [A], Besoin(A, 60), 0, 30, 40));
        Assert.Contains("ne reste que 20", FabricationZone.RefusRattachement(Lot(), [A], Besoin(A, 60), 40, 100, 25));
        Assert.Contains("déjà couverte", FabricationZone.RefusRattachement(Lot(), [A], Besoin(A, 60), 60, 100, 1));
        Assert.Null(FabricationZone.RefusRattachement(Lot(), [A], Besoin(A, 60), 40, 100, 20));
    }

    [Fact]
    public void Quantite_prevue_jamais_sous_le_rattache()
    {
        Assert.NotNull(FabricationZone.RefusBesoin("Dalle", "m²", 30, 40));
        Assert.Null(FabricationZone.RefusBesoin("Dalle", "m²", 40, 40));
        Assert.Equal(60, FabricationZone.Disponible(100, 40));
        Assert.Equal(0, FabricationZone.Disponible(100, 120));
    }
}
