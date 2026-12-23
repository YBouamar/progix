using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>Décision de Yassine (2026-12-17 en production, 2026-12-23 sur la refonte) : la suppression d'un commercial est logique (compte désactivé, historique gardé).</summary>
public class CommercialSuppressionLogiqueTests(BaseDeTest bd) : TestIntegration(bd)
{
    /// <summary>Commercial créé par l'API, doté d'un mot de passe par le directeur ; renvoie son identifiant, son login et son nom.</summary>
    private async Task<(Guid Id, string Login, string Nom)> CommercialAsync()
    {
        var nom = Preparation.Lettres(8);
        var email = $"{nom}@progix.example";
        var vue = await Dir.PostOk("/api/commerciaux", new { prenom = "Com", nom, email });
        var c = vue["commerciaux"]!.AsArray().Single(x => x!.Texte("nom") == $"Com {nom}")!;
        var id = c.Id();
        await Dir.PostOk($"/api/users/{id}/reset-password", new { newPassword = BaseDeTest.MotDePasse });
        var compte = (await Dir.GetOk("/api/users")).AsArray().Single(x => x!.Id() == id)!;
        return (id, compte.Texte("login"), $"Com {nom}");
    }

    private static bool Present(JsonNode vue, Guid id) => vue["commerciaux"]!.AsArray().Any(x => x!.Id() == id);

    [FactIntegration]
    public async Task Supprimer_un_commercial_utilise_est_accepte_et_garde_l_historique()
    {
        var (id, login, nom) = await CommercialAsync();
        var client = await Prep.ClientAsync();
        var projet = await Dir.PostOk("/api/projets", new
        {
            libelle = $"Projet {Preparation.Lettres()}", clientId = client, entite = "APT", typeConstruction = "immeuble", description = (string?)null,
            adresse = "Lot 12", ville = "Casablanca", dateCreation = Preparation.Aujourdhui, commercialId = id,
        });
        await Prep.DalleAsync(projet.Id());
        var devis = (await Dir.PostOk("/api/devis", new { projetId = projet.Id() })).Id();

        var demande = (await Dir.PostOk("/api/planning", new { libelle = $"Demande {Preparation.Lettres()}", commercialId = id })).Id();
        var usages = (await Dir.GetOk("/api/commerciaux"))["commerciaux"]!.AsArray().Single(x => x!.Id() == id)!;
        Assert.Contains("1 demande(s) du planning", usages.Texte("detail"));

        // Il se connecte tant qu'il n'est pas supprimé.
        var sa = await Bd.ConnecterAsync(login);
        await Session.Verifier(await sa.GetAsync("/api/auth/me"), HttpStatusCode.OK, "session du commercial avant suppression");
        Assert.True(Present(await Dir.GetOk("/api/commerciaux"), id));

        // La suppression est acceptée malgré le projet et le devis, et sort la liste à jour.
        var apres = await Dir.DeleteAsync($"/api/commerciaux/{id}");
        await Session.Verifier(apres, HttpStatusCode.OK, "suppression d'un commercial utilisé");
        Assert.False(Present(await Dir.GetOk("/api/commerciaux"), id));

        // Il ne peut plus se connecter, et sa session en cours est coupée.
        var essai = await Bd.Api.CreateClient().PostAsJsonAsync("/api/auth/login", new { login, password = BaseDeTest.MotDePasse });
        Assert.Equal(HttpStatusCode.Forbidden, essai.StatusCode);
        await Session.Verifier(await sa.GetAsync("/api/auth/me"), HttpStatusCode.Unauthorized, "session du commercial après suppression");

        // Plus proposé dans les choix de la fiche projet, ni accepté pour un nouveau projet.
        var choix = (await Dir.GetOk("/api/projets/referentiel"))["commerciaux"]!.AsArray();
        Assert.DoesNotContain(choix, x => x!.Id() == id);
        var refuse = await Dir.PostAsync("/api/projets", new
        {
            libelle = $"Projet {Preparation.Lettres()}", clientId = client, entite = "APT", typeConstruction = "immeuble", description = (string?)null,
            adresse = "Lot 12", ville = "Casablanca", dateCreation = Preparation.Aujourdhui, commercialId = id,
        });
        Assert.NotEqual(HttpStatusCode.OK, refuse.StatusCode);
        Assert.False(refuse.IsSuccessStatusCode);

        // Le projet et le devis gardent son nom et leur lien.
        var p = await Dir.GetOk($"/api/projets/{projet.Id()}");
        Assert.Equal(nom, p.Texte("commercial"));
        Assert.Equal(id, p["commercialId"]!.GetValue<Guid>());
        var d = await Dir.GetOk($"/api/devis/{devis}");
        Assert.Equal(nom, d.Texte("commercial"));

        // Le compte reste dans la liste des utilisateurs, désactivé et marqué supprimé.
        var compte = (await Dir.GetOk("/api/users")).AsArray().Single(x => x!.Id() == id)!;
        Assert.False(compte["isActive"]!.GetValue<bool>());
        Assert.NotNull(compte["supprimeLe"]);

        // Sa demande du planning garde aussi son nom.
        Assert.Equal(nom, (await Dir.GetOk($"/api/planning/{demande}")).Texte("commercial"));

        // Une seconde suppression, ou le renommage d'un commercial supprimé : introuvable.
        Assert.Equal(HttpStatusCode.NotFound, (await Dir.DeleteAsync($"/api/commerciaux/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Dir.PutAsync($"/api/commerciaux/{id}", new { nom = "Autre nom", actif = true })).StatusCode);
    }

    [FactIntegration]
    public async Task Un_compte_supprime_ne_se_reactive_que_par_une_restauration_explicite()
    {
        var (id, login, _) = await CommercialAsync();
        await Session.Verifier(await Dir.DeleteAsync($"/api/commerciaux/{id}"), HttpStatusCode.OK, "suppression");
        var compte = (await Dir.GetOk("/api/users")).AsArray().Single(x => x!.Id() == id)!;

        // « Remettre » (réactivation) refusé tant que le compte est supprimé.
        var corps = new { fullName = compte.Texte("fullName"), email = compte.Texte("email"), role = compte.Texte("fonction"), isActive = true };
        Assert.Equal(HttpStatusCode.Conflict, (await Dir.PutAsync($"/api/users/{id}", corps)).StatusCode);

        // Restauration : la suppression est levée, le compte reste désactivé, puis il se réactive normalement.
        var r = await Dir.PostOk($"/api/users/{id}/restaurer");
        Assert.Null(r["supprimeLe"]);
        Assert.False(r["isActive"]!.GetValue<bool>());
        await Dir.PutOk($"/api/users/{id}", corps);
        await Bd.ConnecterAsync(login);
        Assert.True(Present(await Dir.GetOk("/api/commerciaux"), id));

        // Restaurer un compte qui n'est pas supprimé : refusé.
        Assert.Equal(HttpStatusCode.Conflict, (await Dir.PostAsync($"/api/users/{id}/restaurer")).StatusCode);
    }

    [FactIntegration]
    public async Task Seul_un_commercial_se_supprime_par_cette_route()
    {
        var directeur = (await Dir.GetOk("/api/users")).AsArray().First(x => x!.Texte("fonction") == "directeur")!;
        Assert.Equal(HttpStatusCode.NotFound, (await Dir.DeleteAsync($"/api/commerciaux/{directeur.Id()}")).StatusCode);
        Assert.True((await Dir.GetOk("/api/users")).AsArray().Single(x => x!.Id() == directeur.Id())!["isActive"]!.GetValue<bool>());
    }
}
