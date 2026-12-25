using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>Nom d'une dalle à l'écran (2026-12-25) : le niveau d'abord, puis le bloc, la référence ensuite.</summary>
public class NomDalleTests
{
    [Theory]
    [InlineData("A · 1er étage", "1er étage · A")]
    [InlineData("COMMERCE · PH - 2EME SOUS SOL", "PH - 2EME SOUS SOL · COMMERCE")]
    [InlineData("A · Tour 2 · 3ème étage", "3ème étage · A · Tour 2")]
    [InlineData("RADIER", "RADIER")]
    [InlineData("PH - 1ER ETAGE", "PH - 1ER ETAGE")] // Le tiret du libellé ne sépare rien.
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Le_niveau_passe_devant_le_bloc(string? emplacement, string attendu) => Assert.Equal(attendu, NomDalle.NiveauDAbord(emplacement));

    [Fact]
    public void Une_dalle_se_cite_par_son_niveau_puis_sa_reference()
    {
        Assert.Equal("1er étage · A (APT-2026-00001-01A)", NomDalle.Citer("APT-2026-00001-01A", "A · 1er étage"));
        Assert.Equal("APT-2026-00001-01A", NomDalle.Citer("APT-2026-00001-01A", null));
        Assert.Equal("1er étage · A · Résidence Atlas · APT-2026-00001-01A", NomDalle.Titre("APT-2026-00001-01A", "A · 1er étage", "Résidence Atlas"));
        Assert.Equal("Résidence Atlas · APT-2026-00001-01A", NomDalle.Titre("APT-2026-00001-01A", "", "Résidence Atlas"));
    }
}
