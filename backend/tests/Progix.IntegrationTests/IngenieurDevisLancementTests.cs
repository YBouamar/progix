using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Devis;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Décisions du 2026-12-14 : ingénieur du devis lié entre le devis et le projet (le projet est la source de vérité), reprise des devis existants,
/// date de lancement des affectations, chef de chantier compté par projet.
/// </summary>
public class IngenieurDevisLancementTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<Guid> PersonneAsync(string fonction)
    {
        var nom = Preparation.Lettres(8);
        return (await Dir.PostOk("/api/users", new { prenom = "Lien", nom, email = $"{nom}@progix.example", role = fonction, password = BaseDeTest.MotDePasse, entite = (string?)null })).Id();
    }

    private async Task<JsonNode?> IngenieurDevisActifAsync(Guid projet) =>
        (await Dir.GetOk($"/api/projets/{projet}/equipe"))["ingenieursDevis"]!.AsArray().SingleOrDefault(m => m!["fin"] is null);

    private Task<JsonNode> ModifierIngenieurAsync(JsonNode dv, Guid? ingenieurId) =>
        Dir.PutOk($"/api/devis/{dv.Id()}", new
        {
            dateDevis = Preparation.Aujourdhui, dureeValidite = 30, ingenieurId, remiseM2 = 0, remiseMotif = (string?)null,
            echeances = dv["echeances"], modalitesContrat = (string?)null,
            lignes = dv["lignes"]!.AsArray().Select(l => new { id = l!.Id(), surface = l!.Nombre("surface"), ratioActif = 0, ratioPassif = 0, systemes = Array.Empty<object>() }),
        });

    private static (int EnCours, int Remises, double? Delai) Charge(JsonNode charge, Guid userId)
    {
        var p = charge["personnes"]!.AsArray().Single(x => x!["userId"]!.GetValue<Guid>() == userId)!;
        return (p["enCours"]!.GetValue<int>(), p["remises"]!.GetValue<int>(), p["delaiMoyen"]?.GetValue<double>());
    }

    [FactIntegration]
    public async Task L_ingenieur_du_devis_se_regle_du_devis_au_projet_et_inversement()
    {
        Guid amine = await PersonneAsync(Roles.Ingenieur), sara = await PersonneAsync(Roles.Ingenieur);
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        await Prep.DalleAsync(projet);
        var lancement = Preparation.Aujourdhui.AddDays(-3);
        var equipe = await Dir.PostOk($"/api/projets/{projet}/equipe", new { fonction = "ingenieur_devis", userId = amine, lancement });
        Assert.Equal(lancement, equipe["ingenieursDevis"]!.AsArray().Single()!["lancement"]!.Jour());

        // Un nouveau devis reprend d'office l'ingénieur du devis du projet.
        var dv = await Dir.PostOk("/api/devis", new { projetId = projet });
        Assert.Equal(amine, dv["ingenieurId"]!.GetValue<Guid>());

        // Choisi sur le devis : il devient l'ingénieur du devis du projet, l'affectation précédente est close.
        dv = await ModifierIngenieurAsync(dv, sara);
        Assert.Equal(sara, (await IngenieurDevisActifAsync(projet))!["userId"]!.GetValue<Guid>());
        Assert.Equal(2, (await Dir.GetOk($"/api/projets/{projet}/equipe"))["ingenieursDevis"]!.AsArray().Count);

        // Réglé sur le projet : les devis en brouillon le reprennent.
        await Dir.PostOk($"/api/projets/{projet}/equipe", new { fonction = "ingenieur_devis", userId = amine });
        Assert.Equal(amine, (await Dir.GetOk($"/api/devis/{dv.Id()}"))["ingenieurId"]!.GetValue<Guid>());

        // Retiré du devis : retiré du projet.
        await ModifierIngenieurAsync(await Dir.GetOk($"/api/devis/{dv.Id()}"), null);
        Assert.Null(await IngenieurDevisActifAsync(projet));

        // Date de lancement modifiable après l'affectation.
        equipe = await Dir.PostOk($"/api/projets/{projet}/equipe", new { fonction = "ingenieur", userId = sara });
        var aff = equipe["ingenieurs"]!.AsArray().Single()!;
        Assert.Equal(Preparation.Aujourdhui, aff["lancement"]!.Jour());
        equipe = await Dir.PutOk($"/api/projets/{projet}/equipe/{aff.Id()}/lancement", new { date = lancement });
        Assert.Equal(lancement, equipe["ingenieurs"]!.AsArray().Single()!["lancement"]!.Jour());
    }

    [FactIntegration]
    public async Task La_reprise_donne_au_projet_l_ingenieur_de_son_devis_le_plus_recent_une_seule_fois()
    {
        var amine = await PersonneAsync(Roles.Ingenieur);
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        await Prep.DalleAsync(projet);
        // Devis d'avant la décision : l'ingénieur est choisi sur le devis, le projet n'a pas d'ingénieur du devis.
        var dv = await Dir.PostOk("/api/devis", new { projetId = projet });
        await Bd.SqlAsync($"UPDATE devis.devis SET \"IngenieurId\" = '{amine}', \"IngenieurNom\" = 'Amine' WHERE \"Id\" = @id", dv.Id());
        Assert.Null(await IngenieurDevisActifAsync(projet));

        await new DevisModule().InitializeAsync(Bd.Api.Services, CancellationToken.None);
        var repris = (await IngenieurDevisActifAsync(projet))!;
        Assert.Equal(amine, repris["userId"]!.GetValue<Guid>());
        Assert.Equal(repris["debut"]!.Jour(), repris["lancement"]!.Jour());

        // Retiré ensuite : une nouvelle reprise (redémarrage) ne le remet pas.
        await Dir.PostOk($"/api/projets/{projet}/equipe/{repris.Id()}/retirer");
        await Bd.SqlAsync($"UPDATE devis.devis SET \"IngenieurId\" = '{amine}', \"IngenieurNom\" = 'Amine' WHERE \"Id\" = @id", dv.Id());
        await new DevisModule().InitializeAsync(Bd.Api.Services, CancellationToken.None);
        Assert.Null(await IngenieurDevisActifAsync(projet));
    }

    [FactIntegration]
    public async Task Le_chef_de_chantier_compte_ses_projets_et_le_delai_part_du_lancement()
    {
        var chef = await PersonneAsync(Roles.ChefChantier);
        var client = await Prep.ClientAsync();
        var pt = (await Prep.ProjetAsync(client, "APT")).Id();
        await Prep.DalleAsync(pt);
        await Prep.DalleAsync(pt);
        var autre = (await Prep.ProjetAsync(client, "APT", activite: "dalles_alveolees")).Id();
        await Prep.DalleAsync(autre, 100, "Zone 1");
        var lancement = Preparation.Aujourdhui.AddDays(-10);
        await Dir.PostOk($"/api/chantier/projets/{pt}/chefs", new { userId = chef, lancement });
        await Dir.PostOk($"/api/chantier/projets/{autre}/chefs", new { userId = chef });

        // Un projet compte pour un, quelle que soit l'activité et le nombre de dalles.
        Assert.Equal((2, 0, (double?)null), Charge(await Dir.GetOk("/api/charge/chef_chantier"), chef));

        // Une seule dalle à l'étape 11 : le projet reste en cours.
        // Étape 11 posée directement en base (le parcours réel des étapes exige des fichiers sur le stockage S3, absent ici).
        const string reception = """
            INSERT INTO projets.etapes ("Id", "DalleId", "Numero", "FaitLe", "CreatedAt")
            SELECT gen_random_uuid(), d."Id", 11, now(), now() FROM projets.dalles d WHERE d."ProjetId" = @id
              AND NOT EXISTS (SELECT 1 FROM projets.etapes e WHERE e."DalleId" = d."Id" AND e."Numero" = 11)
            """;
        await Bd.SqlAsync(reception + """ AND d."Id" = (SELECT "Id" FROM projets.dalles WHERE "ProjetId" = @id ORDER BY "CreatedAt" LIMIT 1)""", pt);
        Assert.Equal((2, 0, (double?)null), Charge(await Dir.GetOk("/api/charge/chef_chantier"), chef));

        // Dernière dalle à l'étape 11 : projet remis, délai compté depuis la date de lancement.
        await Bd.SqlAsync(reception, pt);
        Assert.Equal((1, 1, (double?)10), Charge(await Dir.GetOk("/api/charge/chef_chantier"), chef));
    }
}

internal static class LectureJour
{
    public static DateOnly Jour(this JsonNode n) => DateOnly.Parse(n.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
}
