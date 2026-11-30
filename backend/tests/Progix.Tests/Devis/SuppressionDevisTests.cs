using Progix.Modules.Devis.Domain;

namespace Progix.Tests.Devis;

/// <summary>Seul un brouillon sans chiffrage se supprime (décidé le 2026-11-30).</summary>
public class SuppressionDevisTests
{
    private static DevisEntete Devis(string etat, params LigneDevis[] lignes) => new() { Etat = etat, Lignes = [.. lignes] };

    [Fact]
    public void Brouillon_sans_dalle_supprimable() => Assert.True(SuppressionDevis.Supprimable(Devis(EtatsDevis.Brouillon)));

    [Fact]
    public void Brouillon_avec_dalles_sans_donnees_supprimable_meme_avec_surface() =>
        Assert.True(SuppressionDevis.Supprimable(Devis(EtatsDevis.Brouillon,
            new LigneDevis { Surface = 300, Systemes = [new SystemeLigne { Torons = 3 }] }, new LigneDevis())));

    [Theory]
    [InlineData("actif")]
    [InlineData("passif")]
    [InlineData("offre")]
    [InlineData("ancrages")]
    [InlineData("gaine")]
    public void Brouillon_chiffre_non_supprimable(string donnee)
    {
        var l = new LigneDevis { Surface = 100, Systemes = [new SystemeLigne { Torons = 3 }] };
        switch (donnee)
        {
            case "actif": l.RatioActif = 1.5m; break;
            case "passif": l.RatioPassif = 10; break;
            case "offre": l.RatioPassifMoyen = 12; break;
            case "ancrages": l.Systemes[0].Ancrages = 4; break;
            case "gaine": l.Systemes[0].Gaine = 20; break;
        }
        Assert.False(SuppressionDevis.Supprimable(Devis(EtatsDevis.Brouillon, new LigneDevis(), l)));
    }

    [Theory]
    [InlineData(EtatsDevis.Envoye)]
    [InlineData(EtatsDevis.Valide)]
    [InlineData(EtatsDevis.Annule)]
    public void Devis_sorti_du_brouillon_non_supprimable(string etat) => Assert.False(SuppressionDevis.Supprimable(Devis(etat)));
}
