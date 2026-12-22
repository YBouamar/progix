using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Infrastructure;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Demandes de devis (décidées le 2026-12-14) : création par le technico-commercial avec l'estimation indicative, validation par le chef de projet
/// (prospect rattaché, projet, ingénieurs du devis et de l'exécution, devis brouillon, lien à l'affaire, avis), annulation motivée, périmètre,
/// indicateurs de réponse, seuil du chef de projet et avis de retard envoyé une seule fois.
/// </summary>
public class CommercialDemandesDevisTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Demandes = "/api/commercial/demandes-devis";

    private sealed record Personne(Session Session, Guid Id, string Nom);

    private async Task<Personne> PersonneAsync(string fonction, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        var moi = await s.GetOk("/api/auth/me");
        return new Personne(s, moi.Id(), moi.Texte("fullName"));
    }

    private async Task<T> AvecServiceAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Bd.Api.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>Type de construction propre à l'essai : l'historique des prix n'y mélange pas les devis des autres essais.</summary>
    private async Task<string> TypeAsync()
    {
        var code = $"essai_{Preparation.Lettres(8)}";
        await Bd.SqlAsync($"INSERT INTO projets.types_construction (\"Id\", \"Code\", \"Libelle\", \"Ordre\", \"Actif\", \"CreatedAt\") VALUES (@id, '{code}', 'Essai {code}', 99, true, now())", Guid.NewGuid());
        return code;
    }

    private async Task<Guid> ProspectAsync(Session s) =>
        (await s.PostOk("/api/commercial/prospects", new { raisonSociale = $"Prospect {Preparation.Lettres()} SARL", source = "terrain", ville = "Rabat" })).Id();

    [FactIntegration]
    public async Task Le_commercial_cree_une_demande_estimee_et_la_validation_cree_projet_ingenieurs_et_devis_brouillon()
    {
        // Historique : trois devis validés de post-tension sur le type de l'essai.
        var type = await TypeAsync();
        var prix = new List<decimal>();
        foreach (var surface in new[] { 300m, 450m, 600m })
        {
            var client = await Prep.ClientAsync();
            var p = (await Dir.PostOk("/api/projets", new
            {
                libelle = $"Référence {Preparation.Lettres()}", clientId = client, entite = Entites.Bbr, typeConstruction = type, ville = "Casablanca",
                dateCreation = Preparation.Aujourdhui,
            })).Id();
            await Prep.DalleAsync(p, surface);
            var dv = await Prep.DevisValideAsync(p);
            prix.Add(dv.Nombre("netHT") / dv.Nombre("surfaceTotale"));
        }
        var prixMoyen = Math.Round(prix.Average(), 2);

        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var chef = await PersonneAsync(Roles.ChefProjet);
        var fiche = await ProspectAsync(tc.Session);
        var affaire = (await tc.Session.PostOk("/api/commercial/affaires", new { ficheId = fiche, projet = "Résidence Les Orangers", source = "terrain", ville = "Rabat" })).Id();

        // Aperçu de l'estimation, puis création.
        var apercu = await tc.Session.PostOk($"{Demandes}/estimation", new { surface = 1000m, typeConstruction = type, activites = new[] { "post_tension" } });
        Assert.True(apercu["disponible"]!.GetValue<bool>());
        Assert.Equal(Math.Round(prixMoyen * 1000, 2), apercu.Nombre("montantHT"));
        Assert.Equal(3, apercu["devis"]!.GetValue<int>());
        Assert.Equal("type", apercu["activites"]![0]!.Texte("base"));

        var r = await tc.Session.PostAsync(Demandes, new { ficheId = fiche, typeConstruction = type, surface = 0m, activites = Array.Empty<string>() });
        await Session.Verifier(r, HttpStatusCode.BadRequest, "demande sans surface ni prestation");
        var creee = await tc.Session.PostOk(Demandes, new
        {
            ficheId = fiche, affaireId = affaire, typeConstruction = type, surface = 1000m, activites = new[] { "post_tension" }, note = "Plans R+4 fournis",
        });
        var id = creee.Id();
        Assert.StartsWith("DDV-", creee.Texte("code"));
        var detail = await tc.Session.GetOk($"{Demandes}/{id}");
        Assert.Equal("en_attente", detail["demande"]!.Texte("statut"));
        Assert.Equal(tc.Id, detail["demande"]!["commercialId"]!.GetValue<Guid>());
        Assert.Equal(Math.Round(prixMoyen * 1000, 2), detail["estimation"]!.Nombre("montantHT"));
        Assert.Equal(Math.Round(Math.Round(prixMoyen * 1000, 2) * 1.2m, 2), detail["estimation"]!.Nombre("montantTTC"));
        Assert.False(detail["droits"]!["decider"]!.GetValue<bool>());
        // L'affaire garde la date de la demande (ancienne demande d'étude).
        Assert.NotNull((await tc.Session.GetOk($"/api/commercial/affaires/{affaire}"))["affaire"]!["etudeDemandeeLe"]);

        // Le commercial ne décide pas.
        await Session.Verifier(await tc.Session.PostAsync($"{Demandes}/{id}/valider", new { }), HttpStatusCode.Forbidden, "validation par le commercial");

        var avisChef = (await chef.Session.GetOk("/api/notifications/commercial"))["items"]!.AsArray();
        Assert.Contains(avisChef, x => x!.Texte("lien") == $"/demandes-devis/{id}");
        var ingDevis = await PersonneAsync(Roles.Ingenieur);
        var ingExe = await PersonneAsync(Roles.Ingenieur);
        await Session.Verifier(await chef.Session.PostAsync($"{Demandes}/{id}/valider", new { }), HttpStatusCode.BadRequest, "validation sans ingénieur du devis");

        var v = await chef.Session.PostOk($"{Demandes}/{id}/valider", new { ingenieurDevisId = ingDevis.Id, ingenieurExecutionId = ingExe.Id });
        var projetId = v["projetId"]!.GetValue<Guid>();
        var devisId = v["devisId"]!.GetValue<Guid>();

        // Projet dans la société de la demande, avec son activité, son type et son client (prospect rattaché, resté prospect jusqu'à l'ouverture de compte ou la facture).
        var projet = (await AvecServiceAsync(sp => sp.GetRequiredService<IProjetsLookup>().ProjetAsync(projetId, avecDalles: true)))!;
        Assert.Equal(Entites.Bbr, projet.Entite);
        Assert.Equal("post_tension", projet.Activite);
        Assert.Equal(type, projet.TypeConstruction);
        Assert.Equal(1000m, projet.Dalles.Single().Surface);
        Assert.Equal(tc.Id, projet.CommercialId);
        var ficheApres = await Dir.GetOk($"/api/commercial/fiches/{fiche}");
        Assert.Equal(projet.ClientId, ficheApres["fiche"]!["partenaireId"]!.GetValue<Guid>());
        Assert.Equal("prospect", ficheApres["fiche"]!.Texte("statut"));

        // Affectations : ingénieur du devis et ingénieur de l'exécution, lancés le jour de la validation.
        var affectations = await AvecServiceAsync(sp => sp.GetRequiredService<ProjetsDbContext>().Affectations.AsNoTracking().Where(a => a.ProjetId == projetId && a.Fin == null).ToListAsync());
        Assert.Contains(affectations, a => a.Fonction == "ingenieur_devis" && a.UserId == ingDevis.Id && a.Lancement == Preparation.Aujourdhui);
        Assert.Contains(affectations, a => a.Fonction == "ingenieur" && a.UserId == ingExe.Id && a.Lancement == Preparation.Aujourdhui);

        // Devis brouillon avec la surface, confié à l'ingénieur du devis.
        var devis = await Dir.GetOk($"/api/devis/{devisId}");
        Assert.Equal("brouillon", devis.Texte("etat"));
        Assert.Equal(1000m, devis.Nombre("surfaceTotale"));
        Assert.Equal(ingDevis.Id, devis["ingenieurId"]!.GetValue<Guid>());

        // Lien demande, projet, affaire.
        detail = await tc.Session.GetOk($"{Demandes}/{id}");
        Assert.Equal("validee", detail["demande"]!.Texte("statut"));
        Assert.Equal(projetId, detail["decision"]!["projetId"]!.GetValue<Guid>());
        var pieces = await Dir.GetOk($"/api/commercial/affaires/{affaire}/pieces");
        Assert.Contains(pieces["liens"]!.AsArray(), l => l!["cibleId"]!.GetValue<Guid>() == projetId);

        // Avis au commercial et à l'ingénieur du devis ; une demande décidée ne se redécide pas.
        Assert.Contains((await tc.Session.GetOk("/api/notifications/commercial"))["items"]!.AsArray(), x => x!.Texte("titre").StartsWith("Demande de devis validée"));
        Assert.Contains((await ingDevis.Session.GetOk("/api/notifications/commercial"))["items"]!.AsArray(), x => x!.Texte("lien") == $"/projets/{projetId}#commercial");
        await Session.Verifier(await chef.Session.PostAsync($"{Demandes}/{id}/annuler", new { motif = "Doublon" }), HttpStatusCode.Conflict, "annulation d'une demande validée");
    }

    [FactIntegration]
    public async Task L_annulation_exige_un_motif_et_avertit_le_commercial_et_chacun_ne_voit_que_son_perimetre()
    {
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var autre = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var id = (await tc.Session.PostOk(Demandes, new { ficheId = await ProspectAsync(tc.Session), typeConstruction = "villa", surface = 250m, activites = new[] { "post_tension" } })).Id();

        // Prospect d'un autre portefeuille refusé ; demande d'un autre commercial invisible.
        var r = await autre.Session.PostAsync(Demandes, new { ficheId = (await tc.Session.GetOk($"{Demandes}/{id}"))["demande"]!["ficheId"]!.GetValue<Guid>(),
            typeConstruction = "villa", surface = 250m, activites = new[] { "post_tension" } });
        await Session.Verifier(r, HttpStatusCode.BadRequest, "client hors portefeuille");
        Assert.Equal(HttpStatusCode.NotFound, (await autre.Session.GetAsync($"{Demandes}/{id}")).StatusCode);
        Assert.DoesNotContain((await autre.Session.GetOk(Demandes))["items"]!.AsArray(), x => x!.Id() == id);
        var chef = await PersonneAsync(Roles.ChefProjet);
        Assert.Contains((await chef.Session.GetOk(Demandes))["items"]!.AsArray(), x => x!.Id() == id);

        await Session.Verifier(await chef.Session.PostAsync($"{Demandes}/{id}/annuler", new { motif = "  " }), HttpStatusCode.BadRequest, "annulation sans motif");
        Assert.Equal(HttpStatusCode.NoContent, (await chef.Session.PostAsync($"{Demandes}/{id}/annuler", new { motif = "Projet abandonné par le client" })).StatusCode);
        var detail = await tc.Session.GetOk($"{Demandes}/{id}");
        Assert.Equal("annulee", detail["demande"]!.Texte("statut"));
        Assert.Equal("Projet abandonné par le client", detail["decision"]!.Texte("motif"));
        Assert.Contains((await tc.Session.GetOk("/api/notifications/commercial"))["items"]!.AsArray(),
            x => x!.Texte("titre").StartsWith("Demande de devis annulée") && x!.Texte("texte").Contains("Projet abandonné par le client"));
    }

    [FactIntegration]
    public async Task Indicateurs_de_reponse_et_avis_de_retard_une_seule_fois_selon_le_seuil_du_chef_de_projet()
    {
        var chef = await PersonneAsync(Roles.ChefProjet);
        var tc = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        await Session.Verifier(await tc.Session.PutAsync($"{Demandes}/parametres", new { jours = 5 }), HttpStatusCode.Forbidden, "seuil réglé par le commercial");
        await Session.Verifier(await chef.Session.PutAsync($"{Demandes}/parametres", new { jours = 0 }), HttpStatusCode.BadRequest, "seuil nul");
        Assert.Equal(3, (await chef.Session.GetOk($"{Demandes}/parametres"))["jours"]!.GetValue<int>());
        await chef.Session.PutOk($"{Demandes}/parametres", new { jours = 2 });

        var nouvelle = async () => (await tc.Session.PostOk(Demandes, new { ficheId = await ProspectAsync(tc.Session), typeConstruction = "immeuble", surface = 400m, activites = new[] { "post_tension" } })).Id();
        var ancienne = await nouvelle();
        var recente = await nouvelle();
        var decidee = await nouvelle();
        // Créées il y a 4 jours (au-delà du seuil de 2), sauf la récente ; la décidée a été annulée 1,5 jour après sa création.
        await Bd.SqlAsync("UPDATE commercial.demandes_devis SET \"CreatedAt\" = now() - interval '4 days' WHERE \"Id\" = @id", ancienne);
        await Bd.SqlAsync("UPDATE commercial.demandes_devis SET \"CreatedAt\" = now() - interval '4 days' WHERE \"Id\" = @id", decidee);
        await chef.Session.PostAsync($"{Demandes}/{decidee}/annuler", new { motif = "Hors zone" });
        await Bd.SqlAsync("UPDATE commercial.demandes_devis SET \"DecideLe\" = \"CreatedAt\" + interval '36 hours' WHERE \"Id\" = @id", decidee);

        var liste = await chef.Session.GetOk(Demandes);
        var items = liste["items"]!.AsArray();
        Assert.True(items.Single(x => x!.Id() == ancienne)!["enRetard"]!.GetValue<bool>());
        Assert.False(items.Single(x => x!.Id() == recente)!["enRetard"]!.GetValue<bool>());
        Assert.False(items.Single(x => x!.Id() == decidee)!["enRetard"]!.GetValue<bool>());
        var indicateurs = liste["indicateurs"]!;
        Assert.Equal(2, indicateurs["seuil"]!.GetValue<int>());
        Assert.True(indicateurs["enRetard"]!.GetValue<int>() >= 1);
        Assert.True(indicateurs["enAttente"]!.GetValue<int>() >= 2);
        Assert.NotNull(indicateurs["dureeMoyenneJours"]);
        // Le commercial ne voit que ses demandes : les indicateurs portent sur elles (ici, la seule décidée : 1,5 jour).
        Assert.Equal(1.5m, (await tc.Session.GetOk(Demandes))["indicateurs"]!.Nombre("dureeMoyenneJours"));
        Assert.Contains((await chef.Session.GetOk($"{Demandes}?enRetard=true"))["items"]!.AsArray(), x => x!.Id() == ancienne);

        // Avis de retard au chef de projet : une fois par demande.
        var premiere = await AvecServiceAsync(sp => sp.GetRequiredService<AlerteDemandesDevis>().ExecuterAsync());
        Assert.True(premiere >= 1);
        Assert.Equal(0, await AvecServiceAsync(sp => sp.GetRequiredService<AlerteDemandesDevis>().ExecuterAsync()));
        var code = (await chef.Session.GetOk($"{Demandes}/{ancienne}"))["demande"]!.Texte("code");
        var avis = (await chef.Session.GetOk("/api/notifications/commercial"))["items"]!.AsArray()
            .Where(x => x!.Texte("titre") == $"Demande de devis en retard : {code}").ToList();
        Assert.Single(avis);
        Assert.DoesNotContain((await chef.Session.GetOk("/api/notifications/commercial"))["items"]!.AsArray(),
            x => x!.Texte("lien") == $"/demandes-devis/{recente}" && x!.Texte("titre").Contains("en retard"));

        await chef.Session.PutOk($"{Demandes}/parametres", new { jours = 3 });
    }

    [FactIntegration]
    public async Task La_creation_d_un_projet_choisit_l_ingenieur_du_devis_et_celui_de_l_execution()
    {
        var ingDevis = await PersonneAsync(Roles.Ingenieur);
        var ingExe = await PersonneAsync(Roles.Ingenieur);
        var client = await Prep.ClientAsync();
        object Projet(Guid? devis, Guid? exe) => new
        {
            libelle = $"Projet {Preparation.Lettres()}", clientId = client, entite = Entites.Apt, typeConstruction = "immeuble", ville = "Casablanca",
            dateCreation = Preparation.Aujourdhui, ingenieurDevisId = devis, ingenieurExecutionId = exe,
        };
        // Un ingénieur sans le droit d'affecter les ingénieurs ne les choisit pas à la création.
        await Session.Verifier(await ingDevis.Session.PostAsync("/api/projets", Projet(ingDevis.Id, null)), HttpStatusCode.BadRequest, "affectation sans le droit");
        var p = (await Dir.PostOk("/api/projets", Projet(ingDevis.Id, ingExe.Id))).Id();
        var equipe = await Dir.GetOk($"/api/projets/{p}/equipe");
        Assert.Equal(ingDevis.Id, Assert.Single(equipe["ingenieursDevis"]!.AsArray())!["userId"]!.GetValue<Guid>());
        Assert.Equal(ingExe.Id, Assert.Single(equipe["ingenieurs"]!.AsArray())!["userId"]!.GetValue<Guid>());
        // Le même ingénieur peut tenir les deux rôles.
        var p2 = (await Dir.PostOk("/api/projets", Projet(ingDevis.Id, ingDevis.Id))).Id();
        equipe = await Dir.GetOk($"/api/projets/{p2}/equipe");
        Assert.Single(equipe["ingenieursDevis"]!.AsArray());
        Assert.Single(equipe["ingenieurs"]!.AsArray());
    }
}
