using System.Net;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Type d'ouvrage d'un projet (2026-12-31) : Post-Tension par défaut ou Poutre Post-Tension, figé dès qu'un prix est calculé.</summary>
public class TypeOuvrageTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static object Fiche(Guid clientId, string libelle, string? ouvrage = null) =>
        new { libelle, clientId, entite = "APT", typeConstruction = "immeuble", ville = "Rabat", typeOuvrage = ouvrage };

    [FactIntegration]
    public async Task Choix_a_la_creation_et_a_la_modification_filtre_et_extraction()
    {
        var client = await Prep.ClientAsync();
        var dalles = (await Prep.ProjetAsync(client, "APT")).Id(); // sans le champ : Post-Tension
        var poutre = await Dir.PostOk("/api/projets", Fiche(client, $"Poutre {Preparation.Lettres()}", TypesOuvrage.PoutrePostTension));
        var pid = poutre.Id();
        Assert.Equal(TypesOuvrage.PoutrePostTension, poutre.Texte("typeOuvrage"));
        Assert.Equal(TypesOuvrage.PostTension, (await Dir.GetOk($"/api/projets/{dalles}")).Texte("typeOuvrage"));
        await Session.Verifier(await Dir.PostAsync("/api/projets", Fiche(client, "Inconnu", "pont")), HttpStatusCode.BadRequest, "type inconnu");

        async Task<List<Guid>> Liste(string ouvrage) =>
            (await Dir.GetOk($"/api/projets?pageSize=100&client={client}&ouvrage={ouvrage}"))["items"]!.AsArray().Select(p => p!.Id()).ToList();
        Assert.Equal([pid], await Liste(TypesOuvrage.PoutrePostTension));
        Assert.Equal([dalles], await Liste(TypesOuvrage.PostTension));

        // Une modification qui ne dit rien du type le garde ; sans devis, il se change.
        Assert.Equal(TypesOuvrage.PoutrePostTension, (await Dir.PutOk($"/api/projets/{pid}", Fiche(client, "Modifié"))).Texte("typeOuvrage"));
        Assert.Equal(TypesOuvrage.PostTension, (await Dir.PutOk($"/api/projets/{pid}", Fiche(client, "Modifié", TypesOuvrage.PostTension))).Texte("typeOuvrage"));
        await Dir.PutOk($"/api/projets/{pid}", Fiche(client, "Modifié", TypesOuvrage.PoutrePostTension));

        // Les dalles extraites gardent le type.
        await Prep.DalleAsync(pid);
        var seconde = await Prep.DalleAsync(pid);
        var neuf = (await Dir.PostOk($"/api/projets/{pid}/extraire", new { dalles = new[] { seconde }, entite = "APT", libelle = "Extrait" })).Id();
        Assert.Equal(TypesOuvrage.PoutrePostTension, (await Dir.GetOk($"/api/projets/{neuf}")).Texte("typeOuvrage"));
    }

    [FactIntegration]
    public async Task Un_devis_chiffre_fige_le_type()
    {
        var client = await Prep.ClientAsync();
        var pid = (await Prep.ProjetAsync(client, "APT")).Id();
        await Prep.DalleAsync(pid);
        var devis = await Dir.PostOk("/api/devis", new { projetId = pid });

        var refus = await Dir.PutAsync($"/api/projets/{pid}", Fiche(client, "Refus", TypesOuvrage.PoutrePostTension));
        await Session.Verifier(refus, HttpStatusCode.Conflict, "devis chiffré");
        Assert.Contains("type d'ouvrage ne peut plus être changé", await Session.Message(refus));
        var projet = await Dir.GetOk($"/api/projets/{pid}");
        Assert.Equal(TypesOuvrage.PostTension, projet.Texte("typeOuvrage"));
        Assert.NotEqual("Refus", projet.Texte("libelle")); // rien n'est enregistré
        await Dir.PutOk($"/api/projets/{pid}", Fiche(client, "Même type", TypesOuvrage.PostTension));

        // Le brouillon jamais saisi supprimé, le type redevient libre.
        await Session.Verifier(await Dir.DeleteAsync($"/api/devis/{devis.Id()}"), HttpStatusCode.NoContent, "suppression du brouillon");
        await Dir.PutOk($"/api/projets/{pid}", Fiche(client, "Libre", TypesOuvrage.PoutrePostTension));
    }

    [FactIntegration]
    public async Task Une_demande_du_planning_devient_un_projet_de_poutres()
    {
        var client = await Prep.ClientAsync();
        var ing = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur));
        var uid = (await ing.GetOk("/api/auth/me")).Id();
        var libelle = $"Demande {Preparation.Lettres()}";
        var id = (await Dir.PostOk("/api/planning", new { libelle })).Id();
        await Dir.PutOk($"/api/planning/{id}/affectation", new { ingenieurIds = new[] { uid }, dateLimite = (DateOnly?)null });
        await ing.PostOk($"/api/planning/{id}/commencer");
        var projet = await ing.PostOk($"/api/planning/{id}/projet", Fiche(client, libelle, TypesOuvrage.PoutrePostTension));
        Assert.Equal(TypesOuvrage.PoutrePostTension, projet.Texte("typeOuvrage"));
    }
}
