using System.Net;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Commercial.Application;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Demandes de devis dans le planning (décidé le 2026-12-23) : une seule liste, une ligne par demande, décision sur l'écran de la demande.</summary>
public class PlanningDemandesDevisTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string P = "/api/planning";
    private const string Demandes = "/api/commercial/demandes-devis";
    private static DateOnly Jour => Preparation.Aujourdhui;

    private async Task<(Session S, Guid Id)> CompteAsync(string role, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role, entite));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private static async Task Refuse(Task<HttpResponseMessage> r, HttpStatusCode code, string quoi) => await Session.Verifier(await r, code, quoi);

    private static async Task<(Guid Id, string Client)> DemandeAsync(Session commercial, string? libelle = null, string? entite = null)
    {
        var client = $"Prospect {Preparation.Lettres()} SARL";
        var fiche = (await commercial.PostOk("/api/commercial/prospects", new { raisonSociale = client, source = "terrain", ville = "Rabat" })).Id();
        var d = await commercial.PostOk(Demandes, new { ficheId = fiche, entite, libelle, typeConstruction = "villa", surface = 250m, activites = new[] { "post_tension" }, note = "Plans R+2" });
        return (d.Id(), client);
    }

    private Task<long> LignesAsync(Guid demandeDevis) => Bd.EntierAsync("SELECT count(*) FROM projets.demandes_planning WHERE \"DemandeDevisId\" = @id", demandeDevis);

    private async Task<JsonNode> LigneAsync(Session s, Guid demandeDevis, string q) =>
        Assert.Single((await s.GetOk($"{P}?q={q}"))["items"]!.AsArray(), x => x!["demandeDevis"]?["id"]?.GetValue<Guid>() == demandeDevis)!;

    private async Task RepriseAsync()
    {
        using var scope = Bd.Api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RepriseDemandesPlanning>().ExecuterAsync();
    }

    /// <summary>Substitut dont tous les appels échouent, ou répondent par la fonction donnée.</summary>
    public class Panne : DispatchProxy
    {
        public static T Creer<T>() where T : class => Create<T, Panne>();
        protected override object? Invoke(MethodInfo? methode, object?[]? args) => throw new InvalidOperationException("Panne simulée");
    }

    [FactIntegration]
    public async Task Une_demande_de_devis_apparait_une_seule_fois_et_attend_sa_decision()
    {
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (autre, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (chef, _) = await CompteAsync(Roles.ChefProjet);
        var (_, ingId) = await CompteAsync(Roles.Ingenieur);
        var libelle = $"Planning DDV {Preparation.Lettres()}";
        var (id, client) = await DemandeAsync(com, libelle);
        var plan = await Bd.FichierAsync(IPlanningDemandesDevis.ContexteFichiers, id, nom: "plan.pdf");
        var ligne = await LigneAsync(chef, id, libelle);
        Assert.Equal((libelle, client, "Rabat", "BBR", "a_affecter"), (ligne.Texte("libelle"), ligne.Texte("client"), ligne.Texte("ville"), ligne.Texte("entite"), ligne.Texte("etat")));
        Assert.True(ligne["demandeDevis"]!["enAttente"]!.GetValue<bool>());
        Assert.StartsWith("DDV-", ligne["demandeDevis"]!.Texte("code"));
        Assert.Equal(1, ligne["fichiers"]!.GetValue<int>());
        var url = $"{P}/{ligne.Id()}";
        // Le commercial suit la sienne ; un autre commercial ne la voit pas.
        Assert.False((await com.GetOk(url))["gestes"]!["decider"]!.GetValue<bool>());
        await Refuse(autre.GetAsync(url), HttpStatusCode.NotFound, "demande d'un autre commercial");

        // En attente : tous les gestes directs sont refusés, avec un message qui renvoie à son écran, et ne changent rien.
        var d = await chef.GetOk(url);
        Assert.Equal("Plans R+2", d.Texte("description"));
        Assert.True(d["gestes"]!["decider"]!.GetValue<bool>());
        foreach (var geste in new[] { "modifier", "affecter", "commencer", "envoyer", "annulerEnvoi", "annuler", "retablir", "transformer" })
            Assert.False(d["gestes"]![geste]!.GetValue<bool>(), geste);
        var refus = new List<HttpResponseMessage>
        {
            await chef.PutAsync(url, new { libelle = "x" }), await chef.PutAsync($"{url}/affectation", new { ingenieurIds = new[] { ingId }, dateLimite = Jour }),
            await chef.PostAsync($"{url}/commencer"), await chef.PostAsync($"{url}/envoyer"), await chef.PostAsync($"{url}/annuler", new { motif = "x" }),
            await chef.PostAsync($"{url}/projet", new { libelle, clientId = await Prep.ClientAsync(), entite = "BBR", typeConstruction = "villa" }),
        };
        foreach (var r in refus)
        {
            await Session.Verifier(r, HttpStatusCode.Conflict, r.RequestMessage!.RequestUri!.ToString());
            Assert.Contains("son écran", await r.Content.ReadAsStringAsync());
        }
        await Refuse(chef.PostAsync($"{url}/retablir"), HttpStatusCode.Conflict, "rétablir en attente");
        await Refuse(chef.PostAsync($"{url}/annuler-envoi"), HttpStatusCode.Conflict, "annuler l'envoi en attente");
        await Refuse(chef.PostAsync("/api/fichiers/envois", new { contexte = "demande_planning", cibleId = ligne.Id(), nom = "a.pdf", taille = 10 }), HttpStatusCode.Conflict, "dépôt direct");
        d = await chef.GetOk(url);
        Assert.Equal(("a_affecter", 1), (d.Texte("etat"), d["version"]!.GetValue<int>()));

        // Le planning relit la demande : le nom du client corrigé sur sa fiche y paraît aussitôt.
        await Bd.SqlAsync("UPDATE commercial.fiches SET \"RaisonSociale\" = 'Client renomme' WHERE \"Id\" = (SELECT \"FicheId\" FROM commercial.demandes_devis WHERE \"Id\" = @id)", id);
        Assert.Equal("Client renomme", (await chef.GetOk(url)).Texte("client"));
        // Reprise rejouée, deux fois au même moment : toujours une seule ligne.
        await Task.WhenAll(RepriseAsync(), RepriseAsync());
        await RepriseAsync();
        Assert.Equal(1, await LignesAsync(id));
        Assert.NotEqual(Guid.Empty, plan);
    }

    [FactIntegration]
    public async Task La_validation_porte_le_projet_l_ingenieur_et_la_date_puis_la_ligne_suit_les_regles_communes()
    {
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (chef, _) = await CompteAsync(Roles.ChefProjet);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var libelle = $"Valide {Preparation.Lettres()}";
        var (id, _) = await DemandeAsync(com, libelle);
        var limite = Jour.AddDays(1);
        // Deux validations au même moment : un seul projet, une seule ligne.
        object Saisie() => new { ingenieurDevisId = ingId, dateLimite = limite };
        var r = await Task.WhenAll(chef.PostAsync($"{Demandes}/{id}/valider", Saisie()), Dir.PostAsync($"{Demandes}/{id}/valider", Saisie()));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], r.Select(x => x.StatusCode).Order());
        var v = JsonNode.Parse(await r.Single(x => x.IsSuccessStatusCode).Content.ReadAsStringAsync())!;
        var projet = v["projetId"]!.GetValue<Guid>();
        Assert.Equal(1, (await Dir.GetOk($"/api/projets?q={libelle}"))["total"]!.GetValue<int>());
        Assert.Equal(1, await LignesAsync(id));

        var ligne = await LigneAsync(ing, id, libelle);
        Assert.Equal(("en_cours", "proche", limite.ToString("yyyy-MM-dd")), (ligne.Texte("etat"), ligne.Texte("alerte"), ligne.Texte("dateLimite")));
        Assert.Equal(projet, ligne["projet"]!.Id());
        Assert.Equal(ingId, Assert.Single(ligne["ingenieurs"]!.AsArray())!.Id());
        var url = $"{P}/{ligne.Id()}";
        Assert.Equal(ligne.Id(), (await ing.GetOk($"/api/projets/{projet}/demande"))["demande"]!.Id());

        // Un seul avis pour l'ingénieur : « Devis à établir » ; le planning n'ajoute que l'alerte de date.
        async Task<List<string>> Avis(Session s) => (await s.GetOk("/api/notifications/planning"))["items"]!.AsArray().Where(a => a!.Texte("lien") == $"/planning?demande={ligne.Id()}").Select(a => a!.Texte("genre")).ToList();
        Assert.Equal(["alerte"], await Avis(ing));
        Assert.Contains((await ing.GetOk("/api/notifications/commercial"))["items"]!.AsArray(), a => a!.Texte("titre").StartsWith("Devis à établir"));

        // Règles communes : la date se change par qui affecte, un second ingénieur est prévenu, le projet ne se crée pas deux fois.
        var (ing2, ing2Id) = await CompteAsync(Roles.Ingenieur);
        await Refuse(ing.PutAsync($"{url}/affectation", new { ingenieurIds = new[] { ingId }, dateLimite = Jour }), HttpStatusCode.Forbidden, "date limite par l'ingénieur");
        await chef.PutOk($"{url}/affectation", new { ingenieurIds = new[] { ingId, ing2Id }, dateLimite = Jour.AddDays(9) });
        Assert.Equal(["affecte"], await Avis(ing2));
        await Refuse(chef.PostAsync($"{url}/projet", new { libelle, clientId = await Prep.ClientAsync(), entite = "BBR", typeConstruction = "villa" }), HttpStatusCode.Conflict, "second projet");
        await Refuse(chef.PutAsync(url, new { libelle = "x" }), HttpStatusCode.Conflict, "libellé d'une demande de devis");

        // Envoyer le devis marque la demande envoyée.
        var devis = v["devisId"]!.GetValue<Guid>();
        await Dir.PostOk($"/api/devis/{devis}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{devis}/envoyer");
        var d = await ing.GetOk(url);
        Assert.Equal(("envoyee", true), (d.Texte("etat"), d["envoyeeParDevis"]!.GetValue<bool>()));
        // Annulée depuis le planning après la validation, elle se rétablit comme les autres.
        await chef.PostOk($"{url}/annuler-envoi");
        await chef.PostOk($"{url}/annuler", new { motif = "Client perdu" });
        Assert.Equal("en_cours", (await chef.PostOk($"{url}/retablir")).Texte("etat"));
    }

    [FactIntegration]
    public async Task La_date_limite_est_facultative_a_la_validation()
    {
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Apt);
        var (_, ingId) = await CompteAsync(Roles.Ingenieur);
        var libelle = $"Sans date {Preparation.Lettres()}";
        var (id, _) = await DemandeAsync(com, libelle);
        await Dir.PostOk($"{Demandes}/{id}/valider", new { ingenieurDevisId = ingId });
        var ligne = await LigneAsync(Dir, id, libelle);
        Assert.Equal(("en_cours", "aucune"), (ligne.Texte("etat"), ligne.Texte("alerte")));
        Assert.Null(ligne["dateLimite"]);
    }

    [FactIntegration]
    public async Task L_annulation_porte_son_motif_dans_le_planning_et_ne_se_retablit_pas()
    {
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var libelle = $"Annule {Preparation.Lettres()}";
        var (id, _) = await DemandeAsync(com, libelle);
        // Motif plus long que celui saisi dans le planning : gardé entier.
        var motif = "Hors zone. " + new string('m', 900);
        await Session.Verifier(await Dir.PostAsync($"{Demandes}/{id}/annuler", new { motif }), HttpStatusCode.NoContent, "annulation");
        var ligne = await LigneAsync(com, id, libelle);
        var d = await Dir.GetOk($"{P}/{ligne.Id()}");
        Assert.Equal(("annulee", motif), (d.Texte("etat"), d.Texte("annulationMotif")));
        Assert.False(d["gestes"]!["retablir"]!.GetValue<bool>());
        await Refuse(Dir.PostAsync($"{P}/{ligne.Id()}/retablir"), HttpStatusCode.Conflict, "rétablir une demande de devis annulée");
        await RepriseAsync();
        Assert.Equal("annulee", (await Dir.GetOk($"{P}/{ligne.Id()}")).Texte("etat"));
    }

    [FactIntegration]
    public async Task La_reprise_inscrit_les_demandes_en_attente_et_pas_les_decidees()
    {
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var libelle = $"Reprise {Preparation.Lettres()}";
        // Planning en panne : la demande de devis est enregistrée quand même.
        Guid attente, decidee;
        using (Bd.Substituer(Panne.Creer<IPlanningDemandesDevis>()))
        {
            attente = (await DemandeAsync(com, $"{libelle} attente")).Id;
            decidee = (await DemandeAsync(com, $"{libelle} decidee")).Id;
        }
        Assert.Equal(0, await LignesAsync(attente));
        await Bd.SqlAsync("UPDATE commercial.demandes_devis SET \"Statut\" = 'annulee', \"DecideLe\" = now(), \"MotifAnnulation\" = 'Ancienne' WHERE \"Id\" = @id", decidee);
        await RepriseAsync();
        await RepriseAsync();
        Assert.Equal((1L, 0L), (await LignesAsync(attente), await LignesAsync(decidee)));
        Assert.Equal("a_affecter", (await LigneAsync(com, attente, libelle)).Texte("etat"));
    }

    [FactIntegration]
    public async Task Une_validation_interrompue_se_reprend_sans_second_projet_ni_seconde_ligne()
    {
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (_, ingId) = await CompteAsync(Roles.Ingenieur);
        var (_, ing2Id) = await CompteAsync(Roles.Ingenieur);
        var libelle = $"Reprend {Preparation.Lettres()}";
        var (id, _) = await DemandeAsync(com, libelle);
        var saisie = new { ingenieurDevisId = ingId, dateLimite = Jour.AddDays(3) };
        // Interrompue à l'ouverture du devis, puis à l'inscription au planning : la demande attend toujours.
        using (Bd.Substituer(Panne.Creer<IDevisCreation>())) Assert.False((await Dir.PostAsync($"{Demandes}/{id}/valider", saisie)).IsSuccessStatusCode);
        using (Bd.Substituer(Panne.Creer<IPlanningDemandesDevis>())) Assert.False((await Dir.PostAsync($"{Demandes}/{id}/valider", saisie)).IsSuccessStatusCode);
        Assert.Equal("en_attente", (await Dir.GetOk($"{Demandes}/{id}"))["demande"]!.Texte("statut"));
        var ligne = await LigneAsync(Dir, id, libelle);
        Assert.Equal("a_affecter", ligne.Texte("etat"));
        await Refuse(Dir.PostAsync($"{Demandes}/{id}/annuler", new { motif = "x" }), HttpStatusCode.Conflict, "annulation après la création du projet");
        await RepriseAsync();

        // Reprise, avec un autre ingénieur : un projet, un devis, une ligne.
        var v = await Dir.PostOk($"{Demandes}/{id}/valider", new { ingenieurDevisId = ing2Id, dateLimite = Jour.AddDays(4) });
        Assert.Equal(1, (await Dir.GetOk($"/api/projets?q={libelle}"))["total"]!.GetValue<int>());
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM devis.devis WHERE \"ProjetId\" = @id", v["projetId"]!.GetValue<Guid>()));
        Assert.Equal(1, await LignesAsync(id));
        ligne = await LigneAsync(Dir, id, libelle);
        Assert.Equal(("en_cours", Jour.AddDays(4).ToString("yyyy-MM-dd")), (ligne.Texte("etat"), ligne.Texte("dateLimite")));
        Assert.Equal(ing2Id, Assert.Single(ligne["ingenieurs"]!.AsArray())!.Id());

        // Ligne déjà passée « En cours » mais décision non enregistrée : la validation rejouée la laisse telle quelle.
        await Bd.SqlAsync("UPDATE commercial.demandes_devis SET \"Statut\" = 'en_attente' WHERE \"Id\" = @id", id);
        await RepriseAsync();
        Assert.Equal("en_cours", (await LigneAsync(Dir, id, libelle)).Texte("etat"));
        await Dir.PostOk($"{Demandes}/{id}/valider", new { ingenieurDevisId = ing2Id, dateLimite = Jour.AddDays(4) });
        Assert.Equal(1, await LignesAsync(id));
        Assert.Equal(1, (await Dir.GetOk($"/api/projets?q={libelle}"))["total"]!.GetValue<int>());
    }

    [FactIntegration]
    public async Task Une_demande_de_devis_de_l_autre_societe_reste_cachee()
    {
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (cpApt, _) = await CompteAsync(Roles.ChefProjet, Entites.Apt);
        var (cpBbr, _) = await CompteAsync(Roles.ChefProjet, Entites.Bbr);
        var libelle = $"Societe {Preparation.Lettres()}";
        var (id, _) = await DemandeAsync(com, libelle);
        var ligne = await LigneAsync(cpBbr, id, libelle);
        Assert.Empty((await cpApt.GetOk($"{P}?q={libelle}"))["items"]!.AsArray());
        await Refuse(cpApt.GetAsync($"{P}/{ligne.Id()}"), HttpStatusCode.NotFound, "ligne de l'autre société");
        await Refuse(cpApt.PostAsync($"{Demandes}/{id}/valider", new { }), HttpStatusCode.NotFound, "décision de l'autre société");
    }

    /// <summary>Retours du 2026-12-24 : les demandes de devis suivent les mêmes groupes, filtres et date sur la ligne, sans contourner leur décision.</summary>
    [FactIntegration]
    public async Task Une_demande_de_devis_se_groupe_se_filtre_et_change_de_date_sur_la_ligne_apres_sa_validation()
    {
        var (com, _) = await CompteAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (chef, _) = await CompteAsync(Roles.IngenieurChef);
        var (_, ingId) = await CompteAsync(Roles.Ingenieur);
        var libelle = $"Groupe {Preparation.Lettres(10)}";
        var (id, _) = await DemandeAsync(com, libelle);
        var saisie = (await Dir.PostOk(P, new { libelle = $"{libelle} saisie" })).Id();

        // En attente : rangée avec les demandes sans date ; ni date ni fiche ne se changent ici, même pour l'ingénieur en chef qui voit tout.
        var r = await chef.GetOk($"{P}?q={libelle}&quand=sans_date");
        Assert.Equal(2, Assert.Single(r["groupes"]!.AsArray())!["nb"]!.GetValue<int>());
        var ligne = await LigneAsync(chef, id, libelle);
        Assert.Equal((false, false), (ligne["modifier"]!.GetValue<bool>(), ligne["affecter"]!.GetValue<bool>()));
        Assert.False(ligne["demandeDevis"]!["visible"]!.GetValue<bool>());
        Assert.True((await LigneAsync(com, id, libelle))["demandeDevis"]!["visible"]!.GetValue<bool>());
        var url = $"{P}/{ligne.Id()}";
        var attente = await chef.PutAsync($"{url}/date-limite", new { date = Jour });
        await Session.Verifier(attente, HttpStatusCode.Conflict, "date d'une demande de devis en attente");
        Assert.Contains("son écran", await Session.Message(attente));

        // Validée : elle passe au jour de sa date, qui se change sur la ligne ; ses informations restent sur son écran.
        await Dir.PostOk($"{Demandes}/{id}/valider", new { ingenieurDevisId = ingId, dateLimite = Jour });
        r = await chef.GetOk($"{P}?q={libelle}&quand=aujourdhui");
        Assert.Equal(ligne.Id(), Assert.Single(r["items"]!.AsArray())!.Id());
        ligne = await LigneAsync(chef, id, libelle);
        Assert.Equal((false, true), (ligne["modifier"]!.GetValue<bool>(), ligne["affecter"]!.GetValue<bool>()));
        var apres = await chef.PutOk($"{url}/date-limite", new { date = Jour.AddDays(30), version = ligne["version"]!.GetValue<int>() });
        Assert.Equal((Jour.AddDays(30).ToString("yyyy-MM-dd"), "en_cours", 1), (apres.Texte("dateLimite"), apres.Texte("etat"), apres["ingenieurs"]!.AsArray().Count));
        await Refuse(chef.PutAsync(url, new { libelle = "x" }), HttpStatusCode.Conflict, "libellé d'une demande de devis");
        var groupes = (await chef.GetOk($"{P}?q={libelle}"))["groupes"]!.AsArray();
        Assert.Equal([null, Jour.AddDays(30).ToString("yyyy-MM-dd")], groupes.Select(g => g!["date"]?.GetValue<string>()));
        Assert.NotEqual(Guid.Empty, saisie);
    }

    /// <summary>L'ingénieur en chef d'une seule société affecte dans la sienne ; les demandes de l'autre n'existent pas pour lui, groupes et avis compris.</summary>
    [FactIntegration]
    public async Task L_ingenieur_en_chef_d_une_societe_ne_voit_que_les_demandes_de_la_sienne()
    {
        var (chef, _) = await CompteAsync(Roles.IngenieurChef, Entites.Apt);
        var m = $"Societe {Preparation.Lettres(10)}";
        async Task<Guid> Creer(string? entite) => (await Dir.PostOk(P, new { libelle = $"{m} {entite}", entite })).Id();
        var (apt, bbr, sans) = (await Creer(Entites.Apt), await Creer(Entites.Bbr), await Creer(null));
        foreach (var id in new[] { apt, bbr, sans }) await Dir.PutOk($"{P}/{id}/date-limite", new { date = Jour });
        var r = await chef.GetOk($"{P}?q={m}&quand=aujourdhui");
        Assert.Equal(apt, Assert.Single(r["items"]!.AsArray())!.Id());
        Assert.Equal((1, 1), (r["total"]!.GetValue<int>(), Assert.Single(r["groupes"]!.AsArray())!["nb"]!.GetValue<int>()));
        await chef.PutOk($"{P}/{apt}/date-limite", new { date = Jour.AddDays(1) });
        foreach (var id in new[] { bbr, sans }) await Refuse(chef.PutAsync($"{P}/{id}/date-limite", new { date = Jour }), HttpStatusCode.NotFound, "demande hors de sa société");
        var liens = (await chef.GetOk("/api/notifications/planning"))["items"]!.AsArray().Select(a => a!.Texte("lien")).ToList();
        Assert.Contains($"/planning?demande={apt}", liens);
        Assert.DoesNotContain($"/planning?demande={bbr}", liens);
        Assert.DoesNotContain($"/planning?demande={sans}", liens);
    }
}
