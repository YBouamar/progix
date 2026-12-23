using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Partenaires.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Lien public de saisie (décidé le 2026-12-23). Les numéros renvoient aux exigences de la section 3 de la conception ; les contrôles sans base
/// (origine, adresse, formats, limites) sont dans SaisiePubliqueTests.
/// </summary>
public class LienSaisieTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string I = "/api/partenaires/informations";
    private const string Pub = "/api/public/informations";

    private static string Chiffres(int n) => "9" + string.Concat(Enumerable.Range(1, n - 1).Select(_ => Random.Shared.Next(10)));
    private static string Nom(string debut) => $"{debut} {Preparation.Lettres(8)}";

    private async Task<(Guid Id, string Jeton)> LienAsync(Session? s = null, Guid? partenaireId = null)
    {
        var l = await (s ?? Dir).PostOk($"{I}/liens", new { repere = partenaireId is null ? Nom("Villa") : null, partenaireId });
        return (l.Id(), l.Texte("lien").Split('#')[1]);
    }

    /// <summary>Visiteur sans session, sur la page de PROGIX.</summary>
    private HttpClient Visiteur(WebApplicationFactory<Program>? api = null, string? origine = "http://localhost")
    {
        var c = (api ?? Bd.Api).CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
        if (origine is not null) c.DefaultRequestHeaders.Add("Origin", origine);
        return c;
    }

    // Seconde API, sur la même base : journal relevé au niveau le plus bavard, et limite par adresse abaissée. Partagée, son démarrage est long.
    private static readonly Journal Observe = new();
    private static WebApplicationFactory<Program>? _observee;
    private WebApplicationFactory<Program> Observee() => _observee ??= Bd.Api.WithWebHostBuilder(b => b.UseSetting("InformationsClient:LimiteParAdresse", "4")
        .ConfigureLogging(l => l.SetMinimumLevel(LogLevel.Trace).AddProvider(Observe).AddFilter<Journal>(null, LogLevel.Trace)));

    private static Task<HttpResponseMessage> Ouvrir(HttpClient c, string? jeton) => c.PostAsJsonAsync($"{Pub}/ouvrir", new { jeton });
    private static Task<HttpResponseMessage> Envoyer(HttpClient c, string? jeton, object informations) => c.PostAsJsonAsync($"{Pub}/envoyer", new { jeton, informations });
    private async Task EnvoyerOk(string jeton, object informations) => await Session.Verifier(await Envoyer(Visiteur(), jeton, informations), HttpStatusCode.OK, "envoi");

    /// <summary>Tout ce qu'un visiteur peut observer d'une réponse, hors date.</summary>
    private static async Task<string> Vu(HttpResponseMessage r) =>
        $"{(int)r.StatusCode}\n{string.Join('\n', r.Headers.Concat(r.Content.Headers).Where(h => h.Key != "Date").OrderBy(h => h.Key).Select(h => $"{h.Key}: {string.Join(',', h.Value)}"))}\n{await r.Content.ReadAsStringAsync()}";

    private async Task<int> TotalAsync() => (await Dir.GetOk("/api/partenaires?pageSize=1"))["total"]!.GetValue<int>();
    private async Task<JsonNode> LienVuAsync(Guid id) => (await Dir.GetOk($"{I}/liens")).AsArray().Single(l => l!.Id() == id)!;
    private async Task<JsonNode> ReceptionAsync(Guid lien) => await Dir.GetOk($"{I}/receptions/{(await LienVuAsync(lien))["reception"]!.Id()}");
    private async Task<JsonNode> FicheAsync(Guid id) => await Dir.GetOk($"/api/partenaires/{id}");

    [FactIntegration]
    public async Task Exigences_1_et_2_le_jeton_n_est_ni_en_base_ni_dans_l_adresse()
    {
        var l = await Dir.PostOk($"{I}/liens", new { repere = "Villa Modèle" });
        Assert.Matches("^http://localhost:3000/informations#[A-Za-z0-9_-]{43}$", l.Texte("lien"));
        var jeton = l.Texte("lien").Split('#')[1];
        using var portee = Bd.Api.Services.CreateScope();
        var db = portee.ServiceProvider.GetRequiredService<PartenairesDbContext>();
        var ligne = await db.Database.SqlQueryRaw<string>("SELECT row_to_json(d)::text AS \"Value\" FROM partenaires.demandes_informations d WHERE \"Id\" = {0}", l.Id()).SingleAsync();
        Assert.DoesNotContain(jeton, ligne);
        Assert.Contains(Modules.Partenaires.Domain.DemandeInformations.EmpreinteDe(jeton), ligne);
        // Ni le suivi interne, ni l'empreinte utilisée comme jeton n'ouvrent quoi que ce soit.
        Assert.DoesNotContain("mpreinte", (await Dir.GetOk($"{I}/liens")).ToJsonString());
        await Session.Verifier(await Ouvrir(Visiteur(), Modules.Partenaires.Domain.DemandeInformations.EmpreinteDe(jeton)), HttpStatusCode.NotFound, "empreinte");
    }

    [FactIntegration]
    public async Task Exigence_3_ouvrir_ne_dit_que_la_validite_et_aucune_session_ne_compte()
    {
        var (_, jeton) = await LienAsync(partenaireId: await Prep.ClientAsync());
        var r = await Ouvrir(Visiteur(), jeton);
        var corps = JsonNode.Parse(await r.Content.ReadAsStringAsync())!.AsObject();
        Assert.Equal(["expireLe"], corps.Select(p => p.Key));
        Assert.False(r.Headers.Contains("Set-Cookie"));
        Assert.Equal("no-store", r.Headers.CacheControl!.ToString());

        // Envoi depuis un navigateur connecté : traité comme un visiteur, sans cookie émis ni auteur retenu.
        Dir.Client.DefaultRequestHeaders.Add("Origin", "http://localhost");
        var e = await Envoyer(Dir.Client, jeton, new { nature = "morale", raisonSociale = "x", rc = "77" });
        Dir.Client.DefaultRequestHeaders.Remove("Origin");
        Assert.Equal(HttpStatusCode.OK, e.StatusCode);
        Assert.False(e.Headers.Contains("Set-Cookie"));

        // Le jeton n'ouvre aucune autre route : ni en cookie, ni en porteur, ni dans l'adresse.
        var (_, autre) = await LienAsync();
        foreach (var chemin in new[] { "/api/partenaires", $"{I}/liens", "/api/auth/me", "/api/projets", "/api/notifications/informations", "/api/evenements", "/api/users" })
        {
            using var q = new HttpRequestMessage(HttpMethod.Get, $"{chemin}?jeton={autre}");
            q.Headers.Add("Authorization", $"Bearer {autre}");
            q.Headers.Add("Cookie", $"progix_token={autre}");
            Assert.Equal(HttpStatusCode.Unauthorized, (await Visiteur().SendAsync(q)).StatusCode);
        }
        foreach (var chemin in new[] { Pub, $"{Pub}/liens", $"{Pub}/{autre}", $"{Pub}/../partenaires", $"{Pub}/%2e%2e/%2e%2e/partenaires" })
            Assert.Contains((await Visiteur().PostAsJsonAsync(chemin, new { jeton = autre })).StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Unauthorized, HttpStatusCode.MethodNotAllowed });
        foreach (var chemin in new[] { "ouvrir", "envoyer" }) Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Visiteur().GetAsync($"{Pub}/{chemin}?jeton={autre}")).StatusCode);
    }

    [FactIntegration]
    public async Task Exigence_4_inconnu_expire_annule_utilise_meme_reponse()
    {
        var (_, utilise) = await LienAsync();
        await EnvoyerOk(utilise, new { nature = "morale", raisonSociale = Nom("Sté") });
        var (idAnnule, annule) = await LienAsync();
        await Session.Verifier(await Dir.PostAsync($"{I}/liens/{idAnnule}/annuler"), HttpStatusCode.NoContent, "annulation");
        var (idExpire, expire) = await LienAsync();
        await Bd.SqlAsync("UPDATE partenaires.demandes_informations SET \"ExpireLe\" = now() - interval '1 second' WHERE \"Id\" = @id", idExpire);
        var (_, bon) = await LienAsync();
        var modifie = (bon[0] == 'A' ? 'B' : 'A') + bon[1..];
        var jetons = new[] { utilise, annule, expire, modifie, "", null, bon + "=", bon[..^1], new string('a', 5000), "' OR 1=1 --", "\u0000" };

        foreach (var geste in new Func<string?, Task<HttpResponseMessage>>[] { j => Ouvrir(Visiteur(), j), j => Envoyer(Visiteur(), j, new { nature = "morale", raisonSociale = "x" }) })
        {
            var vues = new HashSet<string>();
            foreach (var j in jetons) vues.Add(await Vu(await geste(j)));
            Assert.StartsWith("404", Assert.Single(vues));
        }
        // Une saisie invalide se signale de la même façon, que le lien soit bon ou non.
        Assert.Equal(await Vu(await Envoyer(Visiteur(), bon, new { nature = "morale" })), (await Vu(await Envoyer(Visiteur(), modifie, new { nature = "morale" }))));
        Assert.Equal(["annule", "expire"], new[] { (await LienVuAsync(idAnnule)).Texte("etat"), (await LienVuAsync(idExpire)).Texte("etat") });
        // Seul un lien en attente s'annule.
        await Session.Verifier(await Dir.PostAsync($"{I}/liens/{idExpire}/annuler"), HttpStatusCode.Conflict, "lien expiré");
    }

    [FactIntegration]
    public async Task Exigence_5_envois_simultanes_une_seule_fiche()
    {
        var (id, jeton) = await LienAsync();
        var nom = Nom("Simultanée");
        var reponses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Envoyer(Visiteur(), jeton, new { nature = "morale", raisonSociale = nom, architecte = new { nom = nom + " archi" } })));
        Assert.Equal(1, reponses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(11, reponses.Count(r => r.StatusCode == HttpStatusCode.NotFound));
        Assert.Equal(2, (await Dir.GetOk($"/api/partenaires?q={nom}"))["total"]!.GetValue<int>());
        Assert.Equal("rempli", (await LienVuAsync(id)).Texte("etat"));

        // Deux liens différents, le même ICE au même moment : une fiche, l'autre envoi est un doublon, et personne ne voit d'erreur.
        var ice = Chiffres(15);
        var liens = new List<(Guid Id, string Jeton)>();
        for (var i = 0; i < 6; i++) liens.Add(await LienAsync());
        var vues = await Task.WhenAll(liens.Select(async l => await Vu(await Envoyer(Visiteur(), l.Jeton, new { nature = "morale", raisonSociale = nom + " B", ice }))));
        Assert.StartsWith("200", Assert.Single(vues.Distinct()));
        Assert.Equal(1, (await Dir.GetOk($"/api/partenaires?q={ice}"))["total"]!.GetValue<int>());
        var etats = new List<string>();
        foreach (var l in liens) etats.Add((await LienVuAsync(l.Id))["reception"]!.Texte("etat"));
        Assert.Equal((1, 5), (etats.Count(e => e == "traitee"), etats.Count(e => e == "doublon")));
    }

    [FactIntegration]
    public async Task Exigence_6_limites_et_taille_du_corps()
    {
        async Task<int> Admis(int n, Func<int, string> transmise, bool envoyer = false)
        {
            var c = Visiteur(Observee());
            var admis = 0;
            for (var i = 0; i < n; i++)
            {
                using var q = new HttpRequestMessage(HttpMethod.Post, $"{Pub}/{(envoyer ? "envoyer" : "ouvrir")}") { Content = JsonContent.Create(new { jeton = "x" }) };
                q.Headers.Add("X-Forwarded-For", transmise(i));
                var r = await c.SendAsync(q);
                if (r.StatusCode != HttpStatusCode.TooManyRequests) admis++; else Assert.True(r.Headers.Contains("Retry-After"));
            }
            return admis;
        }
        // Un visiteur qui change de faux X-Forwarded-For à chaque appel reste limité ; les deux points d'accès partagent la limite.
        Assert.Equal(3, await Admis(3, i => $"198.51.100.{i}, 203.0.113.7, 172.18.0.5"));
        Assert.Equal(1, await Admis(20, i => $"198.51.100.{i}, 203.0.113.7, 172.18.0.5", envoyer: true));
        Assert.Equal(1, await Admis(1, _ => "203.0.113.8, 172.18.0.5"));

        var (_, jeton) = await LienAsync();
        foreach (var morceaux in new[] { false, true })
        {
            using var q = new HttpRequestMessage(HttpMethod.Post, $"{Pub}/envoyer") { Content = new StringContent($"{{\"jeton\":\"{jeton}\",\"informations\":{{\"adresse\":\"{new string('x', 70000)}\"}}}}", Encoding.UTF8, "application/json") };
            // Longueur non annoncée : la lecture s'arrête quand même à la limite.
            if (morceaux) q.Headers.TransferEncodingChunked = true;
            await Session.Verifier(await Visiteur().SendAsync(q), HttpStatusCode.RequestEntityTooLarge, "corps trop grand");
        }
        await Session.Verifier(await Ouvrir(Visiteur(), jeton), HttpStatusCode.OK, "le lien reste ouvert");
    }

    [FactIntegration]
    public async Task Exigence_7_champs_inconnus_refuses_et_texte_brut_partout()
    {
        var (_, jeton) = await LienAsync();
        var avant = await TotalAsync();
        foreach (var infos in new object[]
        {
            new { nature = "morale", raisonSociale = "x", exonereTva = true }, new { nature = "morale", raisonSociale = "x", type = "bet" }, new { nature = "morale", raisonSociale = "x", archive = true },
            new { nature = "morale", raisonSociale = "x", id = Guid.NewGuid() }, new { nature = "morale", raisonSociale = new string('x', 201) }, new { nature = "morale", raisonSociale = "x", ice = "1" },
        }) await Session.Verifier(await Envoyer(Visiteur(), jeton, infos), HttpStatusCode.BadRequest, "envoi refusé");
        using (var q = new HttpRequestMessage(HttpMethod.Post, $"{Pub}/envoyer") { Content = new StringContent($"jeton={jeton}", Encoding.UTF8, "application/x-www-form-urlencoded") })
            await Session.Verifier(await Visiteur().SendAsync(q), HttpStatusCode.UnsupportedMediaType, "formulaire d'une autre page");
        Assert.Equal(avant, await TotalAsync());

        // Une société au nom de formule : texte dans la fiche, et texte, jamais formule, dans l'export Excel des factures.
        var formule = $"=HYPERLINK(\"http://pirate.example\",\"{Preparation.Lettres()}\")";
        await EnvoyerOk(jeton, new { nature = "morale", raisonSociale = formule, ice = Chiffres(15), rc = "@SUM(1)", adresse = "<img src=x onerror=alert(1)>", ville = "-1+1", telephone = "+212600000001" });
        var id = (await Dir.GetOk($"/api/partenaires?q={Uri.EscapeDataString(formule)}"))["items"]!.AsArray().Single()!.Id();
        var fiche = await FicheAsync(id);
        Assert.Equal((formule, "client_final", false, "<img src=x onerror=alert(1)>"), (fiche.Texte("nom"), fiche.Texte("type"), fiche["exonereTva"]!.GetValue<bool>(), fiche.Texte("adresse")));
        var facture = await Prep.FactureAsync("APT", id);
        await Dir.PostOk($"/api/factures/{facture.Id()}/signer");
        var pdf = await Dir.GetAsync($"/api/factures/{facture.Id()}/pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var vus = 0;
        foreach (var etat in (await Dir.GetOk("/api/synthese/etats"))["themes"]!.AsArray().SelectMany(t => t!["etats"]!.AsArray()).Select(e => e!["code"]!.GetValue<string>()))
        {
            var r = await Dir.GetAsync($"/api/synthese/etats/{etat}/excel");
            if (!r.IsSuccessStatusCode) continue;
            using var wb = new XLWorkbook(await r.Content.ReadAsStreamAsync());
            foreach (var c in wb.Worksheets.SelectMany(w => w.CellsUsed()).Where(c => c.HasFormula ? c.FormulaA1.Contains("pirate") : c.GetFormattedString().Contains("pirate"))) { Assert.False(c.HasFormula); vus++; }
        }
        Assert.True(vus > 0, "la société doit figurer dans au moins un export");
    }

    [FactIntegration]
    public async Task Exigence_9_autre_origine_refusee_sans_consommer_le_lien()
    {
        var (_, jeton) = await LienAsync();
        foreach (var origine in new[] { "https://pirate.example", "null", null })
        {
            await Session.Verifier(await Ouvrir(Visiteur(origine: origine), jeton), HttpStatusCode.Forbidden, "ouverture");
            await Session.Verifier(await Envoyer(Visiteur(origine: origine), jeton, new { nature = "morale", raisonSociale = "x" }), HttpStatusCode.Forbidden, "envoi");
        }
        await Session.Verifier(await Ouvrir(Visiteur(), jeton), HttpStatusCode.OK, "le lien reste ouvert");
    }

    private sealed class Journal : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lignes { get; } = new();
        public ILogger CreateLogger(string categorie) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<T>(T etat) where T : notnull { Lignes.Enqueue(etat.ToString() ?? ""); return null; }
        public bool IsEnabled(LogLevel niveau) => true;
        public void Log<T>(LogLevel niveau, EventId id, T etat, Exception? e, Func<T, Exception?, string> texte) => Lignes.Enqueue($"{texte(etat, e)} {e}");
    }

    [FactIntegration]
    public async Task Exigence_10_journal_sans_jeton_ni_donnee_personnelle_et_purge_a_trente_jours()
    {
        var api = Observee();
        var dir = new Session(api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true }), "directeur");
        await dir.ConnecterAsync(BaseDeTest.MotDePasse);
        string nom = Nom("Secrète"), ice = Chiffres(15);
        var (id, jeton) = await LienAsync(dir);
        var v = Visiteur(api);
        await Ouvrir(v, jeton);
        await Envoyer(v, jeton, new { nature = "morale", raisonSociale = nom, ice, inconnu = 1 });
        await Session.Verifier(await Envoyer(v, jeton, new { nature = "morale", raisonSociale = nom, ice, email = $"{ice}@exemple.ma" }), HttpStatusCode.OK, "envoi");
        await Ouvrir(v, jeton);
        var (idAnnule, jetonAnnule) = await LienAsync(dir);
        await dir.PostAsync($"{I}/liens/{idAnnule}/annuler");
        await Envoyer(v, jetonAnnule, new { nature = "morale", raisonSociale = nom });

        var tout = string.Join('\n', Observe.Lignes);
        foreach (var secret in new[] { jeton, jetonAnnule, nom, ice }) Assert.DoesNotContain(secret, tout);
        foreach (var trace in new[] { $"lien {id} créé", $"lien {id} rempli", $"ouverture refusée, lien {id}, état rempli", $"lien {idAnnule} annulé", $"réception refusée, lien {idAnnule}, état annule" }) Assert.Contains(trace, tout);

        // Trente jours après le traitement, le contenu s'efface ; une réception encore à traiter garde le sien.
        var (idDoublon, jetonDoublon) = await LienAsync();
        await EnvoyerOk(jetonDoublon, new { nature = "morale", raisonSociale = nom, ice });
        async Task PurgerAsync() { using var p = Bd.Api.Services.CreateScope(); await p.ServiceProvider.GetRequiredService<PurgeReceptions>().ExecuterAsync(); }
        async Task<bool> Garde(Guid lien) => (await ReceptionAsync(lien))["contenu"] is not null;
        async Task Vieillir(Guid lien, int jours) => await Bd.SqlAsync($"UPDATE partenaires.receptions_informations SET \"CreatedAt\" = now() - interval '{jours} days', \"TraiteeLe\" = CASE WHEN \"TraiteeLe\" IS NULL THEN NULL ELSE now() - interval '{jours} days' END WHERE \"DemandeId\" = @id", lien);
        foreach (var l in new[] { id, idDoublon }) await Vieillir(l, 29);
        await PurgerAsync();
        Assert.Equal((true, true), (await Garde(id), await Garde(idDoublon)));
        foreach (var l in new[] { id, idDoublon }) await Vieillir(l, 31);
        await PurgerAsync();
        Assert.Equal((false, true), (await Garde(id), await Garde(idDoublon)));
        await Dir.PostOk($"{I}/receptions/{(await ReceptionAsync(idDoublon)).Id()}/ecarter");
        await Vieillir(idDoublon, 31);
        await PurgerAsync();
        Assert.False(await Garde(idDoublon));
    }

    [FactIntegration]
    public async Task Nouveau_client_cree_a_verifier_avec_ses_partenaires()
    {
        var bet = await Dir.PostOk("/api/partenaires", new { type = "bet", nature = "autre", raisonSociale = Nom("BET connu"), telephone = "0522000001", exonereTva = false });
        var (id, jeton) = await LienAsync();
        string nom = Preparation.Lettres(9), cin = $"ZZ{Chiffres(6)}";
        await EnvoyerOk(jeton, new
        {
            nature = "physique", civilite = "Mme", nomFamille = nom, prenom = "Lina", cin = cin.ToLowerInvariant(), dateNaissance = "1980-03-05", ville = "Rabat",
            bureauEtudes = new { nom = bet.Texte("nom").ToUpperInvariant(), telephone = "05 22 00 00 02", adresse = "3 rue X" }, architecte = new { nom = $"Atelier {nom}" }, laboratoire = new { nom = "", telephone = "" },
        });
        var r = await ReceptionAsync(id);
        Assert.Equal("propositions", r.Texte("etat"));
        Assert.Equal(["creee", "rapprochee", "creee"], r["fiches"]!.AsArray().Select(f => f!.Texte("action")));
        // Le bureau d'études connu n'est pas modifié : tout y est proposé, champ vide compris.
        Assert.Equal(["adresse", "telephone"], r["propositions"]!.AsArray().Select(p => p!.Texte("champ")).Order());
        Assert.Equal("0522000001", (await FicheAsync(bet.Id())).Texte("telephone"));

        var liste = await Dir.GetOk($"/api/partenaires?q={nom}&aVerifier=true");
        Assert.Equal(2, liste["total"]!.GetValue<int>());
        var client = await FicheAsync(r["fiches"]![0]!.Id());
        Assert.Equal((cin, "client_final", "lien", true), (client.Texte("cin"), client.Texte("type"), client.Texte("provenance"), client["aVerifier"]!.GetValue<bool>()));
        await Session.Verifier(await Dir.PostAsync($"/api/partenaires/{client.Id()}/verifier"), HttpStatusCode.NoContent, "vérification");
        client = await FicheAsync(client.Id());
        Assert.False(client["aVerifier"]!.GetValue<bool>());
        Assert.NotNull(client["verifieLe"]);
        Assert.NotEmpty(client.Texte("verifiePar"));
        await Session.Verifier(await Dir.PostAsync($"/api/partenaires/{client.Id()}/verifier"), HttpStatusCode.Conflict, "déjà vérifiée");
    }

    [FactIntegration]
    public async Task Fiche_existante_vides_remplis_differences_proposees()
    {
        var nom = Nom("Existante");
        var id = (await Dir.PostOk("/api/partenaires", new { type = "entreprise_construction", nature = "morale", raisonSociale = nom, telephone = "0522000001", adresse = "12, rue Modèle", exonereTva = true, attestationNumero = "A1" })).Id();
        var (premier, ancien) = await LienAsync(partenaireId: id);
        var (lien, jeton) = await LienAsync(partenaireId: id);
        // Un nouveau lien annule le précédent.
        Assert.Equal("annule", (await LienVuAsync(premier)).Texte("etat"));
        await Session.Verifier(await Ouvrir(Visiteur(), ancien), HttpStatusCode.NotFound, "ancien lien");

        var ice = Chiffres(15);
        var ouverte = (await FicheAsync(id)).Texte("version");
        await EnvoyerOk(jeton, new { nature = "morale", raisonSociale = nom.ToUpperInvariant(), ice, telephone = "+212 6 00 00 00 09", adresse = "12 RUE MODELE", email = "a@exemple.ma" });
        // Une fiche restée ouverte pendant la réception n'efface pas ce que le client vient d'envoyer.
        await Session.Verifier(await Dir.PutAsync($"/api/partenaires/{id}", new { type = "client_final", nature = "morale", raisonSociale = nom, exonereTva = true, version = ouverte }), HttpStatusCode.Conflict, "version dépassée");
        var f = await FicheAsync(id);
        Assert.Equal((nom, ice, "0522000001", "12, rue Modèle", "a@exemple.ma"), (f.Texte("nom"), f.Texte("ice"), f.Texte("telephone"), f.Texte("adresse"), f.Texte("email")));
        Assert.Equal(("entreprise_construction", true, "A1", true), (f.Texte("type"), f["exonereTva"]!.GetValue<bool>(), f.Texte("attestationNumero"), f["aVerifier"]!.GetValue<bool>()));
        var p = (await Dir.GetOk($"{I}/fiches/{id}/propositions")).AsArray().Single()!;
        Assert.Equal(("telephone", "+212 6 00 00 00 09", "0522000001"), (p.Texte("champ"), p.Texte("valeur"), p.Texte("actuelle")));
        var url = $"{I}/receptions/{p["receptionId"]!.GetValue<Guid>()}/propositions/{p.Id()}";
        Assert.Equal("traitee", (await Dir.PostOk(url, new { accepter = true })).Texte("etat"));
        Assert.Equal("+212 6 00 00 00 09", (await FicheAsync(id)).Texte("telephone"));
        await Session.Verifier(await Dir.PostAsync(url, new { accepter = false }), HttpStatusCode.Conflict, "déjà traitée");

        // Changement de catégorie : une seule proposition pour toute l'identité, refusée puis acceptée.
        foreach (var accepter in new[] { false, true })
        {
            var (l2, j2) = await LienAsync(partenaireId: id);
            await EnvoyerOk(j2, new { nature = "physique", nomFamille = "Modèle", prenom = "Omar", cin = $"ZZ{Chiffres(6)}" });
            var r = await ReceptionAsync(l2);
            Assert.Equal("identite", r["propositions"]!.AsArray().Single()!.Texte("champ"));
            await Dir.PostOk($"{I}/receptions/{r.Id()}/propositions/{r["propositions"]![0]!.Id()}", new { accepter });
            f = await FicheAsync(id);
            Assert.Equal(accepter ? "physique" : "morale", f.Texte("nature"));
            Assert.True(f["exonereTva"]!.GetValue<bool>());
        }
        Assert.Equal((null, "Omar"), (f["ice"]?.GetValue<string>(), f.Texte("prenom")));
    }

    [FactIntegration]
    public async Task Doublon_sans_ecriture_et_invisible_du_client()
    {
        var porteur = await Prep.ClientAsync();
        var ice = (await FicheAsync(porteur)).Texte("ice");
        var visee = await Prep.ClientAsync();
        var (sansDoublon, temoin) = await LienAsync();
        var vuNormal = await Vu(await Envoyer(Visiteur(), temoin, new { nature = "morale", raisonSociale = Nom("Témoin") }));
        var avant = await TotalAsync();
        var liens = new List<Guid>();
        foreach (var cible in new Guid?[] { null, visee, null })
        {
            var (l, j) = await LienAsync(partenaireId: cible);
            liens.Add(l);
            // Le client voit exactement la même chose.
            Assert.Equal(vuNormal, await Vu(await Envoyer(Visiteur(), j, new { nature = "morale", raisonSociale = "Autre nom", ice, patente = "555", telephone = "0600000077", architecte = new { nom = Nom("Archi") } })));
        }
        Assert.Equal(avant, await TotalAsync());
        Assert.NotEqual("Autre nom", (await FicheAsync(visee)).Texte("nom"));
        var r = await ReceptionAsync(liens[0]);
        Assert.Equal(("doublon", porteur, "555"), (r.Texte("etat"), r["doublon"]!.Id(), r["contenu"]!.Texte("patente")));

        // Rattachée : mêmes règles qu'une fiche existante. Écartée : rien n'est écrit.
        r = await Dir.PostOk($"{I}/receptions/{r.Id()}/rattacher");
        Assert.Equal(["patente", "raisonSociale", "telephone"], r["propositions"]!.AsArray().Select(p => p!.Texte("champ")).Order());
        Assert.Equal(avant + 1, await TotalAsync());
        await Session.Verifier(await Dir.PostAsync($"{I}/receptions/{r.Id()}/rattacher"), HttpStatusCode.Conflict, "déjà rattachée");
        r = await Dir.PostOk($"{I}/receptions/{(await ReceptionAsync(liens[1])).Id()}/ecarter");
        Assert.Equal("ecartee", r.Texte("etat"));
        Assert.Equal(avant + 1, await TotalAsync());
        Assert.Equal("traitee", (await ReceptionAsync(sansDoublon)).Texte("etat"));
    }

    [FactIntegration]
    public async Task Droits_internes_et_avis_de_la_cloche()
    {
        async Task<Session> CompteAsync(string role) => await Bd.ConnecterAsync(await Prep.UtilisateurAsync(role));
        async Task<List<string>> AvisAsync(Session s) => (await s.GetOk("/api/notifications/informations"))["items"]!.AsArray().Select(a => a!.Texte("lien")).ToList();
        Session ing = await CompteAsync(Roles.Ingenieur), autreIng = await CompteAsync(Roles.Ingenieur), cp = await CompteAsync(Roles.ChefProjet), des = await CompteAsync(Roles.Dessinateur);
        var (id, jeton) = await LienAsync(ing);
        await EnvoyerOk(jeton, new { nature = "morale", raisonSociale = Nom("Avis") });
        var r = await ReceptionAsync(id);
        var lien = $"/clients?reception={r.Id()}";
        foreach (var s in new[] { ing, cp, Dir }) Assert.Contains(lien, await AvisAsync(s));
        foreach (var s in new[] { autreIng, des }) Assert.DoesNotContain(lien, await AvisAsync(s));
        await Session.Verifier(await cp.PostAsync($"/api/partenaires/{r["fiches"]![0]!.Id()}/verifier"), HttpStatusCode.NoContent, "vérification");
        Assert.DoesNotContain(lien, await AvisAsync(ing));

        foreach (var x in new[]
        {
            des.GetAsync($"{I}/liens"), des.PostAsync($"{I}/liens", new { repere = "x" }), des.PostAsync($"{I}/liens/{id}/annuler"), des.GetAsync($"{I}/receptions/{r.Id()}"),
            des.PostAsync($"{I}/receptions/{r.Id()}/ecarter"), des.PostAsync($"/api/partenaires/{Guid.NewGuid()}/verifier"),
        }) await Session.Verifier(await x, HttpStatusCode.Forbidden, "fonction sans les clients");
        await Session.Verifier(await Visiteur().GetAsync($"{I}/liens"), HttpStatusCode.Unauthorized, "sans session");
        // Repère obligatoire pour un nouveau client, fiche archivée refusée.
        await Session.Verifier(await Dir.PostAsync($"{I}/liens", new { repere = "  " }), HttpStatusCode.BadRequest, "repère");
        var archive = await Prep.ClientAsync();
        await Dir.PostAsync($"/api/partenaires/{archive}/archive?archive=true");
        await Session.Verifier(await Dir.PostAsync($"{I}/liens", new { partenaireId = archive }), HttpStatusCode.Conflict, "fiche archivée");
    }

    // ----- propre à la refonte : contrôle des droits, sociétés, portefeuille, activité commerciale

    [FactIntegration]
    public async Task Une_session_limitee_ne_bloque_ni_n_ouvre_les_points_d_acces_publics()
    {
        var client = await Prep.ClientAsync();
        var projetBbr = (await Prep.ProjetAsync(client, "BBR")).Id();
        var sessions = new[] { await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet, "APT")), await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial, "APT")), await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Dessinateur)) };
        var (_, jeton) = await LienAsync();
        var modifie = (jeton[0] == 'A' ? 'B' : 'A') + jeton[1..];
        // Un projet de l'autre société glissé dans l'adresse ferait refuser toute autre requête d'un compte limité : ici, la session ne compte pas.
        string Url(string geste) => $"{Pub}/{geste}?projetId={projetBbr}&entite=BBR";
        var attendu = (Bon: await Vu(await Visiteur().PostAsJsonAsync(Url("ouvrir"), new { jeton })), Mauvais: await Vu(await Visiteur().PostAsJsonAsync(Url("ouvrir"), new { jeton = modifie })));
        Assert.StartsWith("200", attendu.Bon);
        Assert.StartsWith("404", attendu.Mauvais);
        foreach (var s in sessions)
        {
            s.Client.DefaultRequestHeaders.Add("Origin", "http://localhost");
            Assert.Equal(attendu.Bon, await Vu(await s.Client.PostAsJsonAsync(Url("ouvrir"), new { jeton })));
            Assert.Equal(attendu.Mauvais, await Vu(await s.Client.PostAsJsonAsync(Url("ouvrir"), new { jeton = modifie })));
            Assert.Equal(await Vu(await Visiteur().PostAsJsonAsync(Url("envoyer"), new { jeton, informations = new { nature = "morale" } })), await Vu(await s.Client.PostAsJsonAsync(Url("envoyer"), new { jeton, informations = new { nature = "morale" } })));
        }
        // Le contrôle reste entier partout ailleurs : le même projet dans l'adresse d'une route ordinaire est refusé.
        await Session.Verifier(await sessions[0].GetAsync($"/api/partenaires?projetId={projetBbr}"), HttpStatusCode.Forbidden, "projet de l'autre société");
        // Détourner le chemin vers une route protégée n'ouvre rien.
        foreach (var chemin in new[] { $"{Pub}/ouvrir/../../../partenaires", $"{Pub}/ouvrir%2f..%2f..%2fpartenaires", $"{Pub}//ouvrir/../../partenaires", "/api/public/partenaires", "/api/public" })
            Assert.Contains((await Visiteur().GetAsync(chemin)).StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Unauthorized, HttpStatusCode.MethodNotAllowed });
    }

    [FactIntegration]
    public async Task Une_reception_ecrit_la_fiche_sans_creer_de_prospect_et_les_clients_restent_communs_aux_societes()
    {
        Task<long> Fiches() => Bd.EntierAsync("SELECT count(*) FROM commercial.fiches WHERE @id IS NOT NULL", Guid.NewGuid());
        var cpApt = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet, "APT"));
        var cpBbr = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet, "BBR"));
        var avant = await Fiches();
        var (id, jeton) = await LienAsync(cpApt);
        var nom = Nom("Commune");
        await EnvoyerOk(jeton, new { nature = "morale", raisonSociale = nom, ice = Chiffres(15) });
        Assert.Equal(avant, await Fiches());
        var reception = (await LienVuAsync(id))["reception"]!.Id();
        foreach (var s in new[] { cpApt, cpBbr })
        {
            var r = await s.GetOk($"{I}/receptions/{reception}");
            Assert.Equal(nom, r["fiches"]![0]!.Texte("nom"));
            Assert.Equal(1, (await s.GetOk($"/api/partenaires?q={nom}&aVerifier=true"))["total"]!.GetValue<int>());
        }
    }

    [FactIntegration]
    public async Task La_fiche_d_une_societe_du_groupe_ne_se_modifie_pas_par_un_lien()
    {
        // Fiche d'une société du groupe : son identité suit le Paramétrage.
        var fiche = await Prep.ClientAsync(Nom("Groupe"));
        var avant = await FicheAsync(fiche);
        await Bd.SqlAsync("UPDATE partenaires.partenaires SET \"EntiteGroupe\" = 'TEST' WHERE \"Id\" = @id", fiche);
        try
        {
            await Session.Verifier(await Dir.PostAsync($"{I}/liens", new { partenaireId = fiche }), HttpStatusCode.Conflict, "lien pour une société du groupe");
            // Son ICE dans une réception : doublon, qui ne se rattache pas mais s'écarte. Citée comme partenaire : rapprochée, sans proposition.
            var (id, jeton) = await LienAsync();
            await EnvoyerOk(jeton, new { nature = "morale", raisonSociale = "Autre", ice = avant.Texte("ice"), telephone = "0600000088" });
            var r = await ReceptionAsync(id);
            await Session.Verifier(await Dir.PostAsync($"{I}/receptions/{r.Id()}/rattacher"), HttpStatusCode.Conflict, "rattachement refusé");
            Assert.Equal("ecartee", (await Dir.PostOk($"{I}/receptions/{r.Id()}/ecarter")).Texte("etat"));
            var (id2, jeton2) = await LienAsync();
            await EnvoyerOk(jeton2, new { nature = "morale", raisonSociale = Nom("Client"), bureauEtudes = new { nom = avant.Texte("nom"), telephone = "0600000099", adresse = "ailleurs" } });
            r = await ReceptionAsync(id2);
            Assert.Equal(["creee", "rapprochee"], r["fiches"]!.AsArray().Select(f => f!.Texte("action")));
            Assert.Empty(r["propositions"]!.AsArray());
            var apres = await FicheAsync(fiche);
            Assert.Equal((avant.Texte("nom"), avant.Texte("telephone"), avant.Texte("adresse")), (apres.Texte("nom"), apres.Texte("telephone"), apres.Texte("adresse")));
        }
        finally { await Bd.SqlAsync("UPDATE partenaires.partenaires SET \"EntiteGroupe\" = NULL WHERE \"Id\" = @id", fiche); }
    }

    [FactIntegration]
    public async Task Les_droits_viennent_de_la_fonction()
    {
        // Consultation des clients seule (manager commercial à l'origine) : ni liens, ni réceptions, ni import, ni vérification, ni avis.
        var lecteur = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ManagerCommercial));
        await lecteur.GetOk("/api/partenaires");
        var (id, jeton) = await LienAsync();
        await EnvoyerOk(jeton, new { nature = "morale", raisonSociale = Nom("Lecteur") });
        var r = await ReceptionAsync(id);
        foreach (var x in new[]
        {
            lecteur.GetAsync($"{I}/liens"), lecteur.PostAsync($"{I}/liens", new { repere = "x" }), lecteur.GetAsync($"{I}/receptions/{r.Id()}"), lecteur.PostAsync($"{I}/receptions/{r.Id()}/ecarter"),
            lecteur.PostAsync($"/api/partenaires/{r["fiches"]![0]!.Id()}/verifier"), lecteur.PostAsync("/api/partenaires/import-word/enregistrer", new { client = new { action = "ignorer" } }),
        }) await Session.Verifier(await x, HttpStatusCode.Forbidden, "clients en consultation");
        Assert.Empty((await lecteur.GetOk("/api/notifications/informations"))["items"]!.AsArray());
    }
}
