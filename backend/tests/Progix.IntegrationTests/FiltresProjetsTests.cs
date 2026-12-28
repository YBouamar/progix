using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Filtres de la liste des projets (2026-12-28) : équipe, intervenants, type et dates, cumulables, avec les projets où l'information manque.</summary>
public class FiltresProjetsTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<Guid> CompteAsync(string role) => (await (await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role))).GetOk("/api/auth/me")).Id();

    [FactIntegration]
    public async Task Chaque_filtre_trouve_ses_projets_et_ceux_ou_l_information_manque()
    {
        var client = await Prep.ClientAsync();
        var plein = (await Prep.ProjetAsync(client, "APT", "villa")).Id();
        var vide = (await Prep.ProjetAsync(client, "BBR")).Id();
        var autre = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var dalle = await Prep.DalleAsync(plein);
        await Prep.DalleAsync(vide);

        // Liste limitée au client de l'essai : les autres tests partagent la base.
        async Task<List<Guid>> Liste(string filtre) =>
            (await Dir.GetOk($"/api/projets?pageSize=100&client={client}&{filtre}"))["items"]!.AsArray().Select(p => p!.Id()).ToList();
        async Task Trouve(string filtre, params Guid[] attendus) => Assert.True((await Liste(filtre)).ToHashSet().SetEquals(attendus), filtre);

        Guid etude = await CompteAsync(Roles.Ingenieur), execution = await CompteAsync(Roles.Ingenieur), chef = await CompteAsync(Roles.ChefChantier), dessin = await CompteAsync(Roles.Dessinateur);
        await Dir.PutOk($"/api/etudes/projets/{plein}/ingenieur", new { userId = etude });
        await Dir.PostOk($"/api/projets/{plein}/equipe", new { fonction = "ingenieur", userId = execution });
        await Dir.PostOk($"/api/projets/{plein}/equipe", new { fonction = "chef_chantier", userId = chef });
        await Dir.PostOk($"/api/execution/{dalle}/dessinateurs", new { userId = dessin });
        var choisis = new Dictionary<string, Guid> { ["ingenieurEtude"] = etude, ["ingenieurExecution"] = execution, ["chefChantier"] = chef, ["dessinateur"] = dessin };
        foreach (var role in new[] { "bet", "bct", "laboratoire", "architecte" })
        {
            choisis[role] = (await Dir.PostOk("/api/partenaires", new { type = role, exonereTva = false, nature = "morale", raisonSociale = $"{role} {Preparation.Lettres()}", contacts = Array.Empty<object>() })).Id();
            await Dir.PutOk($"/api/projets/{plein}/partenaires/{role}", new { partenaireId = choisis[role] });
        }

        await Trouve("", plein, vide);
        var choix = await Dir.GetOk("/api/projets/filtres");
        foreach (var (cle, id) in choisis)
        {
            await Trouve($"{cle}={id}", plein);
            await Trouve($"{cle}=aucun", vide);
            Assert.Single(choix[cle]!.AsArray(), x => x!.Id() == id);
        }
        await Trouve($"ingenieurEtude={execution}"); // un ingénieur d'exécution n'est pas celui de l'étude
        await Trouve("ingenieurEtude=illisible");
        await Trouve("commercial=aucun", plein, vide);
        await Trouve("type=villa", plein);
        Assert.Contains(choix["client"]!.AsArray(), x => x!.Id() == client);

        // Les filtres se cumulent, et les compteurs par statut les suivent.
        await Trouve($"bet={choisis["bet"]}&dessinateur=aucun");
        var r = await Dir.GetOk($"/api/projets?client={client}&bet={choisis["bet"]}");
        Assert.Equal(1, r["compteurs"]!.AsArray().Sum(c => c!["nb"]!.GetValue<int>()));

        // Dates, bornes comprises.
        var jour = Preparation.Aujourdhui;
        await Trouve($"du={jour:yyyy-MM-dd}&au={jour:yyyy-MM-dd}", plein, vide);
        await Trouve($"du={jour.AddDays(1):yyyy-MM-dd}");
        await Trouve($"au={jour.AddDays(-1):yyyy-MM-dd}");
        await Dir.PutOk($"/api/etudes/projets/{plein}/date", new { date = jour.AddDays(5) });
        await Trouve($"etudeDu={jour.AddDays(5):yyyy-MM-dd}&etudeAu={jour.AddDays(5):yyyy-MM-dd}", plein);
        await Trouve($"etudeDu={jour.AddDays(6):yyyy-MM-dd}");

        // Une affectation close ne compte plus.
        await Dir.PostOk($"/api/execution/{dalle}/dessinateurs/{dessin}/retirer");
        await Trouve($"dessinateur={dessin}");
        await Trouve("dessinateur=aucun", plein, vide);
        Assert.DoesNotContain(autre, await Liste(""));
    }
}
