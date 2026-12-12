using Progix.Modules.Negoce.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Negoce;

/// <summary>
/// Les tendons dans le stock (décidé le 2026-12-12) : une commande usine consomme exactement son contenu dans le stock de l'entité de son projet ;
/// chaque envoi, modification, annulation ou changement d'entité ne fait bouger que l'écart.
/// </summary>
public class ConsommationCommandeTests
{
    private static readonly Guid Toron = Guid.NewGuid(), Ancrage = Guid.NewGuid(), Gaine = Guid.NewGuid();
    private static readonly (string, Guid, decimal)[] Rien = [];

    private static Dictionary<Guid, decimal> Voulu(params (Guid Article, decimal Quantite)[] l) => l.ToDictionary(x => x.Article, x => x.Quantite);

    [Fact]
    public void Le_premier_envoi_sort_tout_le_contenu()
    {
        var e = ConsommationCommande.Ecarts(Rien, Entites.Apt, Voulu((Toron, 1.4568m), (Ancrage, 24)));
        Assert.Equal(2, e.Count);
        Assert.All(e, x => Assert.Equal(Entites.Apt, x.Entite));
        Assert.Equal(1.4568m, e.Single(x => x.ArticleId == Toron).Quantite);
        Assert.Equal(24m, e.Single(x => x.ArticleId == Ancrage).Quantite);
    }

    [Fact]
    public void Une_commande_inchangee_ne_bouge_pas_le_stock() =>
        Assert.Empty(ConsommationCommande.Ecarts([(Entites.Apt, Toron, 1.4568m), (Entites.Apt, Ancrage, 24m)], Entites.Apt, Voulu((Toron, 1.4568m), (Ancrage, 24))));

    [Fact]
    public void Une_modification_ne_sort_ou_ne_rend_que_la_difference()
    {
        var e = ConsommationCommande.Ecarts([(Entites.Apt, Toron, 1.4568m), (Entites.Apt, Ancrage, 24m)], Entites.Apt, Voulu((Toron, 1.5m), (Ancrage, 20), (Gaine, 130)));
        Assert.Equal(-4m, e.Single(x => x.ArticleId == Ancrage).Quantite);
        Assert.Equal(0.0432m, e.Single(x => x.ArticleId == Toron).Quantite);
        Assert.Equal(130m, e.Single(x => x.ArticleId == Gaine).Quantite);
        // Les retours passent avant les sorties : le stock rendu peut servir à la sortie qui suit.
        Assert.True(e[0].Quantite < 0);
    }

    [Fact]
    public void L_annulation_rend_tout_au_stock()
    {
        var e = ConsommationCommande.Ecarts([(Entites.Apt, Toron, 1.2m), (Entites.Apt, Toron, 0.3m), (Entites.Apt, Ancrage, 24m)], Entites.Apt, Voulu());
        Assert.Equal(-1.5m, e.Single(x => x.ArticleId == Toron).Quantite);
        Assert.Equal(-24m, e.Single(x => x.ArticleId == Ancrage).Quantite);
    }

    [Fact]
    public void Un_projet_qui_change_d_entite_rend_le_stock_a_l_ancienne_et_consomme_dans_la_nouvelle()
    {
        var e = ConsommationCommande.Ecarts([(Entites.Apt, Ancrage, 24m)], Entites.Bbr, Voulu((Ancrage, 24)));
        Assert.Equal(-24m, e.Single(x => x.Entite == Entites.Apt).Quantite);
        Assert.Equal(24m, e.Single(x => x.Entite == Entites.Bbr).Quantite);
    }

    [Fact]
    public void Un_ecart_plus_petit_que_la_precision_est_ignore() =>
        Assert.Empty(ConsommationCommande.Ecarts([(Entites.Apt, Toron, 1.45680m)], Entites.Apt, Voulu((Toron, 1.45684m))));

    [Theory]
    [InlineData(1234.56, 1.4568)]
    [InlineData(1000, 1.18)]
    [InlineData(0.5, 0.0006)]
    public void Le_toron_se_consomme_en_tonnes(decimal metres, decimal tonnes) =>
        Assert.Equal(tonnes, Valorisation.TonnesDepuisMetres(metres, 1.18m));
}
