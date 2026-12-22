using System.Security.Claims;
using Progix.Modules.Identity.Infrastructure;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Endpoints;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Remarques par dalle et par niveau (décidées le 2026-12-22) : droit d'ajout (version 13 du catalogue) et lecture selon l'onglet.</summary>
public class RemarquesDallesTests
{
    private static ClaimsPrincipal Personne(string role) => new(new ClaimsIdentity(Droits.Revendications(Droits.Origine(role)).Append(new Claim(ClaimTypes.Role, role)), "test"));

    [Fact]
    public void A_l_origine_le_directeur_le_chef_de_projet_et_l_ingenieur_en_chef_ajoutent_une_remarque()
    {
        var ajoutent = Roles.All.Select(r => r.Code).Where(c => RemarquesDallesEndpoints.PeutAjouter(Personne(c))).OrderBy(c => c);
        Assert.Equal(new[] { Roles.Directeur, Roles.ChefProjet, Roles.IngenieurChef }.OrderBy(c => c), ajoutent);
    }

    [Fact]
    public void La_version_13_complete_les_fonctions_d_origine_deja_reglees_a_la_main()
    {
        Assert.True(Droits.VersionCatalogue >= 13);
        Assert.Contains((Droits.RemarquesDalles, Droits.Autorise), DroitsFonctions.Completements(Roles.ChefProjet, 12));
        Assert.Contains((Droits.RemarquesDalles, Droits.Autorise), DroitsFonctions.Completements(Roles.IngenieurChef, 12));
        Assert.DoesNotContain(DroitsFonctions.Completements(Roles.Ingenieur, 12), x => x.Code == Droits.RemarquesDalles);
        Assert.DoesNotContain(DroitsFonctions.Completements(Roles.ChefProjet, 13), x => x.Code == Droits.RemarquesDalles);
    }

    [Fact]
    public void La_version_15_donne_la_lecture_des_messages_supprimes_au_seul_chef_de_projet_en_plus_du_directeur()
    {
        Assert.Contains((Droits.MessagesSupprimes, Droits.Autorise), DroitsFonctions.Completements(Roles.ChefProjet, 14));
        Assert.DoesNotContain(DroitsFonctions.Completements(Roles.IngenieurChef, 14), x => x.Code == Droits.MessagesSupprimes);
        Assert.DoesNotContain(DroitsFonctions.Completements(Roles.ChefProjet, 15), x => x.Code == Droits.MessagesSupprimes);
    }

    [Fact]
    public void Un_dessinateur_ne_lit_que_les_remarques_d_execution()
    {
        var des = Personne(Roles.Dessinateur);
        Assert.True(des.Peut(NiveauxRemarque.Fonctionnalite(NiveauxRemarque.Execution)));
        Assert.False(des.Peut(NiveauxRemarque.Fonctionnalite(NiveauxRemarque.Devis)));
        Assert.False(des.Peut(NiveauxRemarque.Fonctionnalite(NiveauxRemarque.PreExecution)));
    }

    [Fact]
    public void La_messagerie_suit_la_societe_et_le_portefeuille_du_projet()
    {
        var id = Guid.NewGuid();
        Assert.Equal(id, ControleDroits.ProjetVise($"/api/messagerie/{id}"));
        Assert.Equal(id, ControleDroits.ProjetVise($"/api/messagerie/{id}/lu"));
        Assert.Null(ControleDroits.Resoudre("POST", $"/api/messagerie/{id}/lu"));
    }
}
