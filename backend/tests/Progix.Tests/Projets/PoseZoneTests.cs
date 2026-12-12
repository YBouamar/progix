using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Pose des zones des autres activités (lot 4, étape 5) : chef de chantier choisi, procès-verbal de fin de pose.</summary>
public class PoseZoneTests
{
    private static EtapeActivite Pose(string? doc = null) => new() { Libelle = "Pose", Nature = NaturesEtape.Pose, DocumentExige = doc, Fonctions = [Roles.ChefChantier, Roles.ResponsableChantier, Roles.ChefRegion] };

    [Fact]
    public void Le_proces_verbal_est_toujours_exige_pour_la_pose()
    {
        Assert.Equal(SuiviActivite.ProcesVerbalPose, SuiviActivite.DocumentExige(Pose()));
        Assert.Equal("PV signé", SuiviActivite.DocumentExige(Pose("PV signé")));
        Assert.Null(SuiviActivite.DocumentExige(new EtapeActivite { Nature = NaturesEtape.Simple }));
        var e = Pose();
        Assert.Contains("Procès-verbal", SuiviActivite.Refus(e, e, true, 0));
        Assert.Null(SuiviActivite.Refus(e, e, true, 1));
    }

    [Theory]
    [InlineData(Roles.ChefChantier, false, false, false)]
    [InlineData(Roles.ChefChantier, false, true, true)]
    [InlineData(Roles.ChefRegion, false, false, false)]
    [InlineData(Roles.ResponsableChantier, true, false, true)]
    [InlineData(Roles.ChefProjet, false, false, true)]
    [InlineData(Roles.Dessinateur, false, true, false)]
    public void Seul_le_chef_de_chantier_qui_suit_le_projet_pose(string fonction, bool responsable, bool suit, bool attendu) =>
        Assert.Equal(attendu, SuiviActivite.PeutPoser(Pose(), fonction, false, responsable, suit));
}
