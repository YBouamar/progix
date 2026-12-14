using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>Modèles de couleur d'une société (décidé le 2026-12-14) : liste fermée de six modèles, couleur de départ par société (BECOMAR en Graphite depuis le 2026-12-14).</summary>
public class ThemesEntiteTests
{
    [Fact]
    public void La_liste_compte_exactement_les_six_modeles_proposes()
    {
        Assert.Equal(["ocean", "emeraude", "bordeaux", "graphite", "cuivre", "indigo"], ThemesEntite.Modeles.Select(m => m.Code));
        var ocean = ThemesEntite.Modeles[0];
        Assert.Equal(("Océan", "#0b4f7c", "#e3f0f8"), (ocean.Nom, ocean.Fonce, ocean.Clair));
        Assert.All(ThemesEntite.Modeles, m => { Assert.Matches("^#[0-9a-f]{6}$", m.Fonce); Assert.Matches("^#[0-9a-f]{6}$", m.Clair); });
    }

    [Fact]
    public void Chaque_societe_a_sa_couleur_de_depart()
    {
        Assert.Equal("ocean", ThemesEntite.DefautPour(Entites.Apt));
        Assert.Equal("graphite", ThemesEntite.DefautPour(Entites.Bbr));
    }

    [Theory]
    [InlineData("indigo", true)]
    [InlineData("rouge", false)]
    [InlineData("#ff0000", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Seuls_les_modeles_proposes_existent(string? code, bool attendu) => Assert.Equal(attendu, ThemesEntite.Existe(code));

    [Fact]
    public void Un_code_inconnu_retombe_sur_la_couleur_de_depart_de_la_societe()
    {
        Assert.Equal("graphite", ThemesEntite.Pour("inconnu", Entites.Bbr).Code);
        Assert.Equal("ocean", ThemesEntite.Pour(null, Entites.Apt).Code);
        Assert.Equal("cuivre", ThemesEntite.Pour("cuivre", Entites.Apt).Code);
    }
}
