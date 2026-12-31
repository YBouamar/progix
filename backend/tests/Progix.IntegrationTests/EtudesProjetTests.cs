using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Devis.Infrastructure.Migrations;
using Progix.Modules.Projets.Infrastructure.Migrations;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Ingénieur d'étude et date de livraison d'un projet (décidés le 2026-12-26) : droits, historique, reprise, devis et planning qui suivent.</summary>
public class EtudesProjetTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Plan = "/api/planning";
    private static DateOnly Jour => Preparation.Aujourdhui;
    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd");

    private async Task<(Session S, Guid Id)> CompteAsync(string role)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private async Task<Guid> ProjetAsync(int dalles = 1)
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        for (var i = 0; i < dalles; i++) await Prep.DalleAsync(pid);
        return pid;
    }

    private static async Task<JsonNode> EtudeAsync(Session s, Guid pid) => (await s.GetOk($"/api/projets/{pid}/etude"))["etude"]!;
    private static Guid? Ingenieur(JsonNode etude) => etude["ingenieur"]?["id"]!.GetValue<Guid>();
    private static string? Date(JsonNode etude) => etude["date"]?.GetValue<string>();
    private static Task<JsonNode> AffecterAsync(Session s, Guid pid, Guid? ing, int? version = null) => s.PutOk($"/api/etudes/projets/{pid}/ingenieur", new { userId = ing, version });
    private static Task<JsonNode> DaterAsync(Session s, Guid pid, DateOnly? date, int? version = null) => s.PutOk($"/api/etudes/projets/{pid}/date", new { date, version });
    private static async Task Refuse(Task<HttpResponseMessage> r, HttpStatusCode code, string quoi) => await Session.Verifier(await r, code, quoi);

    [FactIntegration]
    public async Task Un_seul_ingenieur_d_etude_affecte_remplace_retire_avec_son_historique()
    {
        var pid = await ProjetAsync();
        var (chef, chefId) = await CompteAsync(Roles.IngenieurChef);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (_, desId) = await CompteAsync(Roles.Dessinateur);
        var (ra, _) = await CompteAsync(Roles.ResponsableAdministratif);
        var url = $"/api/etudes/projets/{pid}/ingenieur";
        Assert.Null(Ingenieur(await EtudeAsync(Dir, pid)));
        var r = await AffecterAsync(chef, pid, ingId, 1);
        var nomIng = r["etude"]!["ingenieur"]!.Texte("nom");
        Assert.Equal((ingId, true, 2), (Ingenieur(r["etude"]!), r["etude"]!["ingenieur"]!["actif"]!.GetValue<bool>(), r["etude"]!["version"]!.GetValue<int>()));
        // Une saisie faite sur une version dépassée n'écrase pas la nouvelle ; ni inconnu, ni dessinateur, ni personne sans le droit.
        await Refuse(Dir.PutAsync(url, new { userId = chefId, version = 1 }), HttpStatusCode.Conflict, "version dépassée");
        foreach (var id in new[] { Guid.NewGuid(), desId }) await Refuse(Dir.PutAsync(url, new { userId = id }), HttpStatusCode.Conflict, "pas un ingénieur");
        foreach (var s in new[] { ing, ra })
        {
            await Refuse(s.PutAsync(url, new { userId = chefId }), HttpStatusCode.Forbidden, "affectation réservée");
            await Refuse(s.PutAsync($"/api/etudes/projets/{pid}/date", new { date = Jour }), HttpStatusCode.Forbidden, "date réservée");
            var vue = await s.GetOk($"/api/projets/{pid}/etude");
            Assert.False(vue["peutAffecter"]!.GetValue<bool>());
            Assert.Empty(vue["ingenieurs"]!.AsArray());
        }
        r = await AffecterAsync(Dir, pid, chefId, 2);
        Assert.Equal(chefId, Ingenieur(r["etude"]!));
        var nomChef = r["etude"]!["ingenieur"]!.Texte("nom");
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM projets.affectations WHERE \"ProjetId\" = @id AND \"Fonction\" = 'ingenieur_etude' AND \"Fin\" IS NULL", pid));
        // Compte désactivé : il reste affiché, sans être proposé.
        await Bd.SqlAsync("UPDATE identity.users SET \"IsActive\" = false WHERE \"Id\" = @id", chefId);
        var fiche = await Dir.GetOk($"/api/projets/{pid}/etude");
        Assert.False(fiche["etude"]!["ingenieur"]!["actif"]!.GetValue<bool>());
        Assert.DoesNotContain(fiche["ingenieurs"]!.AsArray(), i => i!.Id() == chefId);
        r = await AffecterAsync(Dir, pid, null);
        Assert.Null(Ingenieur(r["etude"]!));
        Assert.Equal([nomChef, nomIng], r["historique"]!.AsArray().Select(h => h!.Texte("nom")));
        Assert.All(r["historique"]!.AsArray(), h => Assert.False(string.IsNullOrEmpty(h!["par"]?.GetValue<string>()) || string.IsNullOrEmpty(h["retirePar"]?.GetValue<string>())));

        // Équipe du projet : l'ingénieur d'exécution n'a pas bougé, et l'ingénieur d'étude ne s'y retire pas par une autre porte.
        await AffecterAsync(Dir, pid, ingId);
        Assert.Empty((await Dir.GetOk($"/api/projets/{pid}/equipe"))["ingenieurs"]!.AsArray());
        await Dir.PostOk($"/api/projets/{pid}/supprimer", new { motif = "Essai" });
        await Refuse(Dir.PutAsync(url, new { userId = ingId }), HttpStatusCode.Conflict, "projet supprimé");
        await Refuse(Dir.PutAsync($"/api/etudes/projets/{Guid.NewGuid()}/ingenieur", new { userId = ingId }), HttpStatusCode.NotFound, "projet inconnu");
    }

    [FactIntegration]
    public async Task Deux_affectations_au_meme_moment_laissent_un_seul_ingenieur()
    {
        var pid = await ProjetAsync();
        var (_, a) = await CompteAsync(Roles.Ingenieur);
        var (_, b) = await CompteAsync(Roles.Ingenieur);
        var r = await Task.WhenAll(new[] { a, b }.Select(x => Dir.PutAsync($"/api/etudes/projets/{pid}/ingenieur", new { userId = x, version = 1 })));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], r.Select(x => x.StatusCode).Order());
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM projets.affectations WHERE \"ProjetId\" = @id AND \"Fonction\" = 'ingenieur_etude'", pid));
    }

    [FactIntegration]
    public async Task Reprise_l_ingenieur_aux_dalles_les_plus_nombreuses_puis_celui_du_devis_sans_avis_ni_date()
    {
        var (ingA, a) = await CompteAsync(Roles.Ingenieur);
        var (ingB, b) = await CompteAsync(Roles.Ingenieur);
        async Task EtudieAsync(Guid dalle, Guid user, string? fin = null) => await Bd.SqlAsync(
            $"INSERT INTO projets.affectations_etude (\"Id\", \"DalleId\", \"UserId\", \"UserNom\", \"AffectePar\", \"Debut\", \"Fin\", \"CreatedAt\") VALUES (gen_random_uuid(), @id, '{user}', 'Nom', 'Chef', '2026-12-01', {(fin is null ? "NULL" : $"'{fin}'")}, now())", dalle);

        var parDalles = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var d = new[] { await Prep.DalleAsync(parDalles), await Prep.DalleAsync(parDalles), await Prep.DalleAsync(parDalles) };
        await EtudieAsync(d[0], a); await EtudieAsync(d[0], b); await EtudieAsync(d[1], b);
        // Une affectation retirée ne compte pas.
        await EtudieAsync(d[1], a, "2026-12-05"); await EtudieAsync(d[2], a, "2026-12-05");

        async Task<Guid> DevisAsync(Guid pid, Guid? ing, string etat, int jours) 
        {
            var id = (await Dir.PostOk("/api/devis", new { projetId = pid })).Id();
            await Bd.SqlAsync($"UPDATE devis.devis SET \"IngenieurId\" = {(ing is null ? "NULL" : $"'{ing}'")}, \"IngenieurNom\" = {(ing is null ? "NULL" : "'Nom'")}, \"Etat\" = '{etat}', \"CreatedAt\" = now() - interval '{jours} days' WHERE \"Id\" = @id", id);
            return id;
        }
        var parDevis = await ProjetAsync();
        await DevisAsync(parDevis, b, "valide", 5);
        var recent = await DevisAsync(parDevis, a, "brouillon", 3);
        await DevisAsync(parDevis, b, "annule", 1);
        var brouillon = await DevisAsync(parDevis, b, "brouillon", 4);
        var aucun = await ProjetAsync();

        for (var i = 0; i < 2; i++)
        {
            await Bd.SqlAsync(EtudeParProjet.Reprise + " SELECT @id;", parDalles); // Rejouable.
            await Bd.SqlAsync(IngenieurEtudeDesBrouillons.Reprise + " SELECT @id;", parDalles);
        }
        Assert.Equal(b, Ingenieur(await EtudeAsync(Dir, parDalles)));
        Assert.Equal("2026-12-01", (await EtudeAsync(Dir, parDalles))["ingenieur"]!.Texte("depuis"));
        Assert.Equal(a, Ingenieur(await EtudeAsync(Dir, parDevis)));
        Assert.Null(Ingenieur(await EtudeAsync(Dir, aucun)));
        foreach (var p in new[] { parDalles, parDevis, aucun }) Assert.Null(Date(await EtudeAsync(Dir, p)));
        // Les affectations par dalle restent ; le brouillon de l'autre ingénieur suit et garde son nom dans l'historique.
        Assert.Equal(5, await Bd.EntierAsync("SELECT count(*) FROM projets.affectations_etude a JOIN projets.dalles d ON d.\"Id\" = a.\"DalleId\" WHERE d.\"ProjetId\" = @id", parDalles));
        var suivi = await Dir.GetOk($"/api/devis/{brouillon}");
        Assert.Equal(a, suivi["ingenieurId"]!.GetValue<Guid>());
        Assert.Single(suivi["historique"]!.AsArray(), h => h!.Texte("quoi").Contains("auparavant Nom"));
        Assert.DoesNotContain((await Dir.GetOk($"/api/devis/{recent}"))["historique"]!.AsArray(), h => h!.Texte("quoi").Contains("auparavant"));
        Assert.Equal(1, await Bd.EntierAsync($"SELECT count(*) FROM devis.devis WHERE \"ProjetId\" = @id AND \"Etat\" = 'valide' AND \"IngenieurId\" = '{b}'", parDevis));
        foreach (var s in new[] { ingA, ingB })
            foreach (var source in new[] { "etapes", "etudes" })
                Assert.DoesNotContain((await s.GetOk($"/api/notifications/{source}"))["items"]!.AsArray(), x => x!.Texte("genre") == "affecte");
    }

    [FactIntegration]
    public async Task L_ingenieur_d_etude_est_celui_des_devis_en_brouillon()
    {
        var pid = await ProjetAsync();
        var (a, aId) = await CompteAsync(Roles.Ingenieur);
        var (b, bId) = await CompteAsync(Roles.Ingenieur);
        // Sans ingénieur d'étude, un devis créé par la direction n'en a pas ; un second devis n'en donne plus un.
        var sans = await ProjetAsync();
        // Un ingénieur ne crée un devis que sur un projet auquel il est rattaché (2026-12-31) : créateur ou commercial.
        foreach (var p in new[] { pid, sans }) await Bd.SqlAsync($"UPDATE projets.projets SET \"CreeParId\" = '{aId}', \"CommercialId\" = '{bId}' WHERE \"Id\" = @id", p);
        Assert.Null((await Dir.PostOk("/api/devis", new { projetId = sans }))["ingenieurId"]);
        Assert.Null((await a.PostOk("/api/devis", new { projetId = sans }))["ingenieurId"]);
        Assert.Null(Ingenieur(await EtudeAsync(Dir, sans)));
        // Un ingénieur qui crée le premier devis le devient ; un autre qui en crée un second ne le remplace pas.
        var premier = await a.PostOk("/api/devis", new { projetId = pid });
        Assert.Equal((aId, aId), (premier["ingenieurId"]!.GetValue<Guid>(), Ingenieur(await EtudeAsync(Dir, pid))!.Value));
        var second = await b.PostOk("/api/devis", new { projetId = pid });
        Assert.Equal((aId, aId), (second["ingenieurId"]!.GetValue<Guid>(), Ingenieur(await EtudeAsync(Dir, pid))!.Value));

        // Changer l'ingénieur d'étude garde la relecture ; le devis envoyé garde le sien.
        await Dir.PostOk($"/api/devis/{premier.Id()}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{premier.Id()}/envoyer");
        await Dir.PostOk($"/api/devis/{second.Id()}/relecture", new { valide = true });
        await AffecterAsync(Dir, pid, bId);
        Assert.Equal(aId, (await Dir.GetOk($"/api/devis/{premier.Id()}"))["ingenieurId"]!.GetValue<Guid>());
        var suivi = await Dir.GetOk($"/api/devis/{second.Id()}");
        Assert.Equal((bId, "validee"), (suivi["ingenieurId"]!.GetValue<Guid>(), suivi["revue"]!.Texte("etat")));
        Assert.Contains(suivi["historique"]!.AsArray(), h => h!.Texte("quoi").StartsWith("Ingénieur d'étude"));
        // L'éditeur n'a plus son mot à dire : un ancien écran qui l'envoie encore est ignoré.
        var enregistre = await Dir.PutOk($"/api/devis/{second.Id()}", new { dateDevis = second.Texte("dateDevis"), dureeValidite = 45, ingenieurId = aId });
        Assert.Equal(bId, enregistre["ingenieurId"]!.GetValue<Guid>());
        // Toute autre modification remet la relecture à faire.
        Assert.Null(enregistre["revue"]!["etat"]);
        await Refuse(Dir.PutAsync($"/api/devis/{second.Id()}/ingenieur", new { ingenieurId = aId }), HttpStatusCode.NotFound, "ancien choix sur le devis");
        // Une nouvelle version et une copie partent en brouillon avec l'ingénieur d'étude du moment.
        Assert.Equal(bId, (await Dir.PostOk($"/api/devis/{premier.Id()}/dupliquer"))["ingenieurId"]!.GetValue<Guid>());
        Assert.Equal(bId, (await Dir.PostOk($"/api/devis/{premier.Id()}/nouvelle-version"))["ingenieurId"]!.GetValue<Guid>());
    }

    [FactIntegration]
    public async Task La_demande_devenue_projet_donne_son_premier_ingenieur_actif_et_sa_date_puis_les_deux_se_suivent()
    {
        var (_, inactif) = await CompteAsync(Roles.Ingenieur);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (_, autreId) = await CompteAsync(Roles.Ingenieur);
        var id = (await Dir.PostOk(Plan, new { libelle = $"Suivi {Preparation.Lettres()}" })).Id();
        var u = $"{Plan}/{id}";
        await Dir.PutOk($"{u}/affectation", new { ingenieurIds = new[] { inactif, ingId }, dateLimite = Jour.AddDays(6) });
        await ing.PostOk($"{u}/commencer");
        await Bd.SqlAsync("UPDATE identity.users SET \"IsActive\" = false WHERE \"Id\" = @id", inactif);
        var pid = (await ing.PostOk($"{u}/projet", new { libelle = "Suivi", clientId = await Prep.ClientAsync(), entite = "APT", typeConstruction = "immeuble" })).Id();
        var e = await EtudeAsync(Dir, pid);
        Assert.Equal((ingId, Iso(Jour.AddDays(6)), "dalles_a_saisir"), (Ingenieur(e), Date(e), e.Texte("etape")));
        await Prep.DalleAsync(pid);
        var devis = await Dir.PostOk("/api/devis", new { projetId = pid });
        Assert.Equal(ingId, devis["ingenieurId"]!.GetValue<Guid>());

        // Du projet vers la demande, puis de la demande vers le projet et ses brouillons.
        await DaterAsync(Dir, pid, Jour.AddDays(9));
        await AffecterAsync(Dir, pid, autreId);
        var d = await Dir.GetOk(u);
        Assert.Equal(Iso(Jour.AddDays(9)), d.Texte("dateLimite"));
        Assert.Equal([autreId, inactif], d["ingenieurs"]!.AsArray().Select(i => i!.Id()));
        await Refuse(Dir.PutAsync($"/api/etudes/projets/{pid}/ingenieur", new { userId = (Guid?)null }), HttpStatusCode.Conflict, "la demande en cours garde un ingénieur");
        await Dir.PutOk($"{u}/date-limite", new { date = Jour.AddDays(12) });
        Assert.Equal((autreId, Iso(Jour.AddDays(12))), (Ingenieur(await EtudeAsync(Dir, pid)), Date(await EtudeAsync(Dir, pid))));
        await Dir.PutOk($"{u}/affectation", new { ingenieurIds = new[] { ingId, autreId }, dateLimite = Jour.AddDays(12) });
        Assert.Equal(ingId, Ingenieur(await EtudeAsync(Dir, pid)));
        Assert.Equal(ingId, (await Dir.GetOk($"/api/devis/{devis.Id()}"))["ingenieurId"]!.GetValue<Guid>());

        // Envoyée, la demande est figée : le projet continue seul.
        await ing.PostOk($"{u}/envoyer");
        await AffecterAsync(Dir, pid, autreId);
        await DaterAsync(Dir, pid, Jour.AddDays(20));
        d = await Dir.GetOk(u);
        Assert.Equal((ingId, Iso(Jour.AddDays(12))), (d["ingenieurs"]!.AsArray()[0]!.Id(), d.Texte("dateLimite")));
        // Une demande déjà envoyée donne son ingénieur à son projet, pas une date qu'elle a tenue.
        var tenue = (await Dir.PostOk(Plan, new { libelle = "Tenue" })).Id();
        await Dir.PutOk($"{Plan}/{tenue}/affectation", new { ingenieurIds = new[] { ingId }, dateLimite = Jour.AddDays(-3) });
        await ing.PostOk($"{Plan}/{tenue}/commencer");
        await ing.PostOk($"{Plan}/{tenue}/envoyer");
        e = await EtudeAsync(Dir, (await ing.PostOk($"{Plan}/{tenue}/projet", new { libelle = "Tenue", clientId = await Prep.ClientAsync(), entite = "APT", typeConstruction = "immeuble" })).Id());
        Assert.Equal(ingId, Ingenieur(e));
        Assert.Null(Date(e));
    }
}
