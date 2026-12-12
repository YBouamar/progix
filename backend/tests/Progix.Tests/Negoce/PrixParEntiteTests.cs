using Progix.Modules.Negoce.Application;
using Progix.Modules.Negoce.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Negoce;

/// <summary>Prix de vente par entité (décidé le 2026-12-11) : les règles des groupes de clients s'appliquent au prix public de l'entité qui vend.</summary>
public class PrixParEntiteTests
{
    private static readonly StockEntite Apt = new(Entites.Apt, 0, 0, 0, PrixVente: 100m);
    private static readonly StockEntite Bbr = new(Entites.Bbr, 0, 0, 0, PrixVente: 90m);

    [Fact]
    public void Sans_groupe_le_client_paie_le_prix_public_de_l_entite()
    {
        Assert.Equal(100m, Tarification.PrixPour(Apt.PrixVente, null));
        Assert.Equal(90m, Tarification.PrixPour(Bbr.PrixVente, null));
    }

    [Fact]
    public void Une_remise_en_pourcentage_suit_le_prix_de_l_entite()
    {
        var regle = new RegleGroupe { Type = TypesRegle.Pourcent, Valeur = 10 };
        Assert.Equal(90m, Tarification.PrixPour(Apt.PrixVente, regle));
        Assert.Equal(81m, Tarification.PrixPour(Bbr.PrixVente, regle));
    }

    [Fact]
    public void Une_remise_en_dirhams_suit_le_prix_de_l_entite()
    {
        var regle = new RegleGroupe { Type = TypesRegle.Montant, Valeur = 5 };
        Assert.Equal(95m, Tarification.PrixPour(Apt.PrixVente, regle));
        Assert.Equal(85m, Tarification.PrixPour(Bbr.PrixVente, regle));
    }

    [Fact]
    public void Un_prix_fixe_par_le_groupe_vaut_pour_les_deux_entites()
    {
        var regle = new RegleGroupe { ArticleId = Guid.NewGuid(), Type = TypesRegle.Prix, Valeur = 75 };
        Assert.Equal(75m, Tarification.PrixPour(Apt.PrixVente, regle));
        Assert.Equal(75m, Tarification.PrixPour(Bbr.PrixVente, regle));
    }
}
