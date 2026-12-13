using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Prospects et fiches (lot 5) : import d'un fichier de l'application salon (aperçu puis confirmation), doublon proposé au lieu d'être créé,
/// aucune coordonnée lisible par un technico-commercial, rattachement à un partenaire et passage client (D3), qualification, portefeuille,
/// chronologie, prescripteurs.
/// </summary>
public class CommercialProspectsTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Prospects = "/api/commercial/prospects";
    private const string Fiches = "/api/commercial/fiches";

    private static readonly Random Hasard = new();
    private static string Chiffres(int n) => new(Enumerable.Range(0, n).Select(_ => (char)('0' + Hasard.Next(10))).ToArray());
    private static string Telephone() => "06" + Chiffres(8);

    private async Task<(Session Session, Guid Id, string Nom)> PersonneAsync(string fonction, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        var moi = await s.GetOk("/api/auth/me");
        return (s, moi.Id(), moi.Texte("fullName"));
    }

    private async Task<Guid> PartenaireAsync(string nom, string? ice = null, string? telephone = null) =>
        (await Dir.PostOk("/api/partenaires", new
        {
            type = "client_final", nature = "morale", raisonSociale = nom, ice, telephone, ville = "Rabat", exonereTva = false, contacts = Array.Empty<object>(),
        })).Id();

    private static async Task<HttpResponseMessage> ImporterAsync(Session s, byte[] fichier, bool confirmer, Guid? commercialId = null, string nom = "export-salon.xlsx")
    {
        using var form = new MultipartFormDataContent();
        var contenu = new ByteArrayContent(fichier);
        contenu.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(contenu, "fichier", nom);
        form.Add(new StringContent("salon"), "source");
        form.Add(new StringContent("Salon International du Bâtiment 2026"), "sourceDetail");
        if (confirmer) form.Add(new StringContent("true"), "confirmer");
        if (commercialId is { } c) form.Add(new StringContent(c.ToString()), "commercialId");
        return await s.Client.PostAsync($"{Prospects}/import", form);
    }

    private static async Task<JsonNode> ImporterOk(Session s, byte[] fichier, bool confirmer, Guid? commercialId = null)
    {
        var r = await ImporterAsync(s, fichier, confirmer, commercialId);
        await Session.Verifier(r, HttpStatusCode.OK, "import de prospects");
        return JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
    }

    /// <summary>Fichier de l'application salon : un titre, puis l'en-tête (ID, Nom complet, Société, Téléphone WhatsApp...).</summary>
    private static byte[] FichierSalon(params string?[][] lignes)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Prospects");
        ws.Cell(1, 1).Value = "Prospects du stand BECOMAR";
        string[] entete = ["ID", "Nom complet", "Société", "Fonction", "Téléphone WhatsApp", "E-mail", "Ville", "Prestations", "Saisi par", "Remarque"];
        for (var c = 0; c < entete.Length; c++) ws.Cell(2, c + 1).Value = entete[c];
        for (var r = 0; r < lignes.Length; r++)
            for (var c = 0; c < lignes[r].Length; c++)
                if (lignes[r][c] is { } v) ws.Cell(r + 3, c + 1).SetValue(v);
        using var flux = new MemoryStream();
        wb.SaveAs(flux);
        return flux.ToArray();
    }

    private static async Task<JsonNode> ProspectAsync(Session s, string nom, string? telephone = null, string? email = null, string? contact = null,
        string? ice = null, string? cin = null, bool malgre = false) =>
        await s.PostOk(Prospects, new
        {
            raisonSociale = nom, source = "terrain", ville = "Casablanca", contactNom = contact, contactFonction = contact is null ? null : "Gérant",
            telephone, email, ice, cin, produitsInteret = new[] { "post_tension" }, malgreDoublonsProbables = malgre,
        });

    private static async Task<JsonArray> ListeAsync(Session s, string q) => (await s.GetOk($"{Prospects}?q={Uri.EscapeDataString(q)}"))["items"]!.AsArray();

    private static async Task<string> TexteAsync(Session s, string chemin)
    {
        var r = await s.GetAsync(chemin);
        await Session.Verifier(r, HttpStatusCode.OK, $"GET {chemin}");
        return await r.Content.ReadAsStringAsync();
    }

    [FactIntegration]
    public async Task Import_du_salon_en_apercu_masque_puis_confirme_sans_recreer_les_doublons()
    {
        var (tc, _, nomTc) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (dcom, _, _) = await PersonneAsync(Roles.DirecteurCommercial);
        var s = Preparation.Lettres(8);
        var tel = Telephone();
        await PartenaireAsync($"Promo {s} SA");
        await ProspectAsync(tc, $"Deja {s}");

        var fichier = FichierSalon(
            ["101", "Karim Alaoui", $"Atlas {s}", "Gérant", tel, "karim@atlas.example", "Casablanca", "Post tension, hourdis", null, "Projet R+5 à Bouskoura"],
            ["102", "Ali", $"ATLAS-{s}", null, Telephone(), null, "Rabat", null, null, null],
            ["103", "Samir", $"Promo {s} SA", null, null, null, "Tanger", null, null, null],
            ["104", "Nora", $"Déjà {s}", null, null, null, "Fès", null, null, null],
            ["105", $"Youssef {s}", null, null, Telephone(), null, "Rabat", "poutrelles", null, null]);

        // Aperçu : rien n'est créé, les doublons sont listés, les téléphones ne se lisent pas.
        var r = await ImporterAsync(tc, fichier, false);
        var brut = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.DoesNotContain(tel, brut);
        Assert.DoesNotContain("karim@atlas.example", brut);
        var apercu = JsonNode.Parse(brut)!;
        Assert.False(apercu["enregistre"]!.GetValue<bool>());
        Assert.Equal((2, 2, 1), (apercu["aCreer"]!.GetValue<int>(), apercu["dejaFiches"]!.GetValue<int>(), apercu["dejaPartenaires"]!.GetValue<int>()));
        var atlas = apercu["details"]!.AsArray().First(x => x!.Texte("raisonSociale") == $"Atlas {s}")!;
        Assert.True(atlas["telephone"]!["masquee"]!.GetValue<bool>());
        Assert.Null(atlas["telephone"]!["valeur"]);
        Assert.Contains("post_tension", atlas["produits"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal("partenaire", apercu["details"]!.AsArray().First(x => x!.Texte("raisonSociale") == $"Promo {s} SA")!.Texte("statut"));
        Assert.Single(await ListeAsync(tc, s));

        // Confirmation : deux prospects créés dans le portefeuille du technico-commercial, commentaire versé dans la chronologie.
        var confirme = await ImporterOk(tc, fichier, true);
        Assert.Equal(2, confirme["aCreer"]!.GetValue<int>());
        var liste = await ListeAsync(tc, s);
        Assert.Equal(3, liste.Count);
        var cree = liste.First(x => x!.Texte("raisonSociale") == $"Atlas {s}")!;
        Assert.Equal(("salon", "Karim Alaoui", nomTc), (cree.Texte("source"), cree.Texte("contactNom"), cree.Texte("commercialNom")));
        Assert.Null(cree["telephone"]!["valeur"]);
        Assert.True(cree["telephone"]!["masquee"]!.GetValue<bool>());
        Assert.Equal("salon:101", cree.Texte("importRef"));
        var particulier = liste.First(x => x!.Texte("raisonSociale") == $"Youssef {s}")!;
        Assert.Null(particulier["contactNom"]);

        var fiche = await tc.GetOk($"{Fiches}/{cree.Id()}");
        Assert.Contains(fiche["chronologie"]!.AsArray(), a => a!.Texte("contenu").Contains("Projet R+5 à Bouskoura", StringComparison.Ordinal));
        // La direction commerciale lit le téléphone importé.
        Assert.Equal(tel, (await dcom.GetOk($"{Fiches}/{cree.Id()}"))["coordonnees"]!["telephone"]!.Texte("valeur"));

        // Un second import du même fichier ne recrée rien.
        var encore = await ImporterOk(tc, fichier, true);
        Assert.Equal(0, encore["aCreer"]!.GetValue<int>());
        Assert.Equal(3, (await ListeAsync(tc, s)).Count);
    }

    [FactIntegration]
    public async Task La_direction_affecte_par_la_colonne_commercial_et_compte_les_prospects_a_affecter()
    {
        var (tc, tcId, nomTc) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (dcom, _, _) = await PersonneAsync(Roles.DirecteurCommercial);
        var s = Preparation.Lettres(8);
        var fichier = FichierSalon(
            ["1", "Contact A", $"Alpha {s}", null, null, null, "Fès", null, nomTc, null],
            ["2", "Contact B", $"Beta {s}", null, null, null, "Fès", null, null, null]);

        var resultat = await ImporterOk(dcom, fichier, true);
        Assert.Equal((2, 1), (resultat["aCreer"]!.GetValue<int>(), resultat["nonAffectes"]!.GetValue<int>()));

        var vues = await ListeAsync(tc, s);
        var alpha = Assert.Single(vues)!;
        Assert.Equal($"Alpha {s}", alpha.Texte("raisonSociale"));
        var detail = await dcom.GetOk($"{Fiches}/{alpha.Id()}");
        var ligne = Assert.Single(detail["historique"]!.AsArray())!;
        Assert.Equal((tcId, "BBR"), (ligne["commercialId"]!.GetValue<Guid>(), ligne.Texte("entite")));
        Assert.Null(ligne["au"]);

        // Le prospect sans commercial apparaît dans le filtre « à affecter » de la direction.
        var aAffecter = (await dcom.GetOk($"{Prospects}?q={s}&nonAffectes=true"))["items"]!.AsArray();
        Assert.Equal($"Beta {s}", Assert.Single(aAffecter)!.Texte("raisonSociale"));
    }

    [FactIntegration]
    public async Task Un_doublon_est_propose_au_lieu_d_etre_cree()
    {
        var (tc, _, _) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (tc2, _, _) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var s = Preparation.Lettres(8);
        var ice = Chiffres(15);
        var tel = Telephone();
        var partenaire = await PartenaireAsync($"Sud Béton {s}", ice, tel);

        // Même nom écrit autrement : le partenaire est proposé, pas de création possible.
        var r = await tc.PostAsync(Prospects, new { raisonSociale = $"SUD-BETON {s}", source = "terrain" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var corps = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        Assert.False(corps["confirmable"]!.GetValue<bool>());
        Assert.Contains(corps["partenaires"]!["probables"]!.AsArray().Concat(corps["partenaires"]!["bloquants"]!.AsArray()), p => p!.Id() == partenaire);
        Assert.Empty(await ListeAsync(tc, s));

        // Même ICE sous un autre nom : bloquant.
        r = await tc.PostAsync(Prospects, new { raisonSociale = $"Autre nom {s}", source = "terrain", ice });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal(partenaire, JsonNode.Parse(await r.Content.ReadAsStringAsync())!["partenaires"]!["bloquants"]![0]!.Id());

        // Même téléphone seulement : confirmation possible.
        r = await tc.PostAsync(Prospects, new { raisonSociale = $"Chantier {s}", source = "terrain", telephone = tel });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var parTelephone = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        Assert.True(parTelephone["confirmable"]!.GetValue<bool>());
        // Le technico-commercial ne voit pas les téléphones : le partenaire qui porte ce numéro n'est pas nommé (passe du 2026-12-13).
        var anonyme = parTelephone["partenaires"]!["probables"]![0]!;
        Assert.Null(anonyme["id"]);
        Assert.DoesNotContain($"Sud Béton {s}", anonyme.Texte("nom"));
        await ProspectAsync(tc, $"Chantier {s}", telephone: tel, malgre: true);

        // Même nom qu'une fiche existante : refusé, la fiche est indiquée.
        r = await tc2.PostAsync(Prospects, new { raisonSociale = $"chantier  {s}", source = "terrain" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Contains("existe déjà", await Session.Message(r));

        // Le partenaire proposé s'ouvre : sa fiche entre dans le portefeuille du technico-commercial ; un autre ne la prend pas.
        var ouverte = await tc.PostOk($"{Fiches}/partenaire/{partenaire}");
        Assert.Equal("client", ouverte.Texte("statut"));
        Assert.Equal(partenaire, (await tc.GetOk($"{Fiches}/{ouverte.Id()}"))["fiche"]!["partenaireId"]!.GetValue<Guid>());
        await Session.Verifier(await tc2.PostAsync($"{Fiches}/partenaire/{partenaire}"), HttpStatusCode.Forbidden, "fiche tenue par un autre commercial");
        await Session.Verifier(await tc2.GetAsync($"{Fiches}/{ouverte.Id()}"), HttpStatusCode.NotFound, "fiche hors portefeuille");
    }

    [FactIntegration]
    public async Task Aucune_coordonnee_n_est_lisible_par_un_technico_commercial()
    {
        var (tc, _, _) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (dcom, _, _) = await PersonneAsync(Roles.DirecteurCommercial);
        var s = Preparation.Lettres(8);
        var tel = Telephone();
        var id = (await ProspectAsync(tc, $"Riad {s}", telephone: tel, contact: "Hind Amrani")).Id();

        foreach (var chemin in new[] { $"{Prospects}?q={s}", $"{Fiches}/{id}", $"{Fiches}/{id}/activites", $"{Prospects}/options" })
            Assert.DoesNotContain(tel, await TexteAsync(tc, chemin));
        var fiche = await tc.GetOk($"{Fiches}/{id}");
        Assert.True(fiche["coordonneesMasquees"]!.GetValue<bool>());
        Assert.True(fiche["coordonnees"]!["telephone"]!["masquee"]!.GetValue<bool>());
        Assert.False(fiche["coordonnees"]!["email"]!["masquee"]!.GetValue<bool>());
        await Session.Verifier(await tc.GetAsync($"{Prospects}/export.xlsx?q={s}"), HttpStatusCode.Forbidden, "export par un technico-commercial");

        // Modifier la fiche sans voir le téléphone ne l'efface pas ; un courriel vide se complète, une seule fois.
        await tc.PutOk($"{Fiches}/{id}", new { raisonSociale = $"Riad {s}", source = "salon", ville = "Marrakech", telephone = (string?)null, contactNom = "Hind Amrani" });
        await tc.PostOk($"{Fiches}/{id}/coordonnees", new { email = "hind@riad.example" });
        await Session.Verifier(await tc.PostAsync($"{Fiches}/{id}/coordonnees", new { email = "autre@riad.example" }), HttpStatusCode.Conflict, "courriel déjà renseigné");
        await Session.Verifier(await tc.PostAsync($"{Fiches}/{id}/coordonnees", new { telephone = "0600000000" }), HttpStatusCode.Conflict, "téléphone déjà renseigné");
        var vue = await dcom.GetOk($"{Fiches}/{id}");
        Assert.Equal((tel, "hind@riad.example", "Marrakech"), (vue["coordonnees"]!["telephone"]!.Texte("valeur"), vue["coordonnees"]!["email"]!.Texte("valeur"), vue["fiche"]!.Texte("ville")));

        // L'export de la direction porte le téléphone.
        var export = await dcom.GetAsync($"{Prospects}/export.xlsx?q={s}");
        await Session.Verifier(export, HttpStatusCode.OK, "export par la direction commerciale");
        using (var wb = new XLWorkbook(new MemoryStream(await export.Content.ReadAsByteArrayAsync())))
            Assert.Contains(wb.Worksheet(1).CellsUsed(), c => c.GetString() == tel);

        // Après le rattachement, les coordonnées viennent de la fiche partenaire, toujours masquées.
        var rattache = await tc.PostOk($"{Fiches}/{id}/rattacher", new { });
        Assert.False(rattache["existant"]!.GetValue<bool>());
        var apres = await TexteAsync(tc, $"{Fiches}/{id}");
        Assert.DoesNotContain(tel, apres);
        Assert.DoesNotContain("hind@riad.example", apres);
        Assert.Equal("partenaire", JsonNode.Parse(apres)!["identite"]!.Texte("source"));
    }

    [FactIntegration]
    public async Task Le_rattachement_cree_le_partenaire_ou_rejoint_celui_du_meme_ice_et_le_client_vient_de_la_premiere_facture()
    {
        var (tc, _, _) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (dcom, _, _) = await PersonneAsync(Roles.DirecteurCommercial);
        var s = Preparation.Lettres(8);

        // Création : identité, contact et coordonnées passent à la fiche partenaire et sont vidés de la fiche commerciale.
        var ice = Chiffres(15);
        var tel = Telephone();
        var nouveau = (await ProspectAsync(tc, $"Horizon {s} SARL", telephone: tel, email: "contact@horizon.example", contact: "Laila Fassi", ice: ice)).Id();
        var r = await tc.PostOk($"{Fiches}/{nouveau}/rattacher", new { });
        var partenaireId = r["partenaireId"]!.GetValue<Guid>();
        var partenaire = await Dir.GetOk($"/api/partenaires/{partenaireId}");
        Assert.Equal((ice, tel, "client_final"), (partenaire.Texte("ice"), partenaire.Texte("telephone"), partenaire.Texte("type")));
        Assert.Contains(partenaire["contacts"]!.AsArray(), c => c!.Texte("nom") == "Laila Fassi");
        var fiche = await dcom.GetOk($"{Fiches}/{nouveau}");
        Assert.Equal(("partenaire", ice), (fiche["identite"]!.Texte("source"), fiche["identite"]!.Texte("ice")));
        Assert.Equal("prospect", fiche["fiche"]!.Texte("statut"));
        Assert.Contains(fiche["chronologie"]!.AsArray(), a => a!.Texte("contenu").Contains("créé dans PROGIX", StringComparison.Ordinal));
        await Session.Verifier(await tc.PostAsync($"{Fiches}/{nouveau}/rattacher", new { }), HttpStatusCode.Conflict, "déjà rattachée");

        // Même ICE qu'un client déjà facturé : rattachement à ce client, contact ajouté, passage client d'office (D3) et alerte sans ouverture.
        var client = await Prep.ClientAsync($"Facturé {s} SA");
        await Prep.FactureAsync(Entites.Bbr, client);
        var iceClient = (await Dir.GetOk($"/api/partenaires/{client}")).Texte("ice");
        var prospect = (await ProspectAsync(tc, $"Chantier Anfa {s}", contact: "Nadia Berrada")).Id();
        await tc.PutOk($"{Fiches}/{prospect}", new { raisonSociale = $"Chantier Anfa {s}", source = "terrain", contactNom = "Nadia Berrada", ice = iceClient });
        r = await tc.PostOk($"{Fiches}/{prospect}/rattacher", new { });
        Assert.True(r["existant"]!.GetValue<bool>());
        Assert.Equal(client, r["partenaireId"]!.GetValue<Guid>());
        Assert.Contains((await Dir.GetOk($"/api/partenaires/{client}"))["contacts"]!.AsArray(), c => c!.Texte("nom") == "Nadia Berrada");
        var devenu = await dcom.GetOk($"{Fiches}/{r["ficheId"]!.GetValue<Guid>()}");
        Assert.Equal("client", devenu["fiche"]!.Texte("statut"));
        Assert.NotNull(devenu["fiche"]!["devenuClientLe"]);
        Assert.Contains(devenu["alertes"]!.AsArray(), a => a!.GetValue<string>().Contains("sans ouverture de compte", StringComparison.Ordinal));
        Assert.Equal($"Facturé {s} SA", devenu["fiche"]!.Texte("raisonSociale"));

        // Partenaire qui a déjà sa fiche : le prospect y est réuni, avec sa chronologie.
        var autreClient = await PartenaireAsync($"Réuni {s}");
        var ficheClient = (await dcom.PostOk($"{Fiches}/partenaire/{autreClient}")).Id();
        var aReunir = (await ProspectAsync(tc, $"Prospect à réunir {s}")).Id();
        await tc.PostOk($"{Fiches}/{aReunir}/activites", new { type = "appel", contenu = "Premier appel" });
        r = await tc.PostOk($"{Fiches}/{aReunir}/rattacher", new { partenaireId = autreClient });
        Assert.True(r["reunie"]!.GetValue<bool>());
        Assert.Equal(ficheClient, r["ficheId"]!.GetValue<Guid>());
        await Session.Verifier(await dcom.GetAsync($"{Fiches}/{aReunir}"), HttpStatusCode.NotFound, "prospect réuni");
        var reunie = await tc.GetOk($"{Fiches}/{ficheClient}");
        Assert.Contains(reunie["chronologie"]!.AsArray(), a => a!.Texte("contenu") == "Premier appel");
        Assert.Contains(reunie["historique"]!.AsArray(), h => h!.Texte("entite") == "BBR");

        // Personne physique (CIN) : « prénom nom » ; le partenaire créé reçoit prénom et nom de famille.
        var physique = (await ProspectAsync(tc, $"Youssef {s}", cin: "AB" + Chiffres(6))).Id();
        r = await tc.PostOk($"{Fiches}/{physique}/rattacher", new { });
        var personne = await Dir.GetOk($"/api/partenaires/{r["partenaireId"]!.GetValue<Guid>()}");
        Assert.Equal(("physique", "Youssef", s), (personne.Texte("nature"), personne.Texte("prenom"), personne.Texte("nomFamille")));
        await Session.Verifier(await tc.PostAsync(Prospects, new { raisonSociale = $"Mono{s}", source = "terrain", cin = "ZZ" + Chiffres(6) }), HttpStatusCode.BadRequest, "personne physique sans prénom");
    }

    [FactIntegration]
    public async Task Qualification_affectation_conditions_et_archive()
    {
        var (tc, _, _) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (tc2, tc2Id, nomTc2) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (dcom, _, _) = await PersonneAsync(Roles.DirecteurCommercial);
        var s = Preparation.Lettres(8);
        var id = (await ProspectAsync(tc, $"Qualif {s}")).Id();

        await tc.PostOk($"{Fiches}/{id}/statut-prospect", new { statut = "a_qualifier" });
        await tc.PostOk($"{Fiches}/{id}/activites", new { type = "visite_chantier", contenu = "Visite du terrain, R+3 prévu" });
        await Session.Verifier(await tc.PostAsync($"{Fiches}/{id}/activites", new { type = "changement_statut", contenu = "x x" }), HttpStatusCode.BadRequest, "type réservé");
        var chronologie = (await tc.GetOk($"{Fiches}/{id}"))["chronologie"]!.AsArray().Select(a => a!.Texte("contenu")).ToList();
        Assert.Contains("Prospect : Nouveau → À qualifier.", chronologie);
        Assert.Contains("Visite du terrain, R+3 prévu", chronologie);

        // Seule la direction commerciale affecte ; le portefeuille suit l'affectation.
        await Session.Verifier(await tc.PostAsync($"{Fiches}/{id}/affecter", new { entite = "BBR", commercialId = tc2Id }), HttpStatusCode.Forbidden, "affectation par un technico-commercial");
        await dcom.PostOk($"{Fiches}/{id}/affecter", new { entite = "BBR", commercialId = tc2Id });
        await Session.Verifier(await tc.GetAsync($"{Fiches}/{id}"), HttpStatusCode.NotFound, "ancien titulaire");
        var vue = await tc2.GetOk($"{Fiches}/{id}");
        Assert.Equal(nomTc2, vue["conditions"]!.AsArray().Single(c => c!.Texte("entite") == "BBR")!.Texte("commercialNom"));
        Assert.Contains(vue["historique"]!.AsArray(), h => h!["commercialId"]!.GetValue<Guid>() == tc2Id && h["au"] is null);
        await Session.Verifier(await dcom.PostAsync($"{Fiches}/{id}/affecter", new { entite = "APT", commercialId = tc2Id }), HttpStatusCode.Conflict, "commercial limité à l'autre société");

        // Conditions : le titulaire règle les siennes ; région et assurance reviennent à la direction ; l'autre société lui est fermée.
        await tc2.PutOk($"{Fiches}/{id}/conditions/BBR", new { codeTarifaire = "T2", modePaiement = "Chèque", delaiPaiement = "60 jours" });
        await Session.Verifier(await tc2.PutAsync($"{Fiches}/{id}/conditions/BBR", new { codeTarifaire = "T2", assuranceCredit = 50000m }), HttpStatusCode.Forbidden, "assurance par le titulaire");
        await Session.Verifier(await tc2.PutAsync($"{Fiches}/{id}/conditions/APT", new { codeTarifaire = "T1" }), HttpStatusCode.Forbidden, "autre société");
        await dcom.PutOk($"{Fiches}/{id}/conditions/BBR", new { codeTarifaire = "T2", modePaiement = "Chèque", delaiPaiement = "60 jours", assuranceCredit = 50000m });
        var conditions = (await dcom.GetOk($"{Fiches}/{id}"))["conditions"]!.AsArray().Single(c => c!.Texte("entite") == "BBR")!;
        Assert.Equal(("T2", 50000m), (conditions.Texte("codeTarifaire"), conditions.Nombre("assuranceCredit")));

        // Archive : réservée au niveau « suppression » des prospects ; l'archivé sort de la liste courante.
        await Session.Verifier(await tc2.PostAsync($"{Fiches}/{id}/archive", new { archive = true }), HttpStatusCode.Forbidden, "archive par un technico-commercial");
        await dcom.PostOk($"{Fiches}/{id}/archive", new { archive = true });
        Assert.Empty(await ListeAsync(dcom, s));
        Assert.Single((await dcom.GetOk($"{Prospects}?q={s}&archives=true"))["items"]!.AsArray());
    }

    [FactIntegration]
    public async Task Les_prescripteurs_sont_des_partenaires_aux_coordonnees_masquees()
    {
        var (tc, _, _) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (dcom, _, _) = await PersonneAsync(Roles.DirecteurCommercial);
        var s = Preparation.Lettres(8);
        var tel = Telephone();
        var id = (await dcom.PostOk("/api/commercial/prescripteurs", new { type = "bet", nom = $"BET Structure {s}", ville = "Rabat", telephone = tel })).Id();

        var r = await tc.PostAsync("/api/commercial/prescripteurs", new { type = "bet", nom = $"bet structure {s}" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);

        var brut = await TexteAsync(tc, $"/api/commercial/prescripteurs?q={s}");
        Assert.DoesNotContain(tel, brut);
        var item = JsonNode.Parse(brut)!["items"]!.AsArray().Single(x => x!.Id() == id)!;
        Assert.Equal(("bet", "Rabat"), (item.Texte("type"), item.Texte("ville")));
        Assert.True(item["telephone"]!["masquee"]!.GetValue<bool>());
        var direction = (await dcom.GetOk($"/api/commercial/prescripteurs?q={s}"))["items"]!.AsArray().Single(x => x!.Id() == id)!;
        Assert.Equal(tel, direction["telephone"]!.Texte("valeur"));
        // Sans texte, les types prescripteurs sont proposés d'office.
        Assert.Contains((await dcom.GetOk("/api/commercial/prescripteurs?type=bet"))["items"]!.AsArray(), x => x!.Id() == id);
    }

    [FactIntegration]
    public async Task Le_portefeuille_clients_du_technico_commercial_se_limite_a_ses_fiches_clientes()
    {
        var (tc, _, _) = await PersonneAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var (dcom, _, _) = await PersonneAsync(Roles.DirecteurCommercial);
        var s = Preparation.Lettres(8);
        var client = await PartenaireAsync($"Portefeuille {s}");
        var autre = await PartenaireAsync($"Portefeuille autre {s}");
        await tc.PostOk($"{Fiches}/partenaire/{client}");

        var siens = (await tc.GetOk($"/api/commercial/clients?q={s}"))["items"]!.AsArray();
        Assert.Equal(client, Assert.Single(siens)!["partenaireId"]!.GetValue<Guid>());
        var tous = (await dcom.GetOk($"/api/commercial/clients?q={s}"))["items"]!.AsArray();
        Assert.Equal(2, tous.Count);
        Assert.Null(tous.Single(x => x!["partenaireId"]!.GetValue<Guid>() == autre)!["ficheId"]);
        Assert.NotEmpty(tous.Single(x => x!["partenaireId"]!.GetValue<Guid>() == client)!["titulaires"]!.AsArray());
    }
}
