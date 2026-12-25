using Progix.Modules.Projets.Domain;

namespace Progix.Tests;

/// <summary>L'avis d'une remarque ouvre l'onglet où elle se lit (2026-12-25).</summary>
public class LiensRemarquesTests
{
    [Theory]
    [InlineData("pre_execution", "preexecution")]
    [InlineData("execution", "execution")]
    public void Remarque_OuvreSonOnglet(string niveau, string onglet)
    {
        Guid projet = Guid.NewGuid(), dalle = Guid.NewGuid();
        Assert.Equal($"/projets/{projet}?suivi={dalle}#{onglet}", LiensProjet.Remarque(projet, dalle, niveau));
    }
}
