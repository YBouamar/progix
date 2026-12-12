using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;

namespace Progix.Tests.Projets;

/// <summary>
/// Les tendons dans le stock (décidé le 2026-12-12) : une commande usine envoyée au chantier consomme ses ancrages, sa gaine et son toron
/// par système, et les accessoires du paramétrage ; rien tant qu'elle n'est pas envoyée, rien si elle est annulée.
/// </summary>
public class StockCommandesTests
{
    private static readonly Accessoire Graisse = new() { Libelle = "LA GRAISSE", Unite = "Kg" };
    private static readonly Accessoire Scotch = new() { Libelle = "SCOTCHE", Unite = "Unité" };
    private static readonly Accessoire[] Parametres = [Graisse, Scotch];

    private static CommandeUsine Commande(DateTime? envoyee = null, DateTime? annulee = null) => new()
    {
        LivreeLe = envoyee, AnnuleeLe = annulee,
        Lignes =
        [
            new() { Numero = "1", Torons = 4, Sens = "X", Longueur = 20m, AncragesSaisis = 1 },
            new() { Numero = "2", Torons = 4, Sens = "X", Longueur = 15.5m, AncragesSaisis = 1 },
            new() { Numero = "3", Torons = 3, Sens = "Y", Longueur = 10m, AncragesSaisis = 1 },
        ],
        Accessoires =
        [
            new() { AccessoireId = Graisse.Id, Libelle = "LA GRAISSE", Quantite = 5 },
            new() { Libelle = "SCOTCHE", Quantite = 12 },
            new() { Libelle = "Cales spéciales", Unite = "u", Quantite = 40 },
        ],
    };

    [Fact]
    public void Une_commande_pas_encore_envoyee_ne_consomme_rien() => Assert.Empty(StockCommandes.Besoins(Commande(), Parametres));

    [Fact]
    public void Une_commande_annulee_ne_consomme_rien() => Assert.Empty(StockCommandes.Besoins(Commande(DateTime.UtcNow, DateTime.UtcNow), Parametres));

    [Fact]
    public void Une_commande_envoyee_consomme_ancrages_gaine_et_toron_par_systeme()
    {
        var b = StockCommandes.Besoins(Commande(DateTime.UtcNow), Parametres).ToDictionary(x => x.Code, x => x.Quantite);
        Assert.Equal(2m, b["ancrage:4"]);
        Assert.Equal(35.5m, b["gaine:4"]);
        Assert.Equal(1m, b["ancrage:3"]);
        Assert.Equal(10m, b["gaine:3"]);
        // Toron : mètres de gaine × nombre de torons du système (35,5 × 4 + 10 × 3).
        Assert.Equal(172m, b["toron"]);
    }

    [Fact]
    public void Les_accessoires_du_parametrage_sortent_du_stock_et_pas_ceux_hors_catalogue()
    {
        var b = StockCommandes.Besoins(Commande(DateTime.UtcNow), Parametres);
        Assert.Equal(5m, b.Single(x => x.Code == $"accessoire:{Graisse.Id:N}").Quantite);
        // Ancienne ligne sans identifiant : retrouvée par son libellé.
        var scotch = b.Single(x => x.Code == $"accessoire:{Scotch.Id:N}");
        Assert.Equal(12m, scotch.Quantite);
        Assert.Equal("SCOTCHE", scotch.Libelle);
        Assert.DoesNotContain(b, x => x.Libelle == "Cales spéciales");
    }

    [Fact]
    public void Une_ancienne_ligne_groupee_garde_deux_ancrages_par_cable()
    {
        var c = new CommandeUsine { LivreeLe = DateTime.UtcNow, Lignes = [new() { Torons = 4, Nombre = 3, Longueur = 10m }] };
        var b = StockCommandes.Besoins(c, []).ToDictionary(x => x.Code, x => x.Quantite);
        Assert.Equal(6m, b["ancrage:4"]);
        Assert.Equal(30m, b["gaine:4"]);
        Assert.Equal(120m, b["toron"]);
    }
}
