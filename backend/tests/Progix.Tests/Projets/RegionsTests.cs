using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Endpoints;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>
/// Régions de chantier et chef de région (décidé le 2026-12-03) : mêmes droits qu'un chef de chantier, sur les chantiers de sa région.
/// </summary>
public class RegionsTests
{
    [Fact]
    public void Chef_de_region_realise_les_memes_etapes_que_le_chef_de_chantier()
    {
        foreach (var e in Etapes.All)
            Assert.Equal(Droits.Origine(Roles.ChefChantier).Niveau(Droits.Etape(e.Numero)), Droits.Origine(Roles.ChefRegion).Niveau(Droits.Etape(e.Numero)));
    }

    [Fact]
    public void Chef_de_region_a_les_habilitations_du_chef_de_chantier()
    {
        foreach (var m in Habilitations.Modules)
            Assert.Equal(Habilitations.ParDefaut(Roles.ChefChantier, m.Code), Habilitations.ParDefaut(Roles.ChefRegion, m.Code));
        Assert.True(Droits.Origine(Roles.ChefRegion).Niveau(Droits.Chantier) > 0);
        Assert.Equal(0, Droits.Origine(Roles.ChefRegion).Niveau(Droits.ChantierAffectation));
    }

    [Fact]
    public void Role_chef_de_region_existe_sans_montants()
    {
        var r = Roles.Find(Roles.ChefRegion);
        Assert.NotNull(r);
        Assert.Equal("Chef de région", r.Label);
        Assert.False(r.VoitMontants);
    }

    [Theory]
    [InlineData(null, "Le nom de la région est obligatoire.")]
    [InlineData("  ", "Le nom de la région est obligatoire.")]
    [InlineData("Casablanca-Settat", null)]
    public void Nom_de_region(string? nom, string? refus) => Assert.Equal(refus, RegionsEndpoints.RefusNom(nom));

    [Fact]
    public void Nom_de_region_trop_long() => Assert.NotNull(RegionsEndpoints.RefusNom(new string('a', 101)));
}
