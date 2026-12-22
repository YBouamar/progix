using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Contrat et statut du projet (décidé le 2026-12-22) : « En réalisation » avec un contrat non annulé ou un coffrage reçu.</summary>
public class ContratStatutTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<string> StatutAsync(Guid pid) => (await Dir.GetOk($"/api/projets/{pid}")).Texte("statut");

    private async Task<(Guid Projet, Guid Devis)> ProjetEnEtudeAsync()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        await Prep.DalleAsync(pid);
        var devis = await Prep.DevisValideAsync(pid);
        Assert.Equal("etude", await StatutAsync(pid));
        return (pid, devis.Id());
    }

    private Task<JsonNode> ContratAsync(Guid pid) => Dir.PostOk($"/api/projets/{pid}/contrats", new { devisId = (Guid?)null, dateContrat = Preparation.Aujourdhui, lieu = "Casablanca" });

    [FactIntegration]
    public async Task Le_contrat_met_en_realisation_et_l_annulation_du_dernier_ramene_en_etude()
    {
        var (pid, _) = await ProjetEnEtudeAsync();
        var c = await ContratAsync(pid);
        Assert.Equal("realisation", await StatutAsync(pid));
        await Dir.PostOk($"/api/contrats/{c.Id()}/annuler", new { motif = "Erreur de date" });
        Assert.Equal("etude", await StatutAsync(pid));
        // Un nouveau contrat, puis le chantier commence : l'annulation ne ramène plus en étude.
        c = await ContratAsync(pid);
        await Bd.FixerEtapesAsync(pid, 3);
        await Dir.PostOk($"/api/contrats/{c.Id()}/annuler", new { motif = "Contrat refait" });
        Assert.Equal("realisation", await StatutAsync(pid));
    }

    [FactIntegration]
    public async Task Un_devis_rejete_laisse_en_realisation_tant_que_le_contrat_tient_puis_le_projet_redevient_cree()
    {
        var (pid, devis) = await ProjetEnEtudeAsync();
        var c = await ContratAsync(pid);
        await Dir.PostOk($"/api/devis/{devis}/annuler", new { motif = "Client perdu" });
        Assert.Equal("realisation", await StatutAsync(pid));
        await Dir.PostOk($"/api/contrats/{c.Id()}/annuler", new { motif = "Client perdu" });
        Assert.Equal("cree", await StatutAsync(pid));
    }

    [FactIntegration]
    public async Task Un_contrat_seul_ne_vaut_pas_chantier_commence()
    {
        var (pid, _) = await ProjetEnEtudeAsync();
        await ContratAsync(pid);
        // Une seconde variante ne se valide pas : le chantier n'a pas commencé, un seul devis validé.
        var autre = (await Dir.PostOk("/api/devis", new { projetId = pid })).Id();
        await Dir.PostOk($"/api/devis/{autre}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{autre}/envoyer");
        await Session.Verifier(await Dir.PostAsync($"/api/devis/{autre}/valider"), HttpStatusCode.Conflict, "second devis validé avant le chantier");
        await Bd.FixerEtapesAsync(pid, 3);
        await Dir.PostOk($"/api/devis/{autre}/valider");
    }

    [FactIntegration]
    public async Task Deverrouiller_le_coffrage_garde_en_realisation_un_projet_sous_contrat()
    {
        var (pid, _) = await ProjetEnEtudeAsync();
        var dalle = (await Dir.GetOk($"/api/projets/{pid}/dalles"))["dalles"]![0]!.Id();
        string Etapes(int n, string quoi) => $"/api/projets/{pid}/dalles/{dalle}/etapes/{n}/{quoi}";
        for (var n = 1; n <= 3; n++) await Dir.PostOk(Etapes(n, "forcer"), new { motif = "Test" });
        Assert.Equal("realisation", await StatutAsync(pid));
        await Dir.PostOk(Etapes(3, "deverrouiller"), new { motif = "Test" });
        Assert.Equal("etude", await StatutAsync(pid));
        await ContratAsync(pid);
        await Dir.PostOk(Etapes(3, "forcer"), new { motif = "Test" });
        await Dir.PostOk(Etapes(3, "deverrouiller"), new { motif = "Test" });
        Assert.Equal("realisation", await StatutAsync(pid));
    }

    [FactIntegration]
    public async Task La_reprise_passe_les_projets_sous_contrat_en_realisation_sans_toucher_aux_termines_et_se_rejoue()
    {
        var (ancien, _) = await ProjetEnEtudeAsync();
        await ContratAsync(ancien);
        var (termine, _) = await ProjetEnEtudeAsync();
        await ContratAsync(termine);
        var (annule, _) = await ProjetEnEtudeAsync();
        await Dir.PostOk($"/api/contrats/{(await ContratAsync(annule)).Id()}/annuler", new { motif = "Test" });
        // État d'avant la règle.
        await Bd.SqlAsync("UPDATE projets.projets SET \"Statut\" = 'etude' WHERE \"Id\" = @id", ancien);
        await Bd.SqlAsync("UPDATE projets.projets SET \"Statut\" = 'termine' WHERE \"Id\" = @id", termine);
        for (var i = 0; i < 2; i++)
        {
            using var scope = Bd.Api.Services.CreateScope();
            await ContratsProjet.ReprendreAsync(scope.ServiceProvider.GetRequiredService<FacturationDbContext>(), scope.ServiceProvider.GetRequiredService<IProjetsStatut>());
            Assert.Equal(("realisation", "termine", "etude"), (await StatutAsync(ancien), await StatutAsync(termine), await StatutAsync(annule)));
        }
    }

    [FactIntegration]
    public async Task Le_contrat_met_aussi_en_realisation_un_projet_d_une_autre_activite_sans_le_dire_lance()
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "BBR", "dalles_alveolees")).Id();
        await Prep.DalleAsync(pid);
        await Prep.DevisValideAsync(pid, prixLibre: 250);
        Assert.Equal("etude", await StatutAsync(pid));
        var c = await ContratAsync(pid);
        Assert.Equal("realisation", await StatutAsync(pid));
        // Le contrat ne vaut pas chantier commencé : une seconde variante ne se valide pas.
        using (var scope = Bd.Api.Services.CreateScope())
            Assert.False((await scope.ServiceProvider.GetRequiredService<IProjetsLookup>().ProjetAsync(pid))!.Lance);
        await Dir.PostOk($"/api/contrats/{c.Id()}/annuler", new { motif = "Erreur de date" });
        Assert.Equal("etude", await StatutAsync(pid));
    }

    [FactIntegration]
    public async Task Un_compte_de_l_autre_societe_ne_fait_pas_changer_le_statut()
    {
        var (pid, _) = await ProjetEnEtudeAsync();
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAdministratif, "BBR"));
        await Session.Verifier(await limite.PostAsync($"/api/projets/{pid}/contrats", new { devisId = (Guid?)null, dateContrat = Preparation.Aujourdhui, lieu = "Casablanca" }), HttpStatusCode.Forbidden, "contrat sur un projet APT");
        var c = await ContratAsync(pid);
        await Session.Verifier(await limite.PostAsync($"/api/contrats/{c.Id()}/annuler", new { motif = "Test" }), HttpStatusCode.NotFound, "annulation d'un contrat APT");
        Assert.Equal("realisation", await StatutAsync(pid));
    }
}
