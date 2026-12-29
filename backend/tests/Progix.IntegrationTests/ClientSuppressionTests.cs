using System.Net;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Suppression logique d'un client ou partenaire (2026-12-29) : qui, à quelles conditions, et ce que devient la fiche.</summary>
public class ClientSuppressionTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static object Fiche(string type, string nom, string? ice = null) =>
        new { type, exonereTva = false, nature = "morale", raisonSociale = nom, ice, contacts = Array.Empty<object>() };

    private static string Ice() => string.Concat(Enumerable.Range(0, 15).Select(_ => Random.Shared.Next(10)));

    private static async Task<string> Refus(HttpResponseMessage r, HttpStatusCode attendu)
    {
        Assert.Equal(attendu, r.StatusCode);
        return attendu == HttpStatusCode.Conflict ? await Session.Message(r) : "";
    }

    private async Task<bool> Liste(string nom, string filtre = "") =>
        (await Dir.GetOk($"/api/partenaires?q={Uri.EscapeDataString(nom)}{filtre}"))["items"]!.AsArray().Count > 0;

    [FactIntegration]
    public async Task Directeur_chef_de_projet_et_responsable_administratif_suppriment_et_restaurent()
    {
        foreach (var role in new[] { Roles.Directeur, Roles.ChefProjet, Roles.ResponsableAdministratif })
        {
            var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
            var nom = $"Client {Preparation.Lettres()}";
            var id = (await Dir.PostOk("/api/partenaires", Fiche("client_final", nom))).Id();

            await Refus(await s.PostAsync($"/api/partenaires/{id}/supprimer", new { motif = " " }), HttpStatusCode.BadRequest);
            await s.PostOk($"/api/partenaires/{id}/supprimer", new { motif = "Saisi deux fois" });
            Assert.False(await Liste(nom));
            var ligne = (await Dir.GetOk($"/api/partenaires?supprimes=true&q={nom}"))["items"]!.AsArray().Single()!;
            Assert.Equal("Saisi deux fois", ligne["suppressionMotif"]!.GetValue<string>());
            Assert.NotNull(ligne["suppressionPar"]);
            await Refus(await s.PostAsync($"/api/partenaires/{id}/supprimer", new { motif = "Encore" }), HttpStatusCode.Conflict);
            await Refus(await Dir.PutAsync($"/api/partenaires/{id}", Fiche("client_final", nom)), HttpStatusCode.Conflict);

            await s.PostOk($"/api/partenaires/{id}/restaurer");
            Assert.True(await Liste(nom));
            Assert.False(await Liste(nom, "&supprimes=true"));
        }
    }

    [FactIntegration]
    public async Task Les_autres_fonctions_ne_suppriment_pas()
    {
        var id = await Prep.ClientAsync();
        // Ces fonctions modifient pourtant les fiches.
        foreach (var role in new[] { Roles.Administrateur, Roles.IngenieurChef, Roles.Ingenieur })
        {
            var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
            await Refus(await s.PostAsync($"/api/partenaires/{id}/supprimer", new { motif = "Essai" }), HttpStatusCode.Forbidden);
            await Refus(await s.PostAsync($"/api/partenaires/{id}/restaurer", new { }), HttpStatusCode.Forbidden);
        }
    }

    [FactIntegration]
    public async Task Une_fiche_utilisee_par_un_projet_actif_ne_se_supprime_pas()
    {
        var client = await Prep.ClientAsync();
        var projet = (await Prep.ProjetAsync(client, "APT")).Id();
        var bet = (await Dir.PostOk("/api/partenaires", Fiche("bet", $"BET {Preparation.Lettres()}"))).Id();
        await Dir.PutOk($"/api/projets/{projet}/partenaires/bet", new { partenaireId = bet });
        var code = (await Dir.GetOk($"/api/projets/{projet}"))["code"]!.GetValue<string>();
        foreach (var id in new[] { client, bet })
            Assert.Contains(code, (await Refus(await Dir.PostAsync($"/api/partenaires/{id}/supprimer", new { motif = "Essai" }), HttpStatusCode.Conflict)));

        // Projet supprimé : la fiche se supprime, le projet garde son nom, et ne revient pas sans elle.
        await Dir.PostOk($"/api/projets/{projet}/supprimer", new { motif = "Essai" });
        await Dir.PostOk($"/api/partenaires/{client}/supprimer", new { motif = "Essai" });
        Assert.NotEqual("", (await Dir.GetOk($"/api/projets/{projet}"))["client"]!.GetValue<string>());
        await Refus(await Dir.PostAsync($"/api/projets/{projet}/restaurer", new { }), HttpStatusCode.Conflict);
        await Dir.PostOk($"/api/partenaires/{client}/restaurer");
        await Dir.PostOk($"/api/projets/{projet}/restaurer");
    }

    [FactIntegration]
    public async Task Une_fiche_supprimee_ne_se_choisit_plus_et_garde_son_identifiant()
    {
        var (nom, ice) = ($"Client {Preparation.Lettres()}", Ice());
        var id = (await Dir.PostOk("/api/partenaires", Fiche("client_final", nom, ice))).Id();
        var bet = (await Dir.PostOk("/api/partenaires", Fiche("bet", $"BET {Preparation.Lettres()}"))).Id();
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var lien = (await Dir.PostOk("/api/partenaires/informations/liens", new { partenaireId = id })).Id();
        foreach (var x in new[] { id, bet }) await Dir.PostOk($"/api/partenaires/{x}/supprimer", new { motif = "Essai" });

        await Refus(await Dir.PostAsync("/api/projets", new { libelle = "Essai", entite = "APT", typeConstruction = "villa", clientId = id }), HttpStatusCode.BadRequest);
        await Refus(await Dir.PutAsync($"/api/projets/{projet}/partenaires/bet", new { partenaireId = bet }), HttpStatusCode.Conflict);
        await Refus(await Dir.PostAsync("/api/partenaires/informations/liens", new { partenaireId = id }), HttpStatusCode.Conflict);
        var liens = (await Dir.GetOk("/api/partenaires/informations/liens")).AsArray();
        Assert.Equal("annule", liens.Single(l => l!.Id() == lien)!["etat"]!.GetValue<string>());

        // Même nom : libre. Même ICE : refusé, en disant que la fiche est supprimée.
        Assert.Empty((await Dir.GetOk($"/api/partenaires/doublons-probables?nom={nom}")).AsArray());
        Assert.Contains("supprimée", (await Refus(await Dir.PostAsync("/api/partenaires", Fiche("client_final", nom, ice)), HttpStatusCode.Conflict)));
        await Dir.PostOk("/api/partenaires", Fiche("client_final", nom));
    }
}
