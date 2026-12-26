using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Page Étude par projet (décidée le 2026-12-26) : qui voit quoi, avancement calculé, date et filtres, chiffre du menu, cloche.</summary>
public class EtudesPageTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static DateOnly Jour => Preparation.Aujourdhui;

    private async Task<(Session S, Guid Id)> CompteAsync(string role)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private async Task<(Guid Id, string Code, List<Guid> Dalles)> ProjetAsync(int dalles = 1)
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var ids = new List<Guid>();
        for (var i = 0; i < dalles; i++) ids.Add(await Prep.DalleAsync(p.Id()));
        return (p.Id(), p.Texte("code"), ids);
    }

    private static Task AffecterAsync(Session s, Guid pid, Guid ing) => s.PutOk($"/api/etudes/projets/{pid}/ingenieur", new { userId = ing });
    private static Task<JsonNode> DaterAsync(Session s, Guid pid, DateOnly? date) => s.PutOk($"/api/etudes/projets/{pid}/date", new { date });
    private static async Task<JsonNode?> LigneAsync(Session s, string code) => (await s.GetOk($"/api/etudes?q={code}"))["items"]!.AsArray().SingleOrDefault();
    private static async Task<string> SituationAsync(Session s, string code) => (await LigneAsync(s, code))!["etude"]!.Texte("situation");
    private static string Etape(JsonNode ligne, Guid dalle) => ligne["dalles"]!.AsArray().Single(d => d!.Id() == dalle)!.Texte("etape");
    private static int Nb(JsonNode page, string code) => page["compteurs"]!.AsArray().Single(c => c!.Texte("code") == code)!["nb"]!.GetValue<int>();
    private async Task<List<JsonNode>> Avis(Session s, Guid pid, string source = "etudes") =>
        (await s.GetOk($"/api/notifications/{source}"))["items"]!.AsArray().Where(a => a!.Texte("lien").Contains(pid.ToString())).Select(a => a!).ToList();

    [FactIntegration]
    public async Task Un_ingenieur_ne_voit_que_ses_projets_les_responsables_voient_tout()
    {
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (autre, _) = await CompteAsync(Roles.Ingenieur);
        var (mien, code, _) = await ProjetAsync();
        var (_, codeAutre, _) = await ProjetAsync();
        await AffecterAsync(Dir, mien, ingId);
        foreach (var role in new[] { Roles.IngenieurChef, Roles.ChefProjet })
        {
            var (s, _) = await CompteAsync(role);
            Assert.NotNull(await LigneAsync(s, code));
            Assert.NotNull(await LigneAsync(s, codeAutre));
            Assert.True((await s.GetOk("/api/etudes"))["peutAffecter"]!.GetValue<bool>());
        }
        // Rien ne passe par un filtre ni par la recherche ; le chiffre du menu dit la même chose que la page.
        var page = await ing.GetOk("/api/etudes");
        Assert.Equal(mien, Assert.Single(page["items"]!.AsArray())!.Id());
        Assert.Equal((false, false, 1), (page["peutAffecter"]!.GetValue<bool>(), page["voitTout"]!.GetValue<bool>(), Nb(page, "")));
        Assert.Null(await LigneAsync(ing, codeAutre));
        Assert.Equal(1, (await ing.GetOk("/api/a-traiter"))["etude"]!.GetValue<int>());
        Assert.Equal(0, (await autre.GetOk("/api/a-traiter"))["etude"]!.GetValue<int>());
        Assert.Empty((await autre.GetOk($"/api/etudes?ingenieur={ingId}"))["items"]!.AsArray());
        Assert.Equal(Nb(await Dir.GetOk("/api/etudes"), ""), (await Dir.GetOk("/api/a-traiter"))["etude"]!.GetValue<int>());
        foreach (var role in new[] { Roles.Dessinateur, Roles.ResponsableAdministratif, Roles.AgentCommercial })
            await Session.Verifier(await (await CompteAsync(role)).S.GetAsync("/api/etudes"), HttpStatusCode.Forbidden, role);
        // Aucun montant dans la page.
        Assert.DoesNotMatch("(?i)montant|prix|total(HT|TTC)", (await Dir.GetOk("/api/etudes")).ToJsonString());
    }

    [FactIntegration]
    public async Task L_avancement_suit_le_devis_la_pre_execution_puis_les_fichiers()
    {
        var vide = await ProjetAsync(0);
        Assert.Equal("dalles_a_saisir", (await LigneAsync(Dir, vide.Code))!["etude"]!.Texte("etape"));
        var (pid, code, d) = await ProjetAsync(2);
        async Task Verifie(string etape, int crans)
        {
            var l = (await LigneAsync(Dir, code))!;
            Assert.Equal((etape, crans, etape), (Etape(l, d[0]), l["dalles"]![0]!["crans"]!.GetValue<int>(), l["etude"]!.Texte("etape")));
        }
        await Verifie("devis_a_faire", 0);
        var devis = (await Dir.PostOk("/api/devis", new { projetId = pid })).Id();
        await Verifie("devis_en_cours", 0);
        await Dir.PostOk($"/api/devis/{devis}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{devis}/envoyer");
        await Verifie("chez_client", 1);
        // Échéance passée : toujours chez le client, signalé.
        await Bd.SqlAsync("UPDATE devis.devis SET \"DateDevis\" = \"DateDevis\" - 60 WHERE \"Id\" = @id", devis);
        Assert.Equal("Devis expiré", (await LigneAsync(Dir, code))!["dalles"]![0]!.Texte("detail"));
        await Bd.SqlAsync("UPDATE devis.devis SET \"DateDevis\" = \"DateDevis\" + 60 WHERE \"Id\" = @id", devis);
        await Dir.PostOk($"/api/devis/{devis}/valider");
        await Verifie("pre_execution", 2);
        await Dir.PostOk($"/api/devis/projet/{pid}/pre-execution");
        var systemes = new[] { new { torons = 4, ancrages = 12m, gaine = 240m } };
        await Dir.PutOk($"/api/devis/projet/{pid}/pre-execution", new { lignes = d.Select(x => new { id = x, surface = 0m, ratioActif = 6m, ratioPassif = 4m, systemes }).ToArray() });
        var ligne = (await LigneAsync(Dir, code))!;
        Assert.Equal((2, "Exports à déposer"), (ligne["depassements"]!.GetValue<int>(), ligne["dalles"]![0]!.Texte("detail")));
        await Dir.PostOk($"/api/devis/projet/{pid}/pre-execution/valider");
        await Verifie("fichiers", 3);
        Assert.Equal("Aucun fichier déposé", (await LigneAsync(Dir, code))!["dalles"]![0]!.Texte("detail"));

        // Une dalle terminée, l'autre non : le projet reste ; les deux, il quitte la page. Rouvrir les fichiers l'y ramène.
        await Bd.SqlAsync("UPDATE projets.dalles SET \"FichiersValidesLe\" = now() WHERE \"Id\" = @id", d[0]);
        ligne = (await LigneAsync(Dir, code))!;
        Assert.Equal((1, "terminee", "fichiers"), (ligne["terminees"]!.GetValue<int>(), Etape(ligne, d[0]), ligne["etude"]!.Texte("etape")));
        Assert.EndsWith($"?suivi={d[0]}#execution", ligne["dalles"]![0]!.Texte("lien"));
        Assert.EndsWith($"?suivi={d[1]}#preexecution", ligne["dalles"]![1]!.Texte("lien"));
        await Bd.SqlAsync("UPDATE projets.dalles SET \"EtapesFaites\" = 1 WHERE \"Id\" = @id", d[1]);
        Assert.Null(await LigneAsync(Dir, code));
        Assert.Equal("terminee", (await Dir.GetOk($"/api/projets/{pid}/etude"))["etude"]!.Texte("situation"));
        await Bd.SqlAsync("UPDATE projets.dalles SET \"FichiersValidesLe\" = NULL WHERE \"Id\" = @id", d[0]);
        Assert.NotNull(await LigneAsync(Dir, code));
        // Bloqué : présent et marqué ; supprimé : absent.
        await Dir.PostOk($"/api/projets/{pid}/bloquer", new { motif = "Impayé" });
        Assert.True((await LigneAsync(Dir, code))!["bloque"]!.GetValue<bool>());
        await Dir.PostOk($"/api/projets/{pid}/supprimer", new { motif = "Essai" });
        Assert.Null(await LigneAsync(Dir, code));
    }

    [FactIntegration]
    public async Task La_date_se_suspend_chez_le_client_puis_se_renouvelle_a_l_acceptation()
    {
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (pid, code, _) = await ProjetAsync();
        var (suite, codeSuite, _) = await ProjetAsync();
        foreach (var p in new[] { pid, suite }) { await AffecterAsync(Dir, p, ingId); }
        Assert.Equal("sans_date", await SituationAsync(Dir, code));
        await DaterAsync(Dir, pid, Jour.AddDays(-2));
        Assert.Equal("retard", await SituationAsync(Dir, code));
        async Task<Guid> EnvoyerAsync(Guid p)
        {
            var id = (await Dir.PostOk("/api/devis", new { projetId = p })).Id();
            await Dir.PostOk($"/api/devis/{id}/relecture", new { valide = true });
            await Dir.PostOk($"/api/devis/{id}/envoyer");
            return id;
        }
        var (d1, d2) = (await EnvoyerAsync(pid), await EnvoyerAsync(suite));
        Assert.Equal("attente_client", await SituationAsync(Dir, code));
        Assert.DoesNotContain(await Avis(cp, pid), a => a.Texte("genre") == "alerte");
        // Fixée pendant l'attente, elle vaut pour la suite.
        await DaterAsync(Dir, suite, Jour.AddDays(1));
        Assert.Equal("attente_client", await SituationAsync(Dir, codeSuite));
        await Dir.PostOk($"/api/devis/{d1}/valider");
        await Dir.PostOk($"/api/devis/{d2}/valider");
        var e = (await LigneAsync(Dir, code))!["etude"]!;
        Assert.Equal(("nouvelle_date", Jour.AddDays(-2).ToString("yyyy-MM-dd")), (e.Texte("situation"), e.Texte("ancienneDate")));
        Assert.Null(e["date"]);
        Assert.Equal("proche", await SituationAsync(Dir, codeSuite));

        // Cloche : ceux qui affectent, sauf qui a validé le devis ; jamais l'ingénieur.
        Assert.Contains("nouvelle date", Assert.Single(await Avis(cp, pid)).Texte("texte"));
        Assert.Empty(await Avis(Dir, pid));
        Assert.DoesNotContain(await Avis(ing, pid), a => a.Texte("genre") == "alerte");
        Assert.Equal("proche", Assert.Single(await Avis(cp, suite)).Texte("niveau"));
        // La même date se fixe de nouveau : elle compte pour la suite.
        await DaterAsync(Dir, pid, Jour.AddDays(-2));
        Assert.Equal("retard", await SituationAsync(Dir, code));
    }

    [FactIntegration]
    public async Task Les_filtres_comptent_et_le_tri_met_les_retards_en_tete()
    {
        var (_, ingId) = await CompteAsync(Roles.Ingenieur);
        var client = await Prep.ClientAsync($"Client {Preparation.Lettres(10)}");
        var nom = (await Dir.GetOk($"/api/partenaires/{client}")).Texte("nom");
        var ids = new Dictionary<string, Guid>();
        foreach (var (cle, ecart) in new (string, int?)[] { ("sans", null), ("loin", 30), ("retard", -1), ("demain", 1) })
        {
            ids[cle] = (await Prep.ProjetAsync(client, "APT")).Id();
            await Prep.DalleAsync(ids[cle]);
            if (cle != "sans") await AffecterAsync(Dir, ids[cle], ingId);
            if (ecart is int e) await DaterAsync(Dir, ids[cle], Jour.AddDays(e));
        }
        var page = await Dir.GetOk($"/api/etudes?q={nom}");
        Assert.Equal(new[] { "retard", "demain", "loin", "sans" }.Select(x => ids[x]), page["items"]!.AsArray().Select(i => i!.Id()));
        Assert.Equal((4, 1, 1, 1, 4, 0), (Nb(page, ""), Nb(page, "a_affecter"), Nb(page, "retard"), Nb(page, "sans_date"), Nb(page, "devis_a_faire"), Nb(page, "chez_client")));
        async Task<Guid[]> F(string filtre) => (await Dir.GetOk($"/api/etudes?q={nom}&{filtre}"))["items"]!.AsArray().Select(i => i!.Id()).ToArray();
        Assert.Equal([ids["sans"]], await F("filtre=a_affecter"));
        Assert.Equal([ids["retard"]], await F("filtre=retard"));
        Assert.Equal([ids["sans"]], await F("filtre=sans_date"));
        Assert.Equal(4, (await F("filtre=devis_a_faire")).Length);
        Assert.Equal([ids["retard"], ids["demain"], ids["loin"]], await F($"ingenieur={ingId}"));
    }

    [FactIntegration]
    public async Task Une_seule_alerte_pour_l_echeance_d_une_demande_devenue_projet()
    {
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (second, secondId) = await CompteAsync(Roles.Ingenieur);
        var id = (await Dir.PostOk("/api/planning", new { libelle = "Alerte" })).Id();
        await Dir.PutOk($"/api/planning/{id}/affectation", new { ingenieurIds = new[] { ingId, secondId }, dateLimite = Jour.AddDays(-1) });
        await ing.PostOk($"/api/planning/{id}/commencer");
        async Task<int> Alertes(Session s, Guid? pid) => (await Avis(s, id, "planning")).Count(a => a.Texte("genre") == "alerte") + (pid is Guid p ? (await Avis(s, p)).Count(a => a.Texte("genre") == "alerte") : 0);
        foreach (var s in new[] { cp, ing, second }) Assert.Equal(1, await Alertes(s, null));
        var projet = (await Dir.PostOk($"/api/planning/{id}/projet", new { libelle = "Alerte", clientId = await Prep.ClientAsync(), entite = "APT", typeConstruction = "immeuble" })).Id();
        foreach (var s in new[] { cp, ing, second }) Assert.Equal(1, await Alertes(s, projet));
        Assert.Equal("retard", (await Avis(ing, projet)).Single(a => a.Texte("genre") == "alerte").Texte("niveau"));
        // Affectation reçue : un seul avis, celui de l'étude ; pas à qui affecte.
        Assert.Single(await Avis(ing, projet), a => a.Texte("genre") == "affecte");
        Assert.DoesNotContain(await Avis(ing, id, "planning"), a => a.Texte("genre") == "affecte");
        // Sept jours après son début, l'alerte se tait, dans l'étude comme dans le planning ; un projet bloqué n'en donne pas.
        await Bd.SqlAsync("UPDATE projets.projets SET \"DateEtude\" = \"DateEtude\" - 9, \"DateEtudeFixeeLe\" = now() - interval '9 days' WHERE \"Id\" = @id", projet);
        await Bd.SqlAsync("UPDATE projets.demandes_planning SET \"DateLimite\" = \"DateLimite\" - 9 WHERE \"Id\" = @id", id);
        Assert.Equal(0, await Alertes(cp, projet));
        await Dir.PutOk($"/api/etudes/projets/{projet}/date", new { date = Jour });
        Assert.Equal(1, await Alertes(cp, projet));
        await Dir.PostOk($"/api/projets/{projet}/bloquer", new { motif = "Impayé" });
        Assert.Empty((await Avis(cp, projet)));
    }

    [FactIntegration]
    public async Task L_etude_suit_les_dalles_extraites_et_la_repartition_montre_les_deux_ingenieurs()
    {
        var (chef, _) = await CompteAsync(Roles.IngenieurChef);
        var (_, etudeId) = await CompteAsync(Roles.Ingenieur);
        var (_, exeId) = await CompteAsync(Roles.Ingenieur);
        var (pid, code, d) = await ProjetAsync(2);
        await AffecterAsync(Dir, pid, etudeId);
        await DaterAsync(Dir, pid, Jour.AddDays(4));
        await Dir.PostOk($"/api/projets/{pid}/equipe", new { fonction = "ingenieur", userId = exeId });
        var ligne = (await chef.GetOk("/api/repartition/ingenieurs"))["projets"]!.AsArray().Single(p => p!.Id() == pid)!;
        Assert.Equal((exeId, etudeId), (ligne["ingenieurs"]![0]!["userId"]!.GetValue<Guid>(), ligne["etude"]!["ingenieur"]!.Id()));
        var item = (await Dir.GetOk($"/api/projets?q={code}"))["items"]!.AsArray().Single()!;
        Assert.False(string.IsNullOrEmpty(item.Texte("ingenieurs")) || string.IsNullOrEmpty(item.Texte("ingenieurEtude")) || item.Texte("ingenieurs") == item.Texte("ingenieurEtude"));
        var neuf = (await Dir.PostOk($"/api/projets/{pid}/extraire", new { dalles = new[] { d[1] }, entite = "APT", libelle = "Extrait" })).Id();
        var e = (await Dir.GetOk($"/api/projets/{neuf}/etude"))["etude"]!;
        Assert.Equal((etudeId, Jour.AddDays(4).ToString("yyyy-MM-dd")), (e["ingenieur"]!.Id(), e.Texte("date")));
    }
}
