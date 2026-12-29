using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Décision de Yassine du 2026-12-29 : ingénieurs, ingénieur en chef et chef de projet (et le directeur) peuvent être le commercial d'un projet ou d'une demande.</summary>
public class CommerciauxProposesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<JsonNode> CompteAsync(string role)
    {
        var login = await Prep.UtilisateurAsync(role);
        return (await Dir.GetOk("/api/users")).AsArray().Single(x => x!.Texte("login") == login)!;
    }

    private async Task<HttpResponseMessage> ProjetAsync(Guid client, Guid commercial) => await Dir.PostAsync("/api/projets", new
    {
        libelle = $"Projet {Preparation.Lettres()}", clientId = client, entite = "APT", typeConstruction = "immeuble", description = (string?)null,
        adresse = "Lot 12", ville = "Casablanca", dateCreation = Preparation.Aujourdhui, commercialId = commercial,
    });

    [FactIntegration]
    public async Task Ingenieurs_et_direction_sont_proposes_et_acceptes_comme_commercial()
    {
        var client = await Prep.ClientAsync();
        foreach (var role in new[] { Roles.Ingenieur, Roles.IngenieurChef, Roles.ChefProjet, Roles.Directeur, Roles.AgentCommercial })
        {
            var u = await CompteAsync(role);
            foreach (var route in new[] { "/api/projets/referentiel", "/api/planning/referentiel" })
            {
                var c = (await Dir.GetOk(route))["commerciaux"]!.AsArray().Single(x => x!.Id() == u.Id())!;
                Assert.Equal(role == Roles.AgentCommercial, c["agent"]!.GetValue<bool>());
                Assert.Equal(Roles.Find(role)!.Label, c.Texte("fonction"));
            }
            var r = await ProjetAsync(client, u.Id());
            await Session.Verifier(r, HttpStatusCode.Created, $"projet dont le commercial est {role}");
            Assert.Equal(u.Texte("fullName"), JsonNode.Parse(await r.Content.ReadAsStringAsync())!.Texte("commercial"));
            var d = await Dir.PostOk("/api/planning", new { libelle = $"Demande {Preparation.Lettres()}", commercialId = u.Id() });
            Assert.Equal(u.Texte("fullName"), d.Texte("commercial"));
        }
        // La gestion de l'équipe commerciale ne touche que les agents : un ingénieur ne s'y désactive pas.
        var ing = await CompteAsync(Roles.Ingenieur);
        Assert.DoesNotContain((await Dir.GetOk("/api/commerciaux"))["commerciaux"]!.AsArray(), x => x!.Id() == ing.Id());
        Assert.Equal(HttpStatusCode.NotFound, (await Dir.DeleteAsync($"/api/commerciaux/{ing.Id()}")).StatusCode);
    }

    [FactIntegration]
    public async Task Les_autres_fonctions_ne_sont_ni_proposees_ni_acceptees()
    {
        var client = await Prep.ClientAsync();
        foreach (var role in new[] { Roles.Dessinateur, Roles.ChefChantier, Roles.ResponsableAdministratif })
        {
            var u = await CompteAsync(role);
            Assert.DoesNotContain((await Dir.GetOk("/api/projets/referentiel"))["commerciaux"]!.AsArray(), x => x!.Id() == u.Id());
            Assert.Equal(HttpStatusCode.BadRequest, (await ProjetAsync(client, u.Id())).StatusCode);
        }
    }
}
