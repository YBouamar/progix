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
        Assert.Equal("proche", Assert.Single(await Avis(ing, suite), a => a.Texte("genre") == "alerte").Texte("niveau"));
        // La même date se fixe de nouveau : elle compte pour la suite.
        await DaterAsync(Dir, pid, Jour.AddDays(-2));
        Assert.Equal("retard", await SituationAsync(Dir, code));
    }

    [FactIntegration]
    public async Task Les_filtres_comptent_et_les_jours_se_suivent_sous_les_projets_a_planifier()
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
        Assert.Equal(new[] { "sans", "retard", "demain", "loin" }.Select(x => ids[x]), page["items"]!.AsArray().Select(i => i!.Id()));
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
        // Un retard ancien reste, toujours une seule fois.
        await Bd.SqlAsync("UPDATE projets.projets SET \"DateEtude\" = \"DateEtude\" - 9, \"DateEtudeFixeeLe\" = now() - interval '9 days' WHERE \"Id\" = @id", projet);
        await Bd.SqlAsync("UPDATE projets.demandes_planning SET \"DateLimite\" = \"DateLimite\" - 9 WHERE \"Id\" = @id", id);
        foreach (var s in new[] { cp, ing, second }) Assert.Equal(1, await Alertes(s, projet));
        // Le jour même et la veille, l'étude ne prévient que son ingénieur : le planning prévient les autres, personne ne reste sans avis.
        foreach (var n in new[] { 0, 1 })
        {
            await Dir.PutOk($"/api/etudes/projets/{projet}/date", new { date = Jour.AddDays(n) });
            foreach (var s in new[] { cp, ing, second }) Assert.Equal(1, await Alertes(s, projet));
            Assert.Single(await Avis(cp, id, "planning"), a => a.Texte("genre") == "alerte");
            Assert.Single(await Avis(ing, projet), a => a.Texte("genre") == "alerte");
        }
        // Bloqué, le projet n'en donne pas.
        await Dir.PostOk($"/api/projets/{projet}/bloquer", new { motif = "Impayé" });
        foreach (var s in new[] { cp, ing }) Assert.DoesNotContain(await Avis(s, projet), a => a.Texte("genre") == "alerte");
        foreach (var s in new[] { cp, ing, second }) Assert.Equal(1, await Alertes(s, projet));
    }

    /// <summary>La date se déplace sans passer par l'écran : le temps a passé depuis qu'elle a été fixée.</summary>
    private Task VieillirAsync(Guid pid, int ecart) => Bd.SqlAsync($"UPDATE projets.projets SET \"DateEtude\" = DATE '{Jour.AddDays(ecart):yyyy-MM-dd}', \"DateEtudeFixeeLe\" = now() - interval '60 days' WHERE \"Id\" = @id", pid);

    [FactIntegration]
    public async Task Veille_jour_meme_puis_retard_trois_avis_et_leurs_destinataires()
    {
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (chef, _) = await CompteAsync(Roles.IngenieurChef);
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (autre, _) = await CompteAsync(Roles.Ingenieur);
        var (pid, _, _) = await ProjetAsync();
        await AffecterAsync(Dir, pid, ingId);
        await DaterAsync(Dir, pid, Jour.AddDays(2));
        async Task<JsonNode?> Alerte(Session s) => (await Avis(s, pid)).SingleOrDefault(a => a.Texte("genre") == "alerte");
        var responsables = new[] { cp, chef, Dir };
        Assert.Null(await Alerte(ing));
        var vus = new HashSet<string>();
        foreach (var (ecart, texte, niveau) in new[] { (1, "demain", "proche"), (0, "aujourd'hui", "proche"), (-1, "En retard", "retard") })
        {
            await VieillirAsync(pid, ecart);
            var a = (await Alerte(ing))!;
            Assert.Contains(texte, a.Texte("texte"));
            Assert.Equal(niveau, a.Texte("niveau"));
            // Chaque avis a son identifiant : chacun sa notification ; relu, il ne sonne pas de nouveau.
            Assert.True(vus.Add(a.Texte("id")));
            Assert.Equal(a.ToJsonString(), (await Alerte(ing))!.ToJsonString());
            foreach (var s in responsables) Assert.Equal(niveau == "retard", await Alerte(s) is not null);
            Assert.Null(await Alerte(autre));
        }
        // Un retard ancien reste tant que l'étude n'est pas terminée, sans changer d'identifiant d'un jour à l'autre.
        await VieillirAsync(pid, -40);
        foreach (var s in responsables.Append(ing)) Assert.EndsWith($"-etude-retard-{Jour.AddDays(-40):yyyyMMdd}", (await Alerte(s))!.Texte("id"));
        await Bd.SqlAsync("UPDATE projets.dalles SET \"FichiersValidesLe\" = now() WHERE \"ProjetId\" = @id", pid);
        foreach (var s in responsables.Append(ing)) Assert.Null(await Alerte(s));

        // Sans ingénieur, ou s'il a quitté l'entreprise : ceux qui affectent sont prévenus dès la veille.
        var (sans, _, _) = await ProjetAsync();
        await VieillirAsync(sans, 1);
        foreach (var s in responsables) Assert.Contains("aucun ingénieur affecté", Assert.Single(await Avis(s, sans)).Texte("texte"));
        var (_, partiId) = await CompteAsync(Roles.Ingenieur);
        await AffecterAsync(Dir, sans, partiId);
        Assert.Empty(await Avis(cp, sans));
        await Bd.SqlAsync("UPDATE identity.users SET \"IsActive\" = false WHERE \"Id\" = @id", partiId);
        Assert.Contains("compte désactivé", Assert.Single(await Avis(cp, sans)).Texte("texte"));
    }

    [FactIntegration]
    public async Task Qui_fixe_la_date_ne_recoit_pas_l_avis_du_moment_mais_les_suivants()
    {
        var (chef, chefId) = await CompteAsync(Roles.IngenieurChef);
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var (pid, _, _) = await ProjetAsync();
        await AffecterAsync(Dir, pid, chefId);
        async Task<string?> Alerte(Session s) => (await Avis(s, pid)).SingleOrDefault(a => a.Texte("genre") == "alerte")?.Texte("id");
        async Task Fixee(string quand) => await Bd.SqlAsync($"UPDATE projets.projets SET \"DateEtudeFixeeLe\" = {quand} WHERE \"Id\" = @id", pid);
        // Fixée ce matin pour demain : rien ; le lendemain et le surlendemain, le jour même puis le retard.
        await DaterAsync(chef, pid, Jour.AddDays(1));
        Assert.Null(await Alerte(chef));
        await Bd.SqlAsync($"UPDATE projets.projets SET \"DateEtude\" = DATE '{Jour:yyyy-MM-dd}' WHERE \"Id\" = @id", pid);
        await Fixee("now() - interval '1 day'");
        Assert.Contains("-etude-jour-", await Alerte(chef));
        await Bd.SqlAsync($"UPDATE projets.projets SET \"DateEtude\" = DATE '{Jour.AddDays(-1):yyyy-MM-dd}' WHERE \"Id\" = @id", pid);
        await Fixee("now() - interval '2 days'");
        Assert.Contains("-etude-retard-", await Alerte(chef));
        // Fixée dans le passé : celui qui l'a fait le sait ; les autres responsables sont prévenus.
        await DaterAsync(chef, pid, Jour.AddDays(-3));
        Assert.Null(await Alerte(chef));
        Assert.Contains("-etude-retard-", await Alerte(cp));
    }

    [FactIntegration]
    public async Task Beaucoup_de_retards_ne_chassent_pas_les_autres_avis()
    {
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var ids = new List<Guid>();
        for (var i = 0; i < 55; i++) { var p = await ProjetAsync(0); ids.Add(p.Id); await AffecterAsync(Dir, p.Id, ingId); if (i < 54) await VieillirAsync(p.Id, -20); }
        var avis = (await ing.GetOk("/api/notifications/etudes"))["items"]!.AsArray();
        Assert.Equal(54, avis.Count(a => a!.Texte("genre") == "alerte"));
        Assert.Contains(avis, a => a!.Texte("genre") == "affecte" && a!.Texte("lien").Contains(ids[^1].ToString()));
    }

    [FactIntegration]
    public async Task La_liste_se_range_par_jour_et_l_agenda_par_periode()
    {
        var (_, ingId) = await CompteAsync(Roles.Ingenieur);
        var client = await Prep.ClientAsync($"Client {Preparation.Lettres(10)}");
        var nom = (await Dir.GetOk($"/api/partenaires/{client}")).Texte("nom");
        async Task<Guid> NeufAsync(int? ecart, bool affecte)
        {
            var id = (await Prep.ProjetAsync(client, "APT")).Id();
            await Prep.DalleAsync(id);
            if (affecte) await AffecterAsync(Dir, id, ingId);
            if (ecart is int e) await DaterAsync(Dir, id, Jour.AddDays(e));
            return id;
        }
        var sansA = await NeufAsync(null, false);
        var sansB = await NeufAsync(null, true);
        for (var i = 0; i < 10; i++) await NeufAsync(null, true);
        var (retard, auj, demain) = (await NeufAsync(-3, true), await NeufAsync(0, false), await NeufAsync(1, true));
        var chezClient = await NeufAsync(1, true);
        var devis = (await Dir.PostOk("/api/devis", new { projetId = chezClient })).Id();
        await Dir.PostOk($"/api/devis/{devis}/relecture", new { valide = true });
        await Dir.PostOk($"/api/devis/{devis}/envoyer");

        var page = await Dir.GetOk($"/api/etudes?q={nom}");
        var items = page["items"]!.AsArray();
        // Sans ingénieur d'abord ; dix montrés sur douze ; puis les jours ; la date suspendue à part.
        Assert.Equal(sansA, items[0]!.Id());
        Assert.Equal([retard, auj, demain, chezClient], items.Skip(10).Select(i => i!.Id()));
        Assert.Equal([("a_planifier", null, 12, 10), ("jour", $"{Jour.AddDays(-3):yyyy-MM-dd}", 1, 1), ("jour", $"{Jour:yyyy-MM-dd}", 1, 1), ("jour", $"{Jour.AddDays(1):yyyy-MM-dd}", 1, 1), ("client", null, 1, 1)],
            page["groupes"]!.AsArray().Select(g => (g!.Texte("code"), g!["date"]?.GetValue<string>(), g["nb"]!.GetValue<int>(), g["montres"]!.GetValue<int>())));
        Assert.Equal((16, 3), (page["total"]!.GetValue<int>(), page["totalDates"]!.GetValue<int>()));
        Assert.Equal(16, (await Dir.GetOk($"/api/etudes?q={nom}&toutAPlanifier=true"))["items"]!.AsArray().Count);
        async Task<Guid[]> F(string filtre) => (await Dir.GetOk($"/api/etudes?q={nom}&{filtre}"))["items"]!.AsArray().Select(i => i!.Id()).ToArray();
        Assert.Equal([retard], await F("quand=retard"));
        Assert.Equal([auj], await F("quand=aujourdhui"));
        Assert.Equal([auj, demain], await F($"livraisonDu={Jour:yyyy-MM-dd}&livraisonAu={Jour.AddDays(1):yyyy-MM-dd}"));
        Assert.Equal([sansA, auj], await F("filtre=a_affecter"));
        Assert.Contains(sansB, await F("quand=sans_date&toutAPlanifier=true"));

        // Agenda : bornes comprises, la date suspendue à son jour, les projets sans date à part.
        async Task<JsonNode> Agenda(int du, int au, string plus = "") => await Dir.GetOk($"/api/etudes?q={nom}&du={Jour.AddDays(du):yyyy-MM-dd}&au={Jour.AddDays(au):yyyy-MM-dd}{plus}");
        var agenda = await Agenda(-3, 1);
        Assert.Equal([retard, auj, demain, chezClient], agenda["items"]!.AsArray().Select(i => i!.Id()));
        Assert.Equal("attente_client", agenda["items"]![3]!.Texte("situation"));
        Assert.Equal(12, agenda["sansDate"]!.AsArray().Count);
        Assert.EndsWith("#commercial", agenda["items"]![0]!.Texte("lien"));
        Assert.Equal([auj], (await Agenda(-2, 0))["items"]!.AsArray().Select(i => i!.Id()));
        Assert.Equal([retard], (await Agenda(-3, 1, "&filtre=retard"))["items"]!.AsArray().Select(i => i!.Id()));
    }

    [FactIntegration]
    public async Task L_agenda_ne_montre_a_un_ingenieur_que_ses_projets()
    {
        var (ing, ingId) = await CompteAsync(Roles.Ingenieur);
        var (mien, _, _) = await ProjetAsync();
        var (sien, _, _) = await ProjetAsync();
        var (autre, _, _) = await ProjetAsync();
        foreach (var p in new[] { mien, sien }) await AffecterAsync(Dir, p, ingId);
        await DaterAsync(Dir, mien, Jour);
        await DaterAsync(Dir, autre, Jour);
        var agenda = await ing.GetOk($"/api/etudes?du={Jour:yyyy-MM-dd}&au={Jour:yyyy-MM-dd}");
        Assert.Equal((mien, sien), (Assert.Single(agenda["items"]!.AsArray())!.Id(), Assert.Single(agenda["sansDate"]!.AsArray())!.Id()));
        Assert.DoesNotMatch("(?i)montant|prix|total(HT|TTC)", agenda.ToJsonString());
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
