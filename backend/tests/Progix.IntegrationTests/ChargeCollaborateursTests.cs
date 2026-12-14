using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Charge des collaborateurs proposés à une affectation (décidé le 2026-12-14) : en cours, remises et délai, société et droits.</summary>
public class ChargeCollaborateursTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<Guid> PersonneAsync(string fonction)
    {
        var nom = Preparation.Lettres(8);
        return (await Dir.PostOk("/api/users", new { prenom = "Charge", nom, email = $"{nom}@progix.example", role = fonction, password = BaseDeTest.MotDePasse, entite = (string?)null })).Id();
    }

    private static JsonNode De(JsonNode charge, Guid userId) =>
        charge["personnes"]!.AsArray().Single(p => p!["userId"]!.GetValue<Guid>() == userId)!;

    private static (int EnCours, int Remises, double? Delai) Lire(JsonNode p) =>
        (p["enCours"]!.GetValue<int>(), p["remises"]!.GetValue<int>(), p["delaiMoyen"]?.GetValue<double>());

    [FactIntegration]
    public async Task Ingenieur_du_devis_en_cours_puis_remis_au_client()
    {
        var ingenieur = await PersonneAsync(Roles.Ingenieur);
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        await Prep.DalleAsync(projet);
        await Dir.PostOk($"/api/projets/{projet}/equipe", new { fonction = "ingenieur_devis", userId = ingenieur });

        // Affecté, devis pas encore remis : un dossier en cours, pas assez d'historique pour un délai.
        Assert.Equal((1, 0, (double?)null), Lire(De(await Dir.GetOk("/api/charge/ingenieur_devis"), ingenieur)));

        // Devis envoyé puis validé le jour même : remis, délai de 0 jour.
        await Prep.DevisValideAsync(projet);
        Assert.Equal((0, 1, (double?)0), Lire(De(await Dir.GetOk("/api/charge/ingenieur_devis"), ingenieur)));
        // L'autre rôle n'est pas touché.
        Assert.Equal((0, 0, (double?)null), Lire(De(await Dir.GetOk("/api/charge/ingenieur"), ingenieur)));
    }

    [FactIntegration]
    public async Task Dessinateur_compte_par_dalle_limite_a_la_societe_du_compte()
    {
        var dessinateur = await PersonneAsync(Roles.Dessinateur);
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(projet);
        await Dir.PutOk($"/api/projets/{projet}/dalles/{dalle}/dessinateur", new { userId = dessinateur });

        var charge = await Dir.GetOk("/api/charge/dessinateur");
        Assert.Equal((1, 0, (double?)null), Lire(De(charge, dessinateur)));
        // Triés du moins chargé au plus chargé.
        var enCours = charge["personnes"]!.AsArray().Select(p => p!["enCours"]!.GetValue<int>()).ToList();
        Assert.Equal(enCours.Order(), enCours);

        // Un compte limité à BBR ne compte pas les dalles d'APT.
        var bbr = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet, "BBR"));
        Assert.Equal(0, Lire(De(await bbr.GetOk("/api/charge/dessinateur"), dessinateur)).EnCours);

        // Sans droit d'affecter : refusé ; type inconnu : introuvable.
        var commercial = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial));
        await Session.Verifier(await commercial.GetAsync("/api/charge/dessinateur"), HttpStatusCode.Forbidden, "charge sans droit d'affecter");
        await Session.Verifier(await Dir.GetAsync("/api/charge/inconnu"), HttpStatusCode.NotFound, "type inconnu");
    }
}
