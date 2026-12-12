using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Services (lot 5) : l'ingénieur en charge du projet pilote l'opération et réalise toutes ses étapes, sans répartition par fonction.</summary>
public class ServicesTests
{
    [Theory]
    [InlineData(Roles.Ingenieur, true, true)]
    [InlineData(Roles.IngenieurChef, true, true)]
    [InlineData(Roles.Ingenieur, false, false)]
    [InlineData(Roles.IngenieurChef, false, false)]
    [InlineData(Roles.Technicien, false, false)]
    [InlineData(Roles.ChefProjet, false, true)]
    public void Seul_l_ingenieur_en_charge_realise_les_etapes(string fonction, bool enCharge, bool attendu) =>
        Assert.Equal(attendu, SuiviActivite.PeutRealiserPrestation(fonction, false, enCharge));

    [Fact]
    public void Le_directeur_realise_toujours() => Assert.True(SuiviActivite.PeutRealiserPrestation(Roles.Directeur, true, false));

    [Fact]
    public void Le_technicien_est_une_fonction_d_origine_limitee_a_ses_affectations()
    {
        Assert.NotNull(Roles.Find(Roles.Technicien));
        var p = Droits.Origine(Roles.Technicien);
        Assert.True(p.SeulementAffectations);
        Assert.Equal(Droits.Modification, p.Niveau(Droits.Projets));
        Assert.Contains(Droits.QualiteTechnicien, p.Qualites);
    }
}
