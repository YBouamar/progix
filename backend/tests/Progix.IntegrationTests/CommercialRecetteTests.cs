using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Commercial.Application;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Corrections de la recette commerciale du 2026-12-14 : clients proposés à une réclamation (E03, E17), recherche sur la description (E15),
/// photo de la balance du jour (F19), lien vers une fiche existante seulement pour qui la voit (B17).
/// </summary>
public class CommercialRecetteTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Reclamations = "/api/commercial/reclamations";

    private async Task<(Session Session, Guid Id)> PersonneAsync(string fonction, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    [FactIntegration]
    public async Task Le_technico_commercial_ne_se_voit_proposer_que_les_clients_de_son_portefeuille()
    {
        var (tc, tcId) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var sien = await Prep.ClientAsync();
        var autre = await Prep.ClientAsync();
        var fiche = (await Dir.PostOk($"/api/commercial/fiches/partenaire/{sien}")).Id();
        await Dir.PostOk($"/api/commercial/fiches/{fiche}/affecter", new { entite = Entites.Bbr, commercialId = tcId });
        await Dir.PostOk($"/api/commercial/fiches/partenaire/{autre}");

        var items = (await tc.GetOk($"{Reclamations}/clients?pageSize=50"))["items"]!.AsArray();
        Assert.Contains(items, x => x!.Id() == sien);
        Assert.DoesNotContain(items, x => x!.Id() == autre);
        Assert.Null(items[0]!["telephone"]);
        // La direction voit les clients de PROGIX ; sans droit de saisie, refus.
        Assert.NotEmpty((await Dir.GetOk($"{Reclamations}/clients?pageSize=50"))["items"]!.AsArray());
        var (sansDroit, _) = await PersonneAsync(Roles.ResponsableProduction);
        await Session.Verifier(await sansDroit.GetAsync($"{Reclamations}/clients"), HttpStatusCode.Forbidden, "clients proposés sans droit de saisie");
    }

    [FactIntegration]
    public async Task La_recherche_des_reclamations_porte_aussi_sur_la_description()
    {
        var (_, responsable) = await PersonneAsync(Roles.ResponsableProduction);
        var secretariat = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.SecretariatCommercial));
        var marque = $"Fissure{Preparation.Lettres()}";
        var id = (await secretariat.PostOk(Reclamations, new
        {
            partenaireId = await Prep.ClientAsync(), support = "telephone", origine = "decideur", description = $"Dalle livrée avec une {marque} en rive",
            natureProduits = new[] { "hourdis" }, natureServices = Array.Empty<string>(), serviceCode = "production", responsableId = responsable, delai = "h48",
        })).Id();
        var trouvees = (await secretariat.GetOk($"{Reclamations}?q={marque.ToLowerInvariant()}"))["items"]!.AsArray();
        Assert.Equal(id, Assert.Single(trouvees)!.Id());
    }

    [FactIntegration]
    public async Task La_photo_du_jour_se_lit_des_qu_elle_existe()
    {
        var jour = DateOnly.FromDateTime(DateTime.UtcNow);
        await Prep.FactureAsync(Entites.Bbr); // une créance au moins, pour que la photo porte une ligne
        using (var scope = Bd.Api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<PhotoBalanceHebdo>().PrendreAsync(jour);
        var photo = await Dir.GetOk($"/api/commercial/recouvrement?situation={jour:yyyy-MM-dd}");
        Assert.True(photo["photo"]!.GetValue<bool>());
        Assert.False((await Dir.GetOk("/api/commercial/recouvrement"))["photo"]!.GetValue<bool>());
    }

    [FactIntegration]
    public async Task Le_lien_vers_une_fiche_existante_n_est_propose_qu_a_qui_la_voit()
    {
        var nom = $"Recette Doublon {Preparation.Lettres()}";
        await Dir.PostOk("/api/commercial/prospects", new { raisonSociale = nom, source = "terrain" });
        var (tc, _) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var r = await tc.PostAsync("/api/commercial/prospects", new { raisonSociale = nom, source = "terrain" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.False(JsonNode.Parse(await r.Content.ReadAsStringAsync())!["fiche"]!["accessible"]!.GetValue<bool>());
        r = await Dir.PostAsync("/api/commercial/prospects", new { raisonSociale = nom, source = "terrain" });
        Assert.True(JsonNode.Parse(await r.Content.ReadAsStringAsync())!["fiche"]!["accessible"]!.GetValue<bool>());
    }
}
