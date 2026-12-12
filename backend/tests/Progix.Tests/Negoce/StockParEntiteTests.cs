using Progix.Modules.Negoce.Application;
using Progix.SharedKernel;

namespace Progix.Tests.Negoce;

/// <summary>Un stock par entité (décidé le 2026-12-11) : chaque société a ses quantités, son coût moyen et son seuil.</summary>
public class StockParEntiteTests
{
    [Fact]
    public void Chaque_entite_emettrice_tient_un_stock()
    {
        Assert.Equal([Entites.Apt, Entites.Bbr], GestionStock.Entites);
        Assert.True(GestionStock.EntiteValide(Entites.Apt));
        Assert.True(GestionStock.EntiteValide(Entites.Bbr));
        Assert.False(GestionStock.EntiteValide("XYZ"));
        Assert.False(GestionStock.EntiteValide(null));
    }

    [Theory]
    [InlineData(10, 10, true)]
    [InlineData(9, 10, true)]
    [InlineData(11, 10, false)]
    [InlineData(0, 0, false)]
    [InlineData(-2, 0, false)]
    public void Le_seuil_d_alerte_se_lit_dans_l_entite(decimal quantite, decimal seuil, bool attendu) =>
        Assert.Equal(attendu, new StockEntite(Entites.Bbr, quantite, 5m, seuil).SousSeuil);

    [Fact]
    public void La_valeur_est_celle_du_cout_moyen_de_l_entite()
    {
        var apt = new StockEntite(Entites.Apt, 12m, 62.5m, 0);
        var bbr = new StockEntite(Entites.Bbr, 12m, 58m, 0);
        Assert.Equal(750m, apt.Valeur);
        Assert.Equal(696m, bbr.Valeur);
    }
}
