using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Mes tâches (décidé le 2026-12-24) : une tâche n'est visible que de ses personnes, le directeur compris ; droits selon la place dans la tâche.</summary>
public class TachesTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string T = "/api/taches";
    private static DateOnly Jour => Preparation.Aujourdhui;

    private async Task<(Session S, Guid Id)> CompteAsync(string role = Roles.Dessinateur)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        return (s, (await s.GetOk("/api/auth/me")).Id());
    }

    private static string Titre() => $"Tâche {Preparation.Lettres(10)}";
    private static async Task Refuse(Task<HttpResponseMessage> r, HttpStatusCode code, string quoi) => await Session.Verifier(await r, code, quoi);
    private static List<string> Titres(JsonNode liste, string cle = "items") => liste[cle]!.AsArray().Select(x => x!.Texte("titre")).ToList();
    private static Task<JsonNode> CreerAsync(Session s, string titre, Guid? responsable = null, Guid[]? acteurs = null, DateOnly? echeance = null, Guid? projet = null, string? heure = null) =>
        s.PostOk(T, new { titre, responsableId = responsable, acteurIds = acteurs, echeance, projetId = projet, heure });
    private static object Saisie(JsonNode t, string? titre = null, Guid? responsable = null, Guid[]? acteurs = null, Guid? projet = null, int? version = null) => new
    {
        titre = titre ?? t.Texte("titre"), responsableId = responsable ?? t["responsable"]!.Id(), acteurIds = acteurs ?? t["acteurs"]!.AsArray().Select(a => a!.Id()).ToArray(),
        projetId = projet, version = version ?? t["version"]!.GetValue<int>(),
    };

    [FactIntegration]
    public async Task Un_titre_suffit_et_les_valeurs_par_defaut_reviennent_au_createur()
    {
        var (s, id) = await CompteAsync(Roles.GestionnaireStock);
        var t = await s.PostOk(T, new { titre = "  Appeler le fournisseur  " });
        Assert.Equal(("Appeler le fournisseur", "en_attente", "normale", id), (t.Texte("titre"), t.Texte("etat"), t.Texte("priorite"), t["responsable"]!.Id()));
        Assert.Null(t["echeance"]);
        foreach (var titre in new[] { null, "  ", new string('x', 201) }) await Refuse(s.PostAsync(T, new { titre }), HttpStatusCode.BadRequest, "titre refusé");
        await Refuse(s.PostAsync(T, new { titre = "x", priorite = "urgente" }), HttpStatusCode.BadRequest, "priorité inconnue");
        await Refuse(s.PostAsync(T, new { titre = "x", heure = "10:00" }), HttpStatusCode.BadRequest, "heure sans jour");
        await Refuse(s.PostAsync(T, new { titre = "x", echeance = Jour, heure = "25:00" }), HttpStatusCode.BadRequest, "heure illisible");
        await Refuse(s.PostAsync(T, new { titre = "x", responsableId = Guid.NewGuid() }), HttpStatusCode.BadRequest, "responsable inconnu");
        // Une échéance passée s'enregistre : l'écran avertit seulement.
        var passee = await s.PostOk(T, new { titre = "x", echeance = Jour.AddDays(-3), heure = "09:30" });
        Assert.Equal(("retard", "09:30"), (passee.Texte("alerte"), passee.Texte("heure")));
        using var anonyme = Bd.Api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonyme.GetAsync(T)).StatusCode);
    }

    [FactIntegration]
    public async Task Toutes_les_fonctions_ont_leurs_taches()
    {
        foreach (var role in Roles.Proposees.Select(r => r.Code).Where(c => c != Roles.Directeur))
        {
            var (s, _) = await CompteAsync(role);
            var titre = Titre();
            await CreerAsync(s, titre, echeance: Jour);
            Assert.Equal([titre], Titres(await s.GetOk(T)));
            Assert.Equal([titre], Titres(await s.GetOk($"{T}/aujourdhui"), "aujourdhui"));
            Assert.Equal(1, (await s.GetOk($"{T}/a-traiter"))["taches"]!.GetValue<int>());
        }
    }

    /// <summary>Chaque voie de lecture ou d'écriture, essayée par des personnes étrangères à la tâche, directeur et administrateur compris.</summary>
    [FactIntegration]
    public async Task Une_tache_n_existe_pas_pour_qui_n_en_est_pas()
    {
        var (cree, _) = await CompteAsync();
        var (resp, respId) = await CompteAsync();
        var (act, actId) = await CompteAsync();
        var (admin, adminId) = await CompteAsync(Roles.Administrateur);
        var (cp, _) = await CompteAsync(Roles.ChefProjet);
        var client = await Prep.ClientAsync();
        var projet = (await Prep.ProjetAsync(client, "APT")).Id();
        var titre = Titre();
        var t = await CreerAsync(cree, titre, respId, [actId], Jour, projet);
        var url = $"{T}/{t.Id()}";
        await act.PostOk($"{url}/commentaires", new { texte = $"Commentaire {titre}" });

        foreach (var s in new[] { cree, resp, act })
        {
            Assert.Contains(titre, Titres(await s.GetOk(T)));
            Assert.Equal(titre, (await s.GetOk(url)).Texte("titre"));
        }
        var lectures = new[]
        {
            T, $"{T}?etat=toutes", $"{T}?portee=toutes&etat=toutes", $"{T}?portee=miennes", $"{T}?portee=confiees", $"{T}?portee=participe", $"{T}?q={titre}", $"{T}?projet={projet}",
            $"{T}?echeance=aujourdhui", $"{T}?priorite=normale", $"{T}?du={Jour:yyyy-MM-dd}&au={Jour:yyyy-MM-dd}", $"{T}/aujourdhui", $"{T}/a-traiter", $"{T}/referentiel", $"{T}/projets?q={titre}",
            "/api/notifications/taches", "/api/notifications/etapes", "/api/notifications/messages", "/api/notifications/planning", "/api/a-traiter", $"/api/projets/{projet}", $"/api/projets?q={titre}", "/api/tableau-de-bord",
        };
        foreach (var (s, nom) in new[] { (Dir, "directeur"), (admin, "administrateur"), (cp, "chef de projet") })
        {
            foreach (var chemin in lectures)
            {
                var r = await s.GetAsync(chemin);
                var corps = await r.Content.ReadAsStringAsync();
                Assert.False(corps.Contains(titre) || corps.Contains(t.Id().ToString()) || corps.Contains(t.Id().ToString("N")), $"{nom} : fuite par {chemin}");
            }
            foreach (var chemin in new[] { $"{T}?etat=toutes&q={titre}", $"{T}?projet={projet}&etat=toutes" })
            {
                var liste = await s.GetOk(chemin);
                Assert.Equal((0, 0, 0), (liste["total"]!.GetValue<int>(), liste["compteurs"]!["retard"]!.GetValue<int>(), liste["compteurs"]!["aujourdhui"]!.GetValue<int>()));
            }
            Assert.Equal(0, (await s.GetOk($"{T}/a-traiter"))["taches"]!.GetValue<int>());
            Assert.DoesNotContain(projet, (await s.GetOk($"{T}/referentiel"))["projets"]!.AsArray().Select(p => p!.Id()));

            var refus = new List<HttpResponseMessage>
            {
                await s.GetAsync(url), await s.PutAsync(url, Saisie(t, "Vol")), await s.PutAsync(url, new { titre = "" }), await s.PostAsync($"{url}/etat", new { etat = "annulee" }), await s.PostAsync($"{url}/etat", new { etat = "inconnu" }),
                await s.PostAsync($"{url}/commentaires", new { texte = "x" }), await s.PostAsync($"{url}/commentaires", new { texte = "" }), await s.PostAsync($"{url}/lue"), await s.PostAsync($"{url}/annuler-realisation"),
            };
            // Même réponse, au corps près, que pour une tâche qui n'existe pas.
            var absente = await s.GetAsync($"{T}/{Guid.NewGuid()}");
            foreach (var r in refus)
            {
                await Session.Verifier(r, HttpStatusCode.NotFound, $"{nom}, tâche d'autrui, {r.RequestMessage!.Method} {r.RequestMessage.RequestUri}");
                Assert.Equal((await absente.Content.ReadAsStringAsync()).Length, (await r.Content.ReadAsStringAsync()).Length);
            }
        }
        // Reprendre la clé de création d'autrui ne rend pas sa tâche.
        var cle = Guid.NewGuid();
        await cree.PostOk(T, new { titre = $"Clé {titre}", cle });
        Assert.Equal("Autre", (await admin.PostOk(T, new { titre = "Autre", cle })).Texte("titre"));
        // Taguée, l'administratrice la voit ; retirée, elle ne la voit plus.
        var avec = await cree.PutOk(url, Saisie(t, acteurs: [actId, adminId], projet: projet));
        await admin.GetOk(url);
        await cree.PutOk(url, Saisie(avec, acteurs: [actId], projet: projet));
        await Refuse(admin.GetAsync(url), HttpStatusCode.NotFound, "personne retirée");
        Assert.DoesNotContain(titre, Titres(await admin.GetOk($"{T}?etat=toutes")));
    }

    [FactIntegration]
    public async Task L_acteur_secondaire_voit_commente_commence_et_realise_sans_plus()
    {
        var (cree, _) = await CompteAsync();
        var (resp, respId) = await CompteAsync();
        var (act, actId) = await CompteAsync(Roles.ChefProjet);
        var t = await CreerAsync(cree, Titre(), respId, [actId]);
        var url = $"{T}/{t.Id()}";
        await Refuse(act.PutAsync(url, Saisie(t, "x")), HttpStatusCode.Forbidden, "modifier, acteur");
        await Refuse(act.PutAsync(url, Saisie(t, responsable: actId)), HttpStatusCode.Forbidden, "réassigner, acteur");
        await Refuse(act.PostAsync($"{url}/etat", new { etat = "annulee" }), HttpStatusCode.Forbidden, "annuler, acteur");
        Assert.Equal("en_cours", (await act.PostOk($"{url}/etat", new { etat = "en_cours" })).Texte("etat"));
        await Refuse(act.PostAsync($"{url}/etat", new { etat = "en_attente" }), HttpStatusCode.Forbidden, "remettre en attente, acteur");
        var finie = await act.PostOk($"{url}/etat", new { etat = "realisee" });
        Assert.True(finie["gestes"]!["revenir"]!.GetValue<bool>());
        Assert.False(finie["gestes"]!["rouvrir"]!.GetValue<bool>());
        await Refuse(act.PostAsync($"{url}/etat", new { etat = "en_attente" }), HttpStatusCode.Forbidden, "rouvrir, acteur");
        // Le retour en arrière n'appartient qu'à qui vient de réaliser, et rend l'état d'avant.
        await Refuse(resp.PostAsync($"{url}/annuler-realisation"), HttpStatusCode.Conflict, "retour d'un autre");
        Assert.Equal("en_cours", (await act.PostOk($"{url}/annuler-realisation")).Texte("etat"));
        await act.PostOk($"{url}/etat", new { etat = "realisee" });
        await Bd.SqlAsync("UPDATE taches.taches SET \"TermineeLe\" = now() - interval '2 minutes' WHERE \"Id\" = @id", t.Id());
        await Refuse(act.PostAsync($"{url}/annuler-realisation"), HttpStatusCode.Conflict, "retour trop tardif");
    }

    [FactIntegration]
    public async Task Createur_et_responsable_modifient_reassignent_annulent_et_rouvrent()
    {
        var (cree, creeId) = await CompteAsync();
        var (resp, respId) = await CompteAsync();
        var (autre, autreId) = await CompteAsync();
        var t = await CreerAsync(cree, Titre(), respId);
        var url = $"{T}/{t.Id()}";
        foreach (var s in new[] { cree, resp })
        {
            var a = await s.PostOk($"{url}/etat", new { etat = "annulee", motif = "Doublon" });
            Assert.Equal(("annulee", "Doublon"), (a.Texte("etat"), a.Texte("annulationMotif")));
            await Refuse(s.PutAsync(url, Saisie(a, "x")), HttpStatusCode.Conflict, "modifier une tâche annulée");
            await Refuse(s.PostAsync($"{url}/etat", new { etat = "realisee" }), HttpStatusCode.Conflict, "réaliser une tâche annulée");
            // Un second clic sur le même état ne change rien et ne se refuse pas.
            Assert.Equal(a["version"]!.GetValue<int>(), (await s.PostOk($"{url}/etat", new { etat = "annulee" }))["version"]!.GetValue<int>());
            Assert.Equal("en_attente", (await s.PostOk($"{url}/etat", new { etat = "en_attente" })).Texte("etat"));
        }
        // Le responsable, aussi tagué comme acteur, ne compte qu'une fois.
        var m = await resp.PutOk(url, Saisie(await resp.GetOk(url), "Nouveau titre", respId, [respId, creeId]));
        Assert.Equal([creeId], m["acteurs"]!.AsArray().Select(a => a!.Id()));
        // Version dépassée : la saisie n'écrase rien ; sans version non plus.
        await Refuse(cree.PutAsync(url, Saisie(m, "Ancienne saisie", version: 1)), HttpStatusCode.Conflict, "version dépassée");
        await Refuse(cree.PutAsync(url, new { titre = "Sans version" }), HttpStatusCode.Conflict, "version absente");
        // Il la confie à une autre personne : il ne la voit plus, et la réponse ne la lui rend pas.
        var r = await resp.PutOk(url, Saisie(m, responsable: autreId));
        Assert.False(r["visible"]!.GetValue<bool>());
        Assert.Null(r["titre"]);
        await Refuse(resp.GetAsync(url), HttpStatusCode.NotFound, "ancien responsable");
        Assert.Equal("Nouveau titre", (await autre.GetOk(url)).Texte("titre"));
        Assert.Equal("Nouveau titre", (await cree.GetOk(url)).Texte("titre"));
    }

    [FactIntegration]
    public async Task Deux_envois_de_la_meme_creation_ne_font_qu_une_tache()
    {
        var (s, _) = await CompteAsync();
        var titre = Titre();
        var envois = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => s.PostOk(T, new { titre, cle = Guid.Parse("11111111-2222-3333-4444-555555555555") })));
        Assert.Single(envois.Select(e => e.Id()).Distinct());
        Assert.Single(Titres(await s.GetOk(T)));
    }

    [FactIntegration]
    public async Task Deux_modifications_simultanees_n_en_gardent_qu_une()
    {
        var (cree, _) = await CompteAsync();
        var (resp, respId) = await CompteAsync();
        var t = await CreerAsync(cree, Titre(), respId);
        var r = await Task.WhenAll(cree.PutAsync($"{T}/{t.Id()}", Saisie(t, "A")), resp.PutAsync($"{T}/{t.Id()}", Saisie(t, "B")));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], r.Select(x => x.StatusCode).Order());
        Assert.Contains("une autre personne", await Session.Message(r.Single(x => x.StatusCode == HttpStatusCode.Conflict)));
    }

    [FactIntegration]
    public async Task On_ne_tague_que_des_personnes_actives_dont_on_ne_lit_que_le_nom_et_la_fonction()
    {
        var (s, _) = await CompteAsync();
        var (parti, partiId) = await CompteAsync(Roles.Ingenieur);
        var t = await CreerAsync(s, Titre(), partiId);
        var url = $"{T}/{t.Id()}";
        var avant = (await s.GetOk($"{T}/referentiel"))["personnes"]!.AsArray();
        Assert.Contains(partiId, avant.Select(p => p!.Id()));
        Assert.All(avant, p => Assert.Equal(["fonction", "id", "nom"], p!.AsObject().Select(x => x.Key).Order()));
        Assert.Equal("Ingénieur", avant.Single(p => p!.Id() == partiId)!.Texte("fonction"));

        await Bd.SqlAsync("UPDATE identity.users SET \"IsActive\" = false WHERE \"Id\" = @id", partiId);
        Assert.DoesNotContain(partiId, (await s.GetOk($"{T}/referentiel"))["personnes"]!.AsArray().Select(p => p!.Id()));
        await Refuse(s.PostAsync(T, new { titre = "x", acteurIds = new[] { partiId } }), HttpStatusCode.BadRequest, "acteur inactif");
        // Elle reste affichée, et la tâche se modifie sans la retirer.
        Assert.Equal(partiId, (await s.PutOk(url, Saisie(t, "Titre corrigé")))["responsable"]!.Id());
        await Refuse(parti.GetAsync(url), HttpStatusCode.Unauthorized, "compte désactivé");
    }

    [FactIntegration]
    public async Task On_ne_lie_qu_un_projet_consultable_et_les_autres_n_en_voient_que_le_nom()
    {
        var (ing, _) = await CompteAsync(Roles.Ingenieur);
        var (stock, stockId) = await CompteAsync(Roles.GestionnaireStock);
        var (chef, _) = await CompteAsync(Roles.ChefChantier);
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var code = p.Texte("code");
        Assert.Contains(p.Id(), (await ing.GetOk($"{T}/projets?q={code}")).AsArray().Select(x => x!.Id()));
        foreach (var s in new[] { stock, chef })
        {
            Assert.Empty((await s.GetOk($"{T}/projets?q={code}")).AsArray());
            var refus = await s.PostAsync(T, new { titre = "x", projetId = p.Id() });
            var inconnu = await s.PostAsync(T, new { titre = "x", projetId = Guid.NewGuid() });
            await Session.Verifier(refus, HttpStatusCode.BadRequest, "projet non consultable");
            // Rien ne dit que le projet existe.
            Assert.Equal(JsonNode.Parse(await inconnu.Content.ReadAsStringAsync())!["errors"]!.ToJsonString(), JsonNode.Parse(await refus.Content.ReadAsStringAsync())!["errors"]!.ToJsonString());
        }
        var t = await CreerAsync(ing, Titre(), stockId, projet: p.Id());
        var vu = await stock.GetOk($"{T}/{t.Id()}");
        Assert.Equal((code, p.Texte("libelle"), false), (vu["projet"]!.Texte("code"), vu["projet"]!.Texte("libelle"), vu["projet"]!["ouvrable"]!.GetValue<bool>()));
        Assert.True((await ing.GetOk($"{T}/{t.Id()}"))["projet"]!["ouvrable"]!.GetValue<bool>());
        // Sans accès au projet, le responsable modifie la tâche en gardant son lien.
        Assert.Equal(code, (await stock.PutOk($"{T}/{t.Id()}", Saisie(vu, "Autre titre", projet: p.Id())))["projet"]!.Texte("code"));
        Assert.Contains(t.Id(), (await stock.GetOk($"{T}?projet={p.Id()}"))["items"]!.AsArray().Select(x => x!.Id()));

        // Projet supprimé ensuite : la tâche reste, avec la mention ; il ne se lie plus.
        await Bd.SqlAsync("UPDATE projets.projets SET \"Supprime\" = true WHERE \"Id\" = @id", p.Id());
        var apres = (await ing.GetOk($"{T}/{t.Id()}"))["projet"]!;
        Assert.Equal((true, false), (apres["supprime"]!.GetValue<bool>(), apres["ouvrable"]!.GetValue<bool>()));
        await Refuse(ing.PostAsync(T, new { titre = "x", projetId = p.Id() }), HttpStatusCode.BadRequest, "projet supprimé");
    }

    [FactIntegration]
    public async Task La_liste_se_filtre_par_portee_etat_echeance_et_se_trie_par_echeance()
    {
        var (moi, moiId) = await CompteAsync();
        var (autre, autreId) = await CompteAsync();
        await CreerAsync(moi, "sans date");
        await CreerAsync(moi, "dans 6 jours", echeance: Jour.AddDays(6));
        await CreerAsync(moi, "loin", echeance: Jour.AddDays(30));
        await CreerAsync(moi, "jour", echeance: Jour, heure: "23:59");
        await CreerAsync(moi, "retard", echeance: Jour.AddDays(-2));
        await CreerAsync(moi, "confiée", autreId, echeance: Jour.AddDays(1));
        await CreerAsync(autre, "participe", autreId, [moiId], Jour.AddDays(2));
        await moi.PostOk($"{T}/{(await CreerAsync(moi, "finie")).Id()}/etat", new { etat = "realisee" });

        async Task Attendu(string filtre, params string[] titres) => Assert.Equal(titres, Titres(await moi.GetOk($"{T}?{filtre}")));
        await Attendu("", "retard", "jour", "confiée", "participe", "dans 6 jours", "loin", "sans date");
        await Attendu("portee=miennes", "retard", "jour", "dans 6 jours", "loin", "sans date");
        await Attendu("portee=confiees", "confiée");
        await Attendu("portee=participe", "participe");
        await Attendu("etat=realisee", "finie");
        await Attendu("echeance=retard", "retard");
        await Attendu("echeance=aujourdhui", "jour");
        await Attendu("echeance=semaine", "jour", "confiée", "participe", "dans 6 jours");
        await Attendu("echeance=sans_date", "sans date");
        await Attendu($"du={Jour.AddDays(1):yyyy-MM-dd}&au={Jour.AddDays(2):yyyy-MM-dd}", "confiée", "participe");
        await Attendu("q=particip", "participe");
        await Attendu("page=2&pageSize=3", "participe", "dans 6 jours", "loin");
        var tout = await moi.GetOk($"{T}?etat=toutes&pageSize=3");
        Assert.Equal((8, 1, 1), (tout["total"]!.GetValue<int>(), tout["compteurs"]!["retard"]!.GetValue<int>(), tout["compteurs"]!["aujourdhui"]!.GetValue<int>()));

        // Aujourd'hui : seulement les tâches dont on est responsable ou acteur.
        await moi.PostOk($"{T}/{(await CreerAsync(moi, "en cours")).Id()}/etat", new { etat = "en_cours" });
        var a = await moi.GetOk($"{T}/aujourdhui");
        foreach (var (cle, titre) in new[] { ("retard", "retard"), ("aujourdhui", "jour"), ("enCours", "en cours"), ("terminees", "finie") }) Assert.Equal([titre], Titres(a, cle));
        await CreerAsync(moi, "confiée du jour", autreId, echeance: Jour);
        Assert.Equal(["jour"], Titres(await moi.GetOk($"{T}/aujourdhui"), "aujourdhui"));
        Assert.Equal(2, (await moi.GetOk($"{T}/a-traiter"))["taches"]!.GetValue<int>());
    }

    [FactIntegration]
    public async Task Les_commentaires_restent_dans_l_ordre_et_se_refusent_vides()
    {
        var (s, _) = await CompteAsync();
        var t = await CreerAsync(s, Titre());
        foreach (var texte in new[] { null, " ", new string('x', 2001) }) await Refuse(s.PostAsync($"{T}/{t.Id()}/commentaires", new { texte }), HttpStatusCode.BadRequest, "commentaire refusé");
        foreach (var texte in new[] { "Un", "Deux" }) await s.PostOk($"{T}/{t.Id()}/commentaires", new { texte });
        var d = await s.GetOk($"{T}/{t.Id()}");
        Assert.Equal(["Un", "Deux"], d["commentaires"]!.AsArray().Select(c => c!.Texte("texte")));
        // Un commentaire ne périme pas une saisie en cours.
        Assert.Equal(1, d["version"]!.GetValue<int>());
    }

    /// <summary>Propre à la refonte : un compte limité à une société ne lie que ses projets, et ne voit pas le nom de ceux de l'autre dans une tâche partagée.</summary>
    [FactIntegration]
    public async Task Un_compte_limite_a_une_societe_ne_voit_pas_le_projet_de_l_autre()
    {
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet, "BBR"));
        var limiteId = (await limite.GetOk("/api/auth/me")).Id();
        var client = await Prep.ClientAsync();
        var apt = await Prep.ProjetAsync(client, "APT");
        var bbr = await Prep.ProjetAsync(client, "BBR");
        string code = apt.Texte("code"), libelle = apt.Texte("libelle");

        await Refuse(limite.PostAsync(T, new { titre = "x", projetId = apt.Id() }), HttpStatusCode.BadRequest, "projet de l'autre société");
        await CreerAsync(limite, "Sur son projet", projet: bbr.Id());
        Assert.Empty((await limite.GetOk($"{T}/projets?q={code}")).AsArray());
        Assert.Contains((await limite.GetOk($"{T}/projets?q={bbr.Texte("code")}")).AsArray(), p => p!.Id() == bbr.Id());

        // Taguée par un collègue des deux sociétés : la tâche se voit, le nom du projet non, nulle part.
        var titre = Titre();
        var t = await CreerAsync(Dir, titre, limiteId, projet: apt.Id(), echeance: Jour);
        Assert.Equal(code, t["projet"]!.Texte("code"));
        var url = $"{T}/{t.Id()}";
        var vue = await limite.GetOk(url);
        Assert.Equal(("", "Projet d'une autre société", false), (vue["projet"]!.Texte("code"), vue["projet"]!.Texte("libelle"), vue["projet"]!["ouvrable"]!.GetValue<bool>()));
        foreach (var chemin in new[] { url, T, $"{T}/aujourdhui", $"{T}/referentiel", "/api/notifications/taches" })
        {
            var corps = await (await limite.GetAsync(chemin)).Content.ReadAsStringAsync();
            Assert.False(corps.Contains(code) || corps.Contains(libelle), $"nom du projet par {chemin}");
        }
        // La recherche par le code du projet caché ne trahit pas la tâche qui le porte ; par le titre, si.
        Assert.DoesNotContain(titre, Titres(await limite.GetOk($"{T}?q={code}")));
        Assert.Contains(titre, Titres(await limite.GetOk($"{T}?q={titre}")));
        // Modifier la tâche garde le projet caché déjà lié.
        await limite.PutOk(url, Saisie(vue, projet: apt.Id()));
        Assert.Equal(code, (await Dir.GetOk(url))["projet"]!.Texte("code"));
        // Tagué dans l'autre sens : toute personne active, des deux sociétés.
        var autre = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur, "APT"));
        var partagee = await CreerAsync(limite, Titre(), (await autre.GetOk("/api/auth/me")).Id());
        await autre.GetOk($"{T}/{partagee.Id()}");
    }
}
