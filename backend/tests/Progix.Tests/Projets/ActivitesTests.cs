using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Projets;

/// <summary>Lot 4 BECOMAR, étape 1 : activités hors post-tension et leurs étapes.</summary>
public class ActivitesTests
{
    private static List<(string, string, bool)> Depart() => Activites.EtapesDepart.Select(e => (e.Libelle, e.Nature, true)).ToList();

    [Fact]
    public void Les_etapes_de_depart_sont_valides_et_dans_l_ordre_decide()
    {
        Assert.Null(Activites.RefusEtapes("Dalles alvéolées", Depart()));
        Assert.Equal(["Étude", "Validation par le bureau de contrôle", "Plans d'exécution", "Fabrication", "Livraison", "Pose"], Activites.EtapesDepart.Select(e => e.Libelle));
        Assert.Equal("Procès-verbal de fin de pose", Activites.EtapesDepart.Single(e => e.Nature == NaturesEtape.Pose).Document);
        Assert.Equal(Activites.PostTension, Activites.Depart[0].Code);
    }

    [Fact]
    public void Une_activite_garde_au_moins_une_etape_active() =>
        Assert.Contains("au moins une étape", Activites.RefusEtapes("X", [("Étude", NaturesEtape.Simple, false)]));

    [Fact]
    public void Fabrication_livraison_et_pose_sont_uniques_et_dans_l_ordre()
    {
        var deuxPoses = Depart(); deuxPoses.Add(("Pose bis", NaturesEtape.Pose, true));
        Assert.Contains("une seule est permise", Activites.RefusEtapes("X", deuxPoses));
        Assert.Contains("la pose vient après la livraison", Activites.RefusEtapes("X", [("Pose", NaturesEtape.Pose, true), ("Livraison", NaturesEtape.Livraison, true)]));
        Assert.Contains("la livraison vient après la fabrication", Activites.RefusEtapes("X", [("Livraison", NaturesEtape.Livraison, true), ("Fabrication", NaturesEtape.Fabrication, true)]));
        Assert.Contains("figure deux fois", Activites.RefusEtapes("X", [("Étude", NaturesEtape.Simple, true), ("étude", NaturesEtape.Simple, true)]));
        Assert.Equal("Nature d'étape inconnue.", Activites.RefusEtapes("X", [("Étude", "autre", true)]));
    }

    [Fact]
    public void Le_code_d_une_activite_vient_de_son_nom_et_reste_unique()
    {
        var pris = new HashSet<string> { "dalles_alveolees" };
        Assert.Equal("dalles_alveolees_2", Activites.Code("Dalles alvéolées", pris));
        Assert.Equal("charpente_beton", Activites.Code("Charpente béton", pris));
    }

    [Fact]
    public void Les_chemins_des_activites_relevent_de_leur_fonctionnalite()
    {
        Assert.Equal(Droits.Activites, ControleDroits.Resoudre("PUT", "/api/parametres/activites")!.Value.Fonctionnalite);
        Assert.Null(ControleDroits.Resoudre("GET", "/api/parametres/activites"));
        Assert.Equal(Droits.Suppression, Droits.Origine(Roles.ChefProjet).Niveau(Droits.Activites));
    }
}
