using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Messagerie entre utilisateurs (décidée le 2026-12-24) : seuls les participants lisent, route par route, directeur et administrateur compris.</summary>
public class ConversationsTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string U = "/api/conversations";
    private const string Avis = "/api/notifications/messagerie";

    private sealed record Compte(Session S, Guid Id, string Nom);

    private async Task<Compte> CompteAsync(string role = Roles.Dessinateur, WebApplicationFactory<Program>? api = null, string? entite = null)
    {
        var login = await Prep.UtilisateurAsync(role, entite);
        Session s;
        if (api is null) s = await Bd.ConnecterAsync(login);
        else
        {
            s = new Session(api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true }), login);
            await s.ConnecterAsync(BaseDeTest.MotDePasse);
        }
        var moi = await s.GetOk("/api/auth/me");
        return new Compte(s, moi.Id(), moi.Texte("fullName"));
    }

    private static string Secret(string mot = "secret") => $"{mot}-{Preparation.Lettres(10)}";
    private static async Task Refuse(Task<HttpResponseMessage> r, HttpStatusCode code, string quoi) => await Session.Verifier(await r, code, quoi);

    /// <summary>Premier message à une personne : rend l'identifiant de la conversation et le message.</summary>
    private static async Task<(Guid Conversation, JsonNode Message)> EcrireAAsync(Compte de, Compte a, string texte, Guid? cle = null)
    {
        var r = await de.S.PostOk($"{U}/directes/{a.Id}/messages", new { texte, cle });
        return (r["conversationId"]!.GetValue<Guid>(), r["message"]!);
    }

    private static async Task<JsonNode> EcrireAsync(Compte de, Guid conversation, string texte, Guid? cle = null, Guid? depotId = null) =>
        (await de.S.PostOk($"{U}/{conversation}/messages", new { texte, cle, depotId }))["message"]!;

    private static async Task<Guid> GroupeAsync(Compte cree, string nom, params Compte[] autres) =>
        (await cree.S.PostOk(U, new { nom, participantIds = autres.Select(a => a.Id) })).Id();

    private static async Task<List<JsonNode>> FilAsync(Compte c, Guid conversation, string suite = "") =>
        (await c.S.GetOk($"{U}/{conversation}/messages{suite}"))["items"]!.AsArray().Select(m => m!).ToList();
    private static async Task<List<string?>> TextesAsync(Compte c, Guid conversation) =>
        (await FilAsync(c, conversation)).Where(m => !m["evenement"]!.GetValue<bool>()).Select(m => m["texte"]?.GetValue<string>()).ToList();
    private static async Task<int> NonLusAsync(Compte c) => (await c.S.GetOk($"{U}/non-lus"))["messages"]!.GetValue<int>();
    private static async Task<List<JsonNode>> AvisAsync(Compte c) => (await c.S.GetOk(Avis))["items"]!.AsArray().Select(a => a!).ToList();
    private static async Task<JsonNode?> LigneAsync(Compte c, Guid conversation) => (await c.S.GetOk(U)).AsArray().FirstOrDefault(x => x!.Id() == conversation);
    private static async Task LireToutAsync(Compte c, Guid conversation) => await c.S.PostAsync($"{U}/{conversation}/lue", new { jusqua = 100000 });

    private async Task DesactiverAsync(Compte c)
    {
        var u = (await Dir.GetOk("/api/users")).AsArray().First(x => x!.Id() == c.Id)!;
        await Dir.PutOk($"/api/users/{c.Id}", new { fullName = c.Nom, email = u.Texte("email"), role = u.Texte("role"), isActive = false });
    }

    /// <summary>Toutes les routes d'une conversation, lecture et écriture : 404 partout, et la même réponse que pour une conversation qui n'existe pas.</summary>
    private static async Task RienAsync(Session s, string qui, Guid conversation, Guid message, IEnumerable<string> interdits)
    {
        async Task<List<HttpResponseMessage>> Essayer(Guid c, Guid m) =>
        [
            await s.GetAsync($"{U}/{c}"), await s.GetAsync($"{U}/{c}/messages"), await s.GetAsync($"{U}/{c}/messages?avant=1000"), await s.GetAsync($"{U}/{c}/messages?apres=0&depuis=0"),
            await s.PostAsync($"{U}/{c}/messages", new { texte = "x" }), await s.PostAsync($"{U}/{c}/messages", new { texte = "" }), await s.DeleteAsync($"{U}/{c}/messages/{m}"),
            await s.PostAsync($"{U}/{c}/lue", new { jusqua = 1 }), await s.PutAsync($"{U}/{c}/sourdine", new { active = true }), await s.PutAsync($"{U}/{c}/nom", new { nom = "Vol" }),
            await s.PutAsync($"{U}/{c}/nom", new { nom = "" }), await s.PostAsync($"{U}/{c}/participants", new { ids = new[] { Guid.NewGuid() } }),
            await s.DeleteAsync($"{U}/{c}/participants/{Guid.NewGuid()}"), await s.PostAsync($"{U}/{c}/quitter"),
        ];
        var vrais = await Essayer(conversation, message);
        var faux = await Essayer(Guid.NewGuid(), Guid.NewGuid());
        for (var i = 0; i < vrais.Count; i++)
        {
            var quoi = $"{qui} : {vrais[i].RequestMessage!.Method} {vrais[i].RequestMessage!.RequestUri}";
            await Session.Verifier(vrais[i], HttpStatusCode.NotFound, quoi);
            Assert.Equal(faux[i].StatusCode, vrais[i].StatusCode);
            Assert.Equal((await faux[i].Content.ReadAsStringAsync()).Length, (await vrais[i].Content.ReadAsStringAsync()).Length);
        }
        foreach (var chemin in new[] { U, $"{U}/non-lus", $"{U}/personnes", Avis, "/api/notifications/messages", "/api/notifications/etapes", "/api/notifications/taches", "/api/a-traiter", "/api/tableau-de-bord" })
        {
            var corps = await (await s.GetAsync(chemin)).Content.ReadAsStringAsync();
            foreach (var mot in interdits.Append(conversation.ToString()).Append(conversation.ToString("N")).Append(message.ToString()))
                Assert.False(corps.Contains(mot), $"{qui} : « {mot} » rendu par {chemin}");
        }
    }

    [FactIntegration]
    public async Task Ni_le_directeur_ni_l_administrateur_ne_lisent_une_conversation_dont_ils_ne_sont_pas()
    {
        var (a, b, c) = (await CompteAsync(), await CompteAsync(Roles.Ingenieur), await CompteAsync(Roles.GestionnaireStock));
        var admin = await CompteAsync(Roles.Administrateur);
        var cp = await CompteAsync(Roles.ChefProjet);
        var (deux, m1) = await EcrireAAsync(a, b, Secret());
        var nomGroupe = Secret("groupe");
        var groupe = await GroupeAsync(a, nomGroupe, b, c);
        var m2 = await EcrireAsync(b, groupe, Secret());
        Assert.Equal([m1.Texte("texte")], await TextesAsync(b, deux));
        Assert.Equal([m2.Texte("texte")], await TextesAsync(c, groupe));

        foreach (var (s, qui) in new[] { (Dir, "directeur"), (admin.S, "administrateur"), (cp.S, "chef de projet") })
        {
            await RienAsync(s, qui, deux, m1.Id(), [m1.Texte("texte")]);
            await RienAsync(s, qui, groupe, m2.Id(), [nomGroupe, m2.Texte("texte")]);
            Assert.Empty((await s.GetOk(U)).AsArray());
            Assert.Equal(0, (await s.GetOk($"{U}/non-lus"))["messages"]!.GetValue<int>());
            Assert.Empty((await s.GetOk(Avis))["items"]!.AsArray());
            // La conversation de deux autres personnes ne se devine pas par leur identifiant.
            foreach (var p in new[] { a, b }) Assert.Null((await s.GetOk($"{U}/directes/{p.Id}"))["conversationId"]);
            // La recherche globale ne connaît pas les messages.
            foreach (var chemin in new[] { "/api/recherche", "/api/projets", "/api/partenaires", "/api/devis", "/api/taches" })
                Assert.DoesNotContain(m1.Texte("texte"), await (await s.GetAsync($"{chemin}?q={m1.Texte("texte")}")).Content.ReadAsStringAsync());
        }
        // La personne d'une seule des deux conversations ne voit pas l'autre.
        await RienAsync(c.S, "participant du groupe seulement", deux, m1.Id(), [m1.Texte("texte")]);
        using var anonyme = Bd.Api.CreateClient();
        foreach (var chemin in new[] { U, $"{U}/{deux}", $"{U}/{deux}/messages", $"{U}/personnes", $"{U}/non-lus", Avis })
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonyme.GetAsync(chemin)).StatusCode);
    }

    [FactIntegration]
    public async Task Une_personne_retiree_ou_partie_ne_lit_plus_rien_et_une_arrivee_lit_a_partir_de_son_arrivee()
    {
        var (a, b, c, d) = (await CompteAsync(), await CompteAsync(), await CompteAsync(), await CompteAsync(Roles.Administrateur));
        var nom = Secret("groupe");
        var g = await GroupeAsync(a, nom, b, c);
        var avant = await EcrireAsync(b, g, Secret("avant"));

        // Arrivée : rien d'avant, ni par le fil, ni par les compteurs, ni par la cloche.
        await a.S.PostOk($"{U}/{g}/participants", new { ids = new[] { d.Id } });
        Assert.Equal((0, 0), (await NonLusAsync(d), (await AvisAsync(d)).Count));
        var fil = Assert.Single(await FilAsync(d, g));
        Assert.Equal($"{a.Nom} a ajouté {d.Nom}.", fil.Texte("texte"));
        foreach (var suite in new[] { "?avant=1000", $"?avant={avant["numero"]!.GetValue<long>() + 1}", "?apres=0&depuis=0", "?apres=-5" })
            Assert.DoesNotContain(await FilAsync(d, g, suite), m => m.Id() == avant.Id());
        await b.S.DeleteAsync($"{U}/{g}/messages/{avant.Id()}");
        Assert.Empty((await d.S.GetOk($"{U}/{g}/messages?apres=1000&depuis=0"))["supprimes"]!.AsArray());
        await Refuse(d.S.DeleteAsync($"{U}/{g}/messages/{avant.Id()}"), HttpStatusCode.NotFound, "message d'avant l'arrivée");
        var pour = await EcrireAsync(b, g, Secret("apres"));
        Assert.Equal([pour.Texte("texte")], await TextesAsync(d, g));
        Assert.Equal(1, await NonLusAsync(d));
        var sien = await EcrireAsync(d, g, Secret("sien"));

        // Retirée : plus rien, pas même ses propres messages.
        await a.S.DeleteAsync($"{U}/{g}/participants/{d.Id}");
        await RienAsync(d.S, "personne retirée", g, sien.Id(), [nom, pour.Texte("texte"), sien.Texte("texte")]);
        Assert.Equal((0, 0), (await NonLusAsync(d), (await AvisAsync(d)).Count));
        // Revenue : elle lit à partir de son retour.
        await a.S.PostOk($"{U}/{g}/participants", new { ids = new[] { d.Id } });
        Assert.Empty(await TextesAsync(d, g));
        // Partie d'elle-même.
        await Refuse(c.S.PostAsync($"{U}/{g}/quitter"), HttpStatusCode.NoContent, "départ");
        await RienAsync(c.S, "personne partie", g, pour.Id(), [nom, pour.Texte("texte")]);
    }

    [FactIntegration]
    public async Task Un_compte_desactive_n_accede_plus_a_rien_et_l_historique_reste_lisible_par_l_autre()
    {
        var (a, b, c) = (await CompteAsync(), await CompteAsync(), await CompteAsync());
        var (deux, m) = await EcrireAAsync(b, a, Secret());
        var g = await GroupeAsync(b, "Trio", a, c);
        await DesactiverAsync(b);
        foreach (var chemin in new[] { U, $"{U}/{deux}", $"{U}/{deux}/messages", $"{U}/non-lus", $"{U}/personnes", Avis, "/api/evenements" })
            await Refuse(b.S.GetAsync(chemin), HttpStatusCode.Unauthorized, chemin);
        await Refuse(b.S.PostAsync($"{U}/{deux}/messages", new { texte = "x" }), HttpStatusCode.Unauthorized, "écrire, compte désactivé");

        Assert.Equal([m.Texte("texte")], await TextesAsync(a, deux));
        var detail = await a.S.GetOk($"{U}/{deux}");
        Assert.Equal((b.Nom, false, false), (detail["autre"]!.Texte("nom"), detail["autre"]!["actif"]!.GetValue<bool>(), detail["gestes"]!["ecrire"]!.GetValue<bool>()));
        foreach (var chemin in new[] { $"{U}/{deux}/messages", $"{U}/directes/{b.Id}/messages" })
        {
            var r = await a.S.PostAsync(chemin, new { texte = "x" });
            await Session.Verifier(r, HttpStatusCode.Conflict, chemin);
            Assert.Contains("désactivé", await Session.Message(r));
        }
        Assert.Equal(deux, (await a.S.GetOk($"{U}/directes/{b.Id}"))["conversationId"]!.GetValue<Guid>());
        // Sans conversation, un compte désactivé ne se distingue pas d'un compte inconnu.
        await Refuse(c.S.GetAsync($"{U}/directes/{b.Id}"), HttpStatusCode.NotFound, "compte désactivé");
        await Refuse(c.S.PostAsync($"{U}/directes/{b.Id}/messages", new { texte = "x" }), HttpStatusCode.NotFound, "écrire à un compte désactivé");
        Assert.DoesNotContain((await a.S.GetOk($"{U}/personnes")).AsArray(), p => p!.Id() == b.Id);
        // Le groupe continue ; le plus ancien participant actif le gère.
        await EcrireAsync(a, g, "On continue");
        var gere = new[] { a, c }.Single(x => x.S.GetOk($"{U}/{g}").Result["gestes"]!["gerer"]!.GetValue<bool>());
        await gere.S.PutOk($"{U}/{g}/nom", new { nom = "Duo" });
    }

    [FactIntegration]
    public async Task Une_seule_conversation_par_paire_meme_avec_des_premiers_messages_simultanes()
    {
        for (var essai = 0; essai < 5; essai++)
        {
            var (a, b) = (await CompteAsync(), await CompteAsync());
            Assert.Null((await a.S.GetOk($"{U}/directes/{b.Id}"))["conversationId"]);
            Assert.Empty((await a.S.GetOk(U)).AsArray());
            var envois = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => i % 2 == 0 ? EcrireAAsync(a, b, $"a{i}") : EcrireAAsync(b, a, $"b{i}")));
            Assert.Single(envois.Select(e => e.Conversation).Distinct());
            Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM messagerie.conversations c WHERE EXISTS (SELECT 1 FROM messagerie.participants p WHERE p.\"ConversationId\" = c.\"Id\" AND p.\"UserId\" = @id)", a.Id));
            var fil = await FilAsync(a, envois[0].Conversation);
            Assert.Equal(Enumerable.Range(1, 8).Select(n => (long)n), fil.Select(m => m["numero"]!.GetValue<long>()));
        }
    }

    [FactIntegration]
    public async Task Le_meme_envoi_repete_ne_cree_qu_un_message()
    {
        var (a, b, c) = (await CompteAsync(), await CompteAsync(), await CompteAsync());
        var cle = Guid.NewGuid();
        var envois = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => EcrireAAsync(a, b, "Bonjour", cle)));
        Assert.Single(envois.Select(e => e.Message.Id()).Distinct());
        var id = envois[0].Conversation;
        Assert.Equal(envois[0].Message.Id(), (await EcrireAsync(a, id, "Bonjour", cle)).Id());
        Assert.Single(await TextesAsync(b, id));
        // Cet identifiant n'est rendu qu'à son auteur.
        Assert.Equal((cle, true), (Assert.Single(await FilAsync(a, id))["cle"]!.GetValue<Guid>(), Assert.Single(await FilAsync(b, id))["cle"] is null));
        // L'identifiant d'envoi appartient à son auteur : une autre personne qui le reprend n'obtient pas ce message.
        Assert.NotEqual(envois[0].Message.Id(), (await EcrireAsync(b, id, "Réponse", cle)).Id());
        // Repris dans une autre conversation, il est refusé sans rien rendre.
        await Refuse(a.S.PostAsync($"{U}/directes/{c.Id}/messages", new { texte = "x", cle }), HttpStatusCode.Conflict, "clé déjà utilisée");
        Assert.Empty((await c.S.GetOk(U)).AsArray());
        // Double clic sur la création d'un groupe.
        var saisie = new { nom = "Double", participantIds = new[] { b.Id, c.Id }, cle = Guid.NewGuid() };
        var groupes = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => a.S.PostOk(U, saisie)));
        Assert.Single(groupes.Select(x => x.Id()).Distinct());
    }

    [FactIntegration]
    public async Task Saisies_refusees()
    {
        var (a, b, c) = (await CompteAsync(), await CompteAsync(), await CompteAsync());
        var directe = $"{U}/directes/{b.Id}/messages";
        foreach (var texte in new[] { null, "  ", new string('x', 4001) }) await Refuse(a.S.PostAsync(directe, new { texte }), HttpStatusCode.BadRequest, "texte refusé");
        Assert.Empty((await b.S.GetOk(U)).AsArray());
        var (id, m) = await EcrireAAsync(a, b, new string('x', 4000));
        Assert.Equal(4000, m.Texte("texte").Length);
        Assert.Equal("ab", (await EcrireAsync(a, id, "a\0b")).Texte("texte"));
        await Refuse(a.S.PostAsync($"{U}/directes/{a.Id}/messages", new { texte = "x" }), HttpStatusCode.Conflict, "à soi-même");
        await Refuse(a.S.PostAsync($"{U}/directes/{Guid.NewGuid()}/messages", new { texte = "x" }), HttpStatusCode.NotFound, "personne inconnue");
        foreach (var g in new object[]
        {
            new { nom = "", participantIds = new[] { b.Id, c.Id } }, new { nom = new string('x', 101), participantIds = new[] { b.Id, c.Id } }, new { nom = "Deux", participantIds = new[] { b.Id } },
            new { nom = "Moi deux fois", participantIds = new[] { a.Id, b.Id, b.Id } }, new { nom = "Inconnu", participantIds = new[] { b.Id, Guid.NewGuid() } },
        }) await Refuse(a.S.PostAsync(U, g), HttpStatusCode.BadRequest, g.ToString()!);
        await Refuse(a.S.PostAsync($"{U}/{id}/quitter"), HttpStatusCode.Conflict, "quitter à deux");
        await Refuse(a.S.PostAsync($"{U}/{id}/participants", new { ids = new[] { c.Id } }), HttpStatusCode.Conflict, "ajouter à deux");
        await Refuse(a.S.PutAsync($"{U}/{id}/sourdine", new { active = true }), HttpStatusCode.Conflict, "sourdine à deux");
        Assert.Empty((await c.S.GetOk(U)).AsArray());
    }

    [FactIntegration]
    public async Task Seul_le_gerant_modifie_le_groupe_et_le_plus_ancien_le_remplace_a_son_depart()
    {
        var (a, b, c, d) = (await CompteAsync(), await CompteAsync(), await CompteAsync(), await CompteAsync());
        var g = await GroupeAsync(a, "Chantier Anfa", b, c);
        // Directeur invité : il lit, sans gérer pour autant.
        var dirId = (await Dir.GetOk("/api/auth/me")).Id();
        await a.S.PostOk($"{U}/{g}/participants", new { ids = new[] { dirId, d.Id, b.Id } });
        await Dir.GetOk($"{U}/{g}");
        foreach (var s in new[] { b.S, Dir })
        {
            await Refuse(s.PutAsync($"{U}/{g}/nom", new { nom = "x" }), HttpStatusCode.Forbidden, "renommer");
            await Refuse(s.PostAsync($"{U}/{g}/participants", new { ids = new[] { d.Id } }), HttpStatusCode.Forbidden, "ajouter");
            await Refuse(s.DeleteAsync($"{U}/{g}/participants/{c.Id}"), HttpStatusCode.Forbidden, "retirer");
        }
        await a.S.DeleteAsync($"{U}/{g}/participants/{dirId}");
        await Refuse(Dir.GetAsync($"{U}/{g}"), HttpStatusCode.NotFound, "directeur retiré");
        await Refuse(a.S.DeleteAsync($"{U}/{g}/participants/{a.Id}"), HttpStatusCode.Conflict, "se retirer soi-même");
        await a.S.PutOk($"{U}/{g}/nom", new { nom = "Chantier Anfa 2" });
        await a.S.PostAsync($"{U}/{g}/quitter");
        // b et c sont là depuis la création, d est arrivé après.
        var gerant = new[] { b, c }.Single(x => x.S.GetOk($"{U}/{g}").Result["gestes"]!["gerer"]!.GetValue<bool>());
        var fil = (await FilAsync(b, g)).Select(m => m.Texte("texte")).ToList();
        Assert.Equal(5, fil.Count);
        Assert.Contains("a créé le groupe", fil[0]);
        Assert.Contains("a retiré", fil[2]);
        Assert.Equal($"{a.Nom} a nommé le groupe «\u00a0Chantier Anfa 2\u00a0».", fil[3]);
        Assert.Equal($"{a.Nom} a quitté le groupe. {gerant.Nom} le gère désormais.", fil[4]);
        // Les lignes du fil ne comptent pas comme des messages, et ne se suppriment pas.
        Assert.Equal(0, await NonLusAsync(b));
        await Refuse(b.S.DeleteAsync($"{U}/{g}/messages/{(await FilAsync(b, g))[0].Id()}"), HttpStatusCode.Forbidden, "supprimer une ligne du fil");
    }

    [FactIntegration]
    public async Task Non_lus_vu_cloche_et_sourdine()
    {
        var (a, b, c) = (await CompteAsync(), await CompteAsync(), await CompteAsync());
        var (id, _) = await EcrireAAsync(a, b, "Un");
        var m2 = await EcrireAsync(a, id, "Deux");
        Assert.Equal((2, 0), (await NonLusAsync(b), await NonLusAsync(a)));
        var avis = Assert.Single(await AvisAsync(b));
        Assert.Equal(($"Message de {a.Nom}", "2 messages non lus. Deux", $"/messagerie?c={id}"), (avis.Texte("titre"), avis.Texte("texte"), avis.Texte("lien")));
        Assert.Empty(await AvisAsync(a));
        // Lire jusqu'au premier : le second reste non lu ; une lecture ne recule pas.
        await b.S.PostAsync($"{U}/{id}/lue", new { jusqua = 1 });
        Assert.Equal(1, await NonLusAsync(b));
        long? Vu(JsonNode n) => n["vuNumero"]?.GetValue<long>();
        Assert.Equal(1, Vu(await a.S.GetOk($"{U}/{id}/messages")));
        await b.S.PostAsync($"{U}/{id}/lue", new { jusqua = 999 });
        await b.S.PostAsync($"{U}/{id}/lue", new { jusqua = 1 });
        Assert.Equal((0, m2["numero"]!.GetValue<long>()), (await NonLusAsync(b), Vu(await a.S.GetOk($"{U}/{id}/messages"))));
        Assert.Empty(await AvisAsync(b));
        // Un message supprimé avant lecture ne compte plus.
        var m3 = await EcrireAsync(a, id, "Trois");
        Assert.NotEqual(avis.Texte("id"), Assert.Single(await AvisAsync(b)).Texte("id"));
        await a.S.DeleteAsync($"{U}/{id}/messages/{m3.Id()}");
        Assert.Equal((0, 0), (await NonLusAsync(b), (await AvisAsync(b)).Count));

        // Groupe : pas de « Vu » ; en sourdine, ni cloche ni pastille, mais le nombre reste dans la liste.
        var g = await GroupeAsync(a, "Sourd", b, c);
        await b.S.PutOk($"{U}/{g}/sourdine", new { active = true });
        await EcrireAsync(a, g, "Bruit");
        Assert.Null(Vu(await a.S.GetOk($"{U}/{g}/messages")));
        Assert.Equal((0, 0, 1), (await NonLusAsync(b), (await AvisAsync(b)).Count, (await LigneAsync(b, g))!["nonLus"]!.GetValue<int>()));
        Assert.Equal("Groupe · Sourd", Assert.Single(await AvisAsync(c)).Texte("titre"));
        await b.S.PutOk($"{U}/{g}/sourdine", new { active = false });
        Assert.Equal(1, await NonLusAsync(b));
        // La plus récemment animée d'abord.
        Assert.Equal([g, id], (await a.S.GetOk(U)).AsArray().Select(x => x!.Id()));
    }

    [FactIntegration]
    public async Task Le_fil_se_lit_par_pages_sans_trou_ni_doublon()
    {
        var (a, b) = (await CompteAsync(), await CompteAsync());
        var (id, _) = await EcrireAAsync(a, b, "1");
        for (var i = 2; i <= 23; i++) await EcrireAsync(a, id, $"{i}");
        var lus = new List<long>();
        long? avant = null;
        while (true)
        {
            var page = await b.S.GetOk($"{U}/{id}/messages?taille=10{(avant is null ? "" : $"&avant={avant}")}");
            var numeros = page["items"]!.AsArray().Select(m => m!["numero"]!.GetValue<long>()).ToList();
            Assert.Equal(numeros.Order(), numeros);
            lus.InsertRange(0, numeros);
            if (!page["suite"]!.GetValue<bool>()) break;
            avant = numeros[0];
        }
        Assert.Equal(Enumerable.Range(1, 23).Select(n => (long)n), lus);
        // Nouveautés : après le dernier affiché, avec ce qui a été supprimé entre-temps parmi les messages affichés.
        await a.S.DeleteAsync($"{U}/{id}/messages/{(await FilAsync(a, id, "?avant=6&taille=1"))[0].Id()}");
        var suite = await b.S.GetOk($"{U}/{id}/messages?apres=20&depuis=3&taille=2");
        Assert.Equal((2, true, 5L), (suite["items"]!.AsArray().Count, suite["suite"]!.GetValue<bool>(), Assert.Single(suite["supprimes"]!.AsArray())!.GetValue<long>()));
    }

    /// <summary>Vrai dépôt sur un stockage simulé : chaque route des fichiers, avant l'envoi, après, puis une fois le message supprimé.</summary>
    [FactIntegration]
    public async Task Les_fichiers_suivent_exactement_la_visibilite_de_leur_message()
    {
        using var stockage = new StockageSimule();
        await using var api = Bd.Api.WithWebHostBuilder(w => w.UseSetting("Storage:Endpoint", stockage.Adresse));
        var (a, b, c, d) = (await CompteAsync(api: api), await CompteAsync(api: api), await CompteAsync(api: api), await CompteAsync(Roles.Administrateur, api));
        var dir = new Session(api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true }), "directeur");
        await dir.ConnecterAsync(BaseDeTest.MotDePasse);
        var g = await GroupeAsync(a, "Plans", b, c);

        async Task<Guid> OuvrirAsync(Compte de, Guid cible, string nom) =>
            (await de.S.PostOk("/api/fichiers/envois", new { contexte = "messagerie", cibleId = cible, nom, taille = 5, contentType = "text/html" })).Id();
        async Task<HttpResponseMessage> MorceauAsync(Session s, Guid f) => await s.Client.PutAsync($"/api/fichiers/envois/{f}/morceaux/1", new ByteArrayContent("PLANS"u8.ToArray()));
        Task<HttpResponseMessage> FinirAsync(Session s, Guid f) => s.PostAsync($"/api/fichiers/envois/{f}/terminer", new { morceaux = new[] { new { numero = 1, eTag = "\"morceau\"" } } });
        async Task AucunFichierAsync(Session s, string qui, Guid cible, Guid f, string nom)
        {
            var refus = new[]
            {
                await s.GetAsync($"/api/fichiers?contexte=messagerie&cibleId={cible}"), await s.GetAsync($"/api/fichiers/{f}/contenu"), await s.DeleteAsync($"/api/fichiers/{f}"),
                await s.PostAsync("/api/fichiers/envois", new { contexte = "messagerie", cibleId = cible, nom = "x", taille = 5 }), await MorceauAsync(s, f), await FinirAsync(s, f),
            };
            foreach (var r in refus)
            {
                await Session.Verifier(r, HttpStatusCode.NotFound, $"{qui} : {r.RequestMessage!.Method} {r.RequestMessage.RequestUri}");
                Assert.DoesNotContain(nom, await r.Content.ReadAsStringAsync());
            }
        }

        // Avant l'envoi : le dépôt n'existe que pour son auteur, à chaque temps de l'envoi.
        var nom1 = Secret("plan") + ".pdf";
        var depot = (await a.S.PostOk($"{U}/depots")).Id();
        var fichier = await OuvrirAsync(a, depot, nom1);
        foreach (var (s, qui) in new[] { (b.S, "participant"), (dir, "directeur"), (d.S, "administrateur") }) await AucunFichierAsync(s, qui, depot, fichier, nom1);
        await Session.Verifier(await MorceauAsync(a.S, fichier), HttpStatusCode.OK, "morceau");
        await Session.Verifier(await FinirAsync(a.S, fichier), HttpStatusCode.OK, "clôture");
        foreach (var (s, qui) in new[] { (b.S, "participant"), (dir, "directeur"), (d.S, "administrateur") }) await AucunFichierAsync(s, qui, depot, fichier, nom1);
        // Le dépôt d'autrui ne s'envoie pas.
        await Refuse(b.S.PostAsync($"{U}/{g}/messages", new { texte = "x", depotId = depot }), HttpStatusCode.Conflict, "dépôt d'autrui");
        var tardif = await OuvrirAsync(a, depot, "tardif.pdf");

        var m = await EcrireAsync(a, g, "", depotId: depot);
        Assert.Equal(nom1, Assert.Single(m["fichiers"]!.AsArray())!.Texte("nom"));
        Assert.Equal("Fichier joint", (await LigneAsync(b, g))!["dernier"]!.Texte("texte"));
        foreach (var x in new[] { a, b, c })
        {
            var r = await x.S.GetAsync($"/api/fichiers/{fichier}/contenu");
            Assert.Equal("PLANS", await r.Content.ReadAsStringAsync());
            // Jamais ouvert dans la page, jamais gardé.
            Assert.Equal(("attachment", true), (r.Content.Headers.ContentDisposition!.DispositionType, r.Headers.CacheControl!.NoStore));
        }
        foreach (var (s, qui) in new[] { (dir, "directeur"), (d.S, "administrateur") }) await AucunFichierAsync(s, qui, m.Id(), fichier, nom1);
        // Message envoyé : ni ajout, ni retrait, ni fin d'un dépôt commencé avant, même par son auteur.
        await Refuse(MorceauAsync(a.S, tardif), HttpStatusCode.Conflict, "morceau tardif");
        await Refuse(FinirAsync(a.S, tardif), HttpStatusCode.Conflict, "clôture tardive");
        await Refuse(a.S.DeleteAsync($"/api/fichiers/{fichier}"), HttpStatusCode.Conflict, "retrait d'un fichier envoyé");
        await Refuse(b.S.PostAsync("/api/fichiers/envois", new { contexte = "messagerie", cibleId = m.Id(), nom = "x", taille = 5 }), HttpStatusCode.Conflict, "ajout au message d'un autre");

        // Arrivée après le message : son fichier reste invisible. Retirée : ceux qu'elle lisait le deviennent.
        await a.S.PostOk($"{U}/{g}/participants", new { ids = new[] { d.Id } });
        await AucunFichierAsync(d.S, "personne arrivée après", m.Id(), fichier, nom1);
        await a.S.DeleteAsync($"{U}/{g}/participants/{c.Id}");
        await AucunFichierAsync(c.S, "personne retirée", m.Id(), fichier, nom1);

        // Suppression : texte, noms et contenu quittent la base et le stockage, pour tous.
        Assert.Equal(1, stockage.Objets.Count(o => o.Value.SequenceEqual("PLANS"u8.ToArray())));
        await Refuse(b.S.DeleteAsync($"{U}/{g}/messages/{m.Id()}"), HttpStatusCode.Forbidden, "supprimer le message d'un autre");
        await Refuse(a.S.DeleteAsync($"{U}/{g}/messages/{m.Id()}"), HttpStatusCode.OK, "supprimer son message");
        foreach (var (s, qui) in new[] { (a.S, "auteur"), (b.S, "participant"), (dir, "directeur") }) await AucunFichierAsync(s, qui, m.Id(), fichier, nom1);
        Assert.Empty(stockage.Objets);
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM fichiers.fichiers WHERE \"CibleId\" = @id", m.Id()));
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM messagerie.messages WHERE \"Id\" = @id AND \"Texte\" IS NULL AND \"SupprimeLe\" IS NOT NULL", m.Id()));
        await Refuse(a.S.DeleteAsync($"{U}/{g}/messages/{m.Id()}"), HttpStatusCode.OK, "suppression redemandée");
    }

    [FactIntegration]
    public async Task Un_message_supprime_perd_son_texte_meme_si_le_stockage_ne_repond_pas()
    {
        var (a, b) = (await CompteAsync(), await CompteAsync());
        var depot = (await a.S.PostOk($"{U}/depots")).Id();
        var f = await Bd.FichierAsync("messagerie", depot, nom: "confidentiel.pdf");
        var r = await a.S.PostOk($"{U}/directes/{b.Id}/messages", new { texte = Secret(), depotId = depot });
        var (id, m) = (r["conversationId"]!.GetValue<Guid>(), r["message"]!);
        await Refuse(a.S.DeleteAsync($"{U}/{id}/messages/{m.Id()}"), HttpStatusCode.OK, "suppression");
        foreach (var x in new[] { a, b })
        {
            var vu = Assert.Single(await FilAsync(x, id));
            Assert.Equal((true, true, 0), (vu["supprime"]!.GetValue<bool>(), vu["texte"] is null, vu["fichiers"]!.AsArray().Count));
            Assert.Equal("Message supprimé", (await LigneAsync(x, id))!["dernier"]!.Texte("texte"));
            await Refuse(x.S.GetAsync($"/api/fichiers/{f}/contenu"), HttpStatusCode.NotFound, "contenu");
        }
        // Le nom est effacé tout de suite ; le contenu attend la purge de la nuit, sans le mois de conservation.
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM fichiers.fichiers WHERE \"Id\" = @id AND \"Nom\" = '' AND \"Supprime\" AND \"SupprimeLe\" < now() - interval '30 days'", f));
    }

    /// <summary>Flux /api/evenements : une personne étrangère n'y apprend rien, pas même qu'un message ou un fichier existe.</summary>
    [FactIntegration]
    public async Task Le_flux_en_direct_ne_previent_que_les_participants()
    {
        using var stockage = new StockageSimule();
        await using var api = Bd.Api.WithWebHostBuilder(w => w.UseSetting("Storage:Endpoint", stockage.Adresse));
        var (a, b, c, d) = (await CompteAsync(api: api), await CompteAsync(api: api), await CompteAsync(api: api), await CompteAsync(api: api));
        var admin = await CompteAsync(Roles.Administrateur, api);
        var dir = new Session(api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true }), "directeur");
        await dir.ConnecterAsync(BaseDeTest.MotDePasse);
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var g = await GroupeAsync(a, "Flux", b, c, d);
        await DesactiverAsync(d);
        await a.S.PostAsync($"{U}/{g}/participants", new { ids = Array.Empty<Guid>() });

        using var fluxDir = await FluxAsync(dir);
        using var fluxAdmin = await FluxAsync(admin.S);
        using var fluxB = await FluxAsync(b.S);
        using var fluxC = await FluxAsync(c.S);
        await a.S.DeleteAsync($"{U}/{g}/participants/{c.Id}");
        var depot = (await a.S.PostOk($"{U}/depots")).Id();
        var f = (await a.S.PostOk("/api/fichiers/envois", new { contexte = "messagerie", cibleId = depot, nom = "x.pdf", taille = 5 })).Id();
        await a.S.Client.PutAsync($"/api/fichiers/envois/{f}/morceaux/1", new ByteArrayContent("PLANS"u8.ToArray()));
        await a.S.PostOk($"/api/fichiers/envois/{f}/terminer", new { morceaux = new[] { new { numero = 1, eTag = "\"morceau\"" } } });
        var m = await EcrireAsync(a, g, "Texte du flux", depotId: depot);
        await b.S.PostAsync($"{U}/{g}/lue", new { jusqua = 100 });
        await a.S.DeleteAsync($"{U}/{g}/messages/{m.Id()}");
        // Repère : une modification annoncée à tous ferme la lecture des flux.
        await dir.PostOk($"/api/projets/{projet}/dalles", new { bloc = "Z", niveau = 1, surface = 10 });
        foreach (var flux in new[] { fluxDir, fluxAdmin })
        {
            var vu = await LireJusquaAsync(flux, projet.ToString());
            foreach (var interdit in new[] { "onversation", "Fichier", "Message", "Depot", g.ToString(), m.Id().ToString(), depot.ToString(), f.ToString(), a.Id.ToString(), b.Id.ToString() }) Assert.DoesNotContain(interdit, vu);
        }
        // b : retrait de c, message, sa propre lecture, suppression. c : son retrait, puis plus rien. Jamais de texte.
        var vuB = await LireJusquaAsync(fluxB, projet.ToString());
        Assert.Equal((3, 1), (vuB.Split("type:Conversation").Length - 1, vuB.Split("type:LectureConversation").Length - 1));
        Assert.DoesNotContain("Texte du flux", vuB);
        Assert.Equal(1, (await LireJusquaAsync(fluxC, projet.ToString())).Split("onversation:").Length - 1);
    }

    /// <summary>Propre à la refonte : la société d'un compte ne limite ni les personnes proposées, ni les conversations, ni leurs fichiers ; toute fonction y a accès.</summary>
    [FactIntegration]
    public async Task Des_comptes_limites_a_deux_societes_se_parlent_comme_les_autres()
    {
        var (apt, bbr) = (await CompteAsync(Roles.Ingenieur, entite: Entites.Apt), await CompteAsync(Roles.TechnicoCommercial, entite: Entites.Bbr));
        Assert.Contains((await apt.S.GetOk($"{U}/personnes")).AsArray(), p => p!.Id() == bbr.Id);
        var texte = Secret();
        var (c, _) = await EcrireAAsync(apt, bbr, texte);
        Assert.Equal([texte], await TextesAsync(bbr, c));
        Assert.Equal(1, await NonLusAsync(bbr));
        Assert.Contains(texte, Assert.Single(await AvisAsync(bbr)).Texte("texte"));
        await EcrireAsync(bbr, c, "Bien reçu");
        // Une pièce jointe suit le message, sans regarder la société.
        var depot = (await bbr.S.PostOk($"{U}/depots")).Id();
        await Bd.FichierAsync(ContextesReserves.Messagerie, depot);
        await EcrireAsync(bbr, c, "", depotId: depot);
        Assert.Single((await FilAsync(apt, c))[^1]["fichiers"]!.AsArray());
        // Une fonction créée, sans aucun droit coché, a aussi la Messagerie et ses tâches.
        var code = (await Dir.PostOk("/api/fonctions", new { label = $"Sans droit {Preparation.Lettres()}", copieDe = (string?)null })).Texte("code");
        var nu = await CompteAsync(code);
        await EcrireAAsync(nu, apt, "Bonjour");
        await nu.S.GetOk("/api/taches");
    }

    /// <summary>Un compte désactivé dont l'écran est resté ouvert garde son flux : il n'y reçoit plus rien de ses conversations.</summary>
    [FactIntegration]
    public async Task Un_flux_reste_ouvert_apres_la_desactivation_ne_recoit_plus_de_message()
    {
        var (a, b, c) = (await CompteAsync(), await CompteAsync(), await CompteAsync());
        var projet = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var g = await GroupeAsync(a, "Groupe", b, c);
        using var flux = await FluxAsync(b.S);
        await DesactiverAsync(b);
        await EcrireAsync(a, g, "Après");
        await Dir.PostOk($"/api/projets/{projet}/dalles", new { bloc = "Z", niveau = 1, surface = 10 });
        Assert.DoesNotContain("onversation", await LireJusquaAsync(flux, projet.ToString()));
    }

    private static async Task<StreamReader> FluxAsync(Session s)
    {
        var r = await s.Client.GetAsync("/api/evenements", HttpCompletionOption.ResponseHeadersRead);
        var lecteur = new StreamReader(await r.Content.ReadAsStreamAsync());
        Assert.Equal(": connecte", await lecteur.ReadLineAsync());
        return lecteur;
    }

    private static async Task<string> LireJusquaAsync(StreamReader flux, string repere)
    {
        using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var lu = "";
        while (!lu.Contains(repere)) lu += await flux.ReadLineAsync(delai.Token) + "\n";
        return lu;
    }
}
