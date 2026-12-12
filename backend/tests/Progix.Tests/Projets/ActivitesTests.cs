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

/// <summary>Lot 4 BECOMAR, étape 2 : suivi d'une zone dans les étapes de son activité.</summary>
public class SuiviActiviteTests
{
    private static List<EtapeActivite> Etapes() => Activites.EtapesDepart.Select((e, i) => new EtapeActivite
    {
        Ordre = i, Libelle = e.Libelle, Nature = e.Nature, Fonctions = [.. e.Fonctions], DocumentExige = e.Document,
    }).ToList();

    [Fact]
    public void La_prochaine_etape_est_la_premiere_active_non_faite()
    {
        var e = Etapes();
        Assert.Equal("Étude", SuiviActivite.Prochaine(e, new HashSet<Guid>())!.Libelle);
        e[1].Actif = false;
        Assert.Equal("Plans d'exécution", SuiviActivite.Prochaine(e, new HashSet<Guid> { e[0].Id })!.Libelle);
        Assert.Null(SuiviActivite.Prochaine(e, e.Select(x => x.Id).ToHashSet()));
    }

    [Fact]
    public void Qui_realise_une_etape()
    {
        var etude = Etapes()[0];
        Assert.True(SuiviActivite.PeutRealiser(etude, Roles.Ingenieur, false));
        Assert.True(SuiviActivite.PeutRealiser(etude, Roles.ChefProjet, false));
        Assert.True(SuiviActivite.PeutRealiser(etude, Roles.Dessinateur, accesComplet: true));
        Assert.False(SuiviActivite.PeutRealiser(etude, Roles.Dessinateur, false));
    }

    [Fact]
    public void Les_refus_suivent_l_ordre_la_fonction_le_document_et_la_nature()
    {
        var e = Etapes();
        Assert.Contains("dans l'ordre", SuiviActivite.Refus(e[1], e[0], true, 1));
        Assert.Contains("Votre fonction", SuiviActivite.Refus(e[0], e[0], false, 0));
        Assert.Null(SuiviActivite.Refus(e[0], e[0], true, 0));
        Assert.Contains("Avis du bureau de contrôle", SuiviActivite.Refus(e[1], e[1], true, 0));
        Assert.Null(SuiviActivite.Refus(e[1], e[1], true, 1));
        Assert.Contains("lots de production", SuiviActivite.Refus(e[3], e[3], true, 0));
        Assert.Contains("Toutes les étapes", SuiviActivite.Refus(e[0], null, true, 0));
    }

    [Fact]
    public void Les_etapes_se_defont_a_rebours()
    {
        var e = Etapes();
        Assert.Equal(e[1].Id, SuiviActivite.Derniere(e, new HashSet<Guid> { e[0].Id, e[1].Id })!.Id);
        Assert.Null(SuiviActivite.Derniere(e, new HashSet<Guid>()));
    }
}
