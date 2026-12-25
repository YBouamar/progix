using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Réception du coffrage par le responsable logistique (décidé le 2026-12-25), depuis le menu Logistique ou le suivi du projet.</summary>
public class ReceptionCoffrageTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Receptions = "/api/logistique/receptions";

    private async Task<Session> CompteAsync(string fonction) => await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction));

    /// <summary>Projet au devis validé, avec une dalle (bloc A, 1er étage) dont les plans sont validés par le bureau de contrôle.</summary>
    private async Task<(Guid Projet, Guid Dalle)> CoffrageAsync(int etapesFaites = 2)
    {
        var pid = (await Prep.ProjetAsync(await Prep.ClientAsync(), "APT")).Id();
        var did = await Prep.DalleAsync(pid);
        await Prep.DevisValideAsync(pid);
        await Bd.FixerEtapesAsync(pid, etapesFaites);
        return (pid, did);
    }

    private static async Task<JsonNode?> LigneAsync(Session s, Guid dalle) =>
        (await s.GetOk(Receptions))["dalles"]!.AsArray().FirstOrDefault(x => x!["dalleId"]!.GetValue<Guid>() == dalle);

    private static async Task<int> ChiffreAsync(Session s) => (await s.GetOk("/api/a-traiter"))["logistique"]?.GetValue<int>() ?? 0;

    private static async Task<JsonNode?> AvisAsync(Session s, Guid dalle, int etape) => (await s.GetOk("/api/notifications/etapes"))["items"]!.AsArray()
        .FirstOrDefault(x => x!["dalleId"]?.GetValue<Guid>() == dalle && x["etape"]?.GetValue<int>() == etape);

    private static Task<HttpResponseMessage> DeposerAsync(Session s, Guid dalle, string? categorie) =>
        s.PostAsync("/api/fichiers/envois", new { contexte = "photo_etape", cibleId = dalle, nom = "photo.jpg", taille = 10, contentType = "image/jpeg", categorie });

    [FactIntegration]
    public async Task Reception_du_debut_a_la_fin_photo_exigee_trace_et_commande_a_creer()
    {
        var log = await CompteAsync(Roles.ResponsableLogistique);
        var avant = await ChiffreAsync(log);
        var (pid, did) = await CoffrageAsync();

        // La dalle attend sa réception : liste, chiffre du menu, avis.
        var ligne = (await LigneAsync(log, did))!;
        Assert.Equal("A · 1er étage", ligne.Texte("emplacement"));
        Assert.Equal(pid, ligne["projetId"]!.GetValue<Guid>());
        Assert.False(string.IsNullOrEmpty(ligne.Texte("projet")));
        Assert.True((await log.GetOk(Receptions))["peutReceptionner"]!.GetValue<bool>());
        Assert.Equal(avant + 1, await ChiffreAsync(log));
        var avis = (await AvisAsync(log, did, 3))!;
        Assert.Equal("a_tour", avis.Texte("genre"));
        Assert.Equal($"/logistique?reception={did}", avis.Texte("lien"));
        Assert.StartsWith("1er étage · A · Projet ", avis.Texte("titre"));
        Assert.EndsWith("-01A", avis.Texte("titre"));

        // Photo exigée, comme pour le chantier.
        var sans = await log.PostAsync($"{Receptions}/{did}", new { remarque = "" });
        Assert.Equal((HttpStatusCode.Conflict, "Ajoutez au moins une photo avant de valider cette étape."), (sans.StatusCode, await Session.Message(sans)));
        await Bd.FichierAsync("photo_etape", did, "3", "coffrage.jpg");
        await log.PostOk($"{Receptions}/{did}", new { remarque = "  Coffrage conforme  " });

        // Trace du nom, de la date et de la remarque ; la dalle passe à la commande usine.
        var etape = (await log.GetOk($"/api/projets/{pid}/dalles/{did}/etapes"))["etapes"]!.AsArray()[2]!;
        Assert.Equal(("terminee", "Coffrage conforme"), (etape.Texte("etat"), etape.Texte("remarque")));
        Assert.Equal((await log.GetOk("/api/auth/me")).Texte("fullName"), etape.Texte("faitPar"));
        Assert.NotNull(etape["faitLe"]);
        // Comme pour le chantier, seule la direction rouvre l'étape.
        Assert.False(etape["peutDeverrouiller"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Forbidden, (await log.PostAsync($"/api/projets/{pid}/dalles/{did}/etapes/3/deverrouiller", new { motif = "Erreur" })).StatusCode);
        Assert.Null(await LigneAsync(log, did));
        Assert.Equal(avant + 1, await ChiffreAsync(log)); // La commande usine est maintenant à créer.
        Assert.Equal(HttpStatusCode.Conflict, (await log.PostAsync($"{Receptions}/{did}", new { remarque = "" })).StatusCode);

        // Rouverte par le directeur, elle lui revient, avec son avis.
        await Dir.PostOk($"/api/projets/{pid}/dalles/{did}/etapes/3/deverrouiller", new { motif = "Photo floue" });
        Assert.NotNull(await LigneAsync(log, did));
        Assert.Contains("rouverte", (await AvisAsync(log, did, 3))!.Texte("texte"));
    }

    [FactIntegration]
    public async Task Le_suivi_du_projet_ouvre_la_meme_action_et_aucune_autre_etape_du_chantier()
    {
        var log = await CompteAsync(Roles.ResponsableLogistique);
        var (pid, did) = await CoffrageAsync();
        var suivi = $"/api/projets/{pid}/dalles/{did}/etapes";
        async Task<List<int>> Realisables() => (await log.GetOk(suivi))["etapes"]!.AsArray().Where(e => e!["peutRealiser"]!.GetValue<bool>()).Select(e => e!["numero"]!.GetValue<int>()).ToList();
        async Task<bool> Depot(string? categorie) => (await log.GetOk($"/api/fichiers?contexte=photo_etape&cibleId={did}{(categorie is null ? "" : $"&categorie={categorie}")}"))["peutDeposer"]!.GetValue<bool>();

        Assert.Equal([3], await Realisables());
        Assert.True(await Depot("3"));
        Assert.False(await Depot(null));
        Assert.Equal(HttpStatusCode.Conflict, (await DeposerAsync(log, did, null)).StatusCode);
        await Bd.FichierAsync("photo_etape", did, "3", "coffrage.jpg");
        await log.PostOk($"{suivi}/3/realiser", new { remarque = "" });

        // Étapes de chantier suivantes : ni réalisation, ni photo.
        foreach (var n in new[] { 5, 6, 7 })
        {
            await Bd.FixerEtapesAsync(pid, n - 1);
            Assert.Empty(await Realisables());
            Assert.False(await Depot(n.ToString()));
            var photo = await DeposerAsync(log, did, n.ToString());
            Assert.Equal((HttpStatusCode.Conflict, "Votre fonction ne réalise pas cette étape : ses photos ne se modifient pas."), (photo.StatusCode, await Session.Message(photo)));
            Assert.Equal(HttpStatusCode.Forbidden, (await log.PostAsync($"{suivi}/{n}/realiser", new { remarque = "" })).StatusCode);
        }
        // Le chantier garde les siennes.
        var chantier = await CompteAsync(Roles.ResponsableChantier);
        Assert.True((await chantier.GetOk($"/api/fichiers?contexte=photo_etape&cibleId={did}&categorie=7"))["peutDeposer"]!.GetValue<bool>());
    }

    [FactIntegration]
    public async Task Prealables_etape_2_projet_bloque_et_projet_supprime()
    {
        var log = await CompteAsync(Roles.ResponsableLogistique);
        var (pid, did) = await CoffrageAsync(1);
        await Bd.FichierAsync("photo_etape", did, "3", "coffrage.jpg");
        Assert.Null(await LigneAsync(log, did));
        Assert.Equal(HttpStatusCode.Conflict, (await log.PostAsync($"{Receptions}/{did}", new { remarque = "" })).StatusCode);

        await Bd.FixerEtapesAsync(pid, 2);
        await Bd.SqlAsync("UPDATE projets.projets SET \"Bloque\" = true WHERE \"Id\" = @id", pid);
        Assert.Null(await LigneAsync(log, did));
        var bloque = await log.PostAsync($"{Receptions}/{did}", new { remarque = "" });
        Assert.Equal((HttpStatusCode.Conflict, "Projet bloqué : les étapes de chantier sont suspendues."), (bloque.StatusCode, await Session.Message(bloque)));

        await Bd.SqlAsync("UPDATE projets.projets SET \"Bloque\" = false, \"Supprime\" = true WHERE \"Id\" = @id", pid);
        Assert.Null(await LigneAsync(log, did));
        Assert.Equal(HttpStatusCode.Conflict, (await log.PostAsync($"{Receptions}/{did}", new { remarque = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await log.PostAsync($"{Receptions}/{Guid.NewGuid()}", new { remarque = "" })).StatusCode);
    }

    [FactIntegration]
    public async Task Le_gestionnaire_de_stock_n_est_pas_concerne_la_direction_garde_tout()
    {
        var (_, did) = await CoffrageAsync();
        await Bd.FichierAsync("photo_etape", did, "3", "coffrage.jpg");
        var stock = await CompteAsync(Roles.GestionnaireStock);
        var vue = await stock.GetOk(Receptions);
        Assert.False(vue["voit"]!.GetValue<bool>());
        Assert.False(vue["peutReceptionner"]!.GetValue<bool>());
        Assert.Empty(vue["dalles"]!.AsArray());
        Assert.Null(await AvisAsync(stock, did, 3));
        Assert.Equal(HttpStatusCode.Forbidden, (await stock.PostAsync($"{Receptions}/{did}", new { remarque = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DeposerAsync(stock, did, "3")).StatusCode);

        var chef = await CompteAsync(Roles.ChefProjet);
        Assert.NotNull(await LigneAsync(Dir, did));
        Assert.NotNull(await LigneAsync(chef, did));
        Assert.Null(await AvisAsync(chef, did, 3)); // Prévenu des seules validations, comme avant.
        await chef.PostOk($"{Receptions}/{did}", new { remarque = "" });
    }

    [FactIntegration]
    public async Task Une_fonction_creee_sur_le_responsable_logistique_en_profite_selon_ses_niveaux()
    {
        var (_, did) = await CoffrageAsync();
        await Bd.FichierAsync("photo_etape", did, "3", "coffrage.jpg");
        async Task<Session> Fonction(int logistique)
        {
            var code = (await Dir.PostOk("/api/fonctions", new { label = $"Magasin {Preparation.Lettres()}", copieDe = Roles.ResponsableLogistique })).Texte("code");
            var niveaux = Droits.Origine(Roles.ResponsableLogistique).Niveaux.ToDictionary(x => x.Key, x => x.Value);
            niveaux.Remove(Droits.Projets);
            niveaux[Droits.Logistique] = logistique;
            await Dir.PutOk($"/api/fonctions/{code}", new { label = $"Magasin {code[^6..]}", accesComplet = false, qualites = Array.Empty<string>(), seulementAffectations = false, pageArrivee = (string?)null, niveaux });
            return await CompteAsync(code);
        }
        // Lecture seule : la liste, sans l'action.
        var lecteur = await Fonction(1);
        Assert.NotNull(await LigneAsync(lecteur, did));
        Assert.False((await lecteur.GetOk(Receptions))["peutReceptionner"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Forbidden, (await lecteur.PostAsync($"{Receptions}/{did}", new { remarque = "" })).StatusCode);
        // Écriture sur la logistique, sans le menu Projets : la réception se fait depuis la page Logistique.
        var magasin = await Fonction(2);
        Assert.NotNull(await AvisAsync(magasin, did, 3));
        await magasin.PostOk($"{Receptions}/{did}", new { remarque = "" });
    }

    [FactIntegration]
    public async Task Un_compte_limite_a_une_societe_ne_receptionne_que_ses_coffrages()
    {
        var (pid, did) = await CoffrageAsync();
        await Bd.FichierAsync("photo_etape", did, "3", "coffrage.jpg");
        var bbr = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableLogistique, "BBR"));
        var avant = await ChiffreAsync(bbr);
        Assert.Null(await LigneAsync(bbr, did));
        Assert.Null(await AvisAsync(bbr, did, 3));
        Assert.Equal(HttpStatusCode.NotFound, (await bbr.PostAsync($"{Receptions}/{did}", new { remarque = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bbr.PostAsync($"/api/projets/{pid}/dalles/{did}/etapes/3/realiser", new { remarque = "" })).StatusCode);
        await CoffrageAsync();
        Assert.Equal(avant, await ChiffreAsync(bbr));

        var apt = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableLogistique, "APT"));
        Assert.NotNull(await LigneAsync(apt, did));
        await apt.PostOk($"{Receptions}/{did}", new { remarque = "" });
    }

    [FactIntegration]
    public async Task La_zone_d_une_autre_activite_n_a_pas_de_coffrage_a_receptionner()
    {
        var log = await CompteAsync(Roles.ResponsableLogistique);
        var (pid, did) = await CoffrageAsync();
        Assert.NotNull(await LigneAsync(log, did));
        var avant = await ChiffreAsync(log);
        await Bd.SqlAsync("UPDATE projets.projets SET \"Activite\" = 'autre' WHERE \"Id\" = @id", pid);
        Assert.Null(await LigneAsync(log, did));
        Assert.Equal(avant - 1, await ChiffreAsync(log));
        Assert.Equal(HttpStatusCode.NotFound, (await log.PostAsync($"{Receptions}/{did}", new { remarque = "" })).StatusCode);
    }

    [FactIntegration]
    public async Task Les_listes_donnent_l_emplacement_de_la_dalle()
    {
        var (pid, did) = await CoffrageAsync();
        const string attendu = "A · 1er étage";
        var code = (await Dir.GetOk($"/api/projets/{pid}")).Texte("code");
        JsonNode Ligne(JsonNode vue, string liste) => vue[liste]!.AsArray().First(x => x!["dalleId"]!.GetValue<Guid>() == did)!;
        foreach (var chemin in new[] { "/api/etudes", "/api/execution", "/api/chantier" })
            Assert.Equal(attendu, Ligne(await Dir.GetOk($"{chemin}?q={code}"), "items").Texte("emplacement"));
        await Bd.FixerEtapesAsync(pid, 3);
        Assert.Equal(attendu, Ligne(await Dir.GetOk("/api/logistique/commandes"), "commandes").Texte("emplacement"));
        Assert.Equal(attendu, (await Dir.GetOk($"/api/projets/{pid}/dalles/{did}/etapes"))["dalle"]!.Texte("emplacement"));
    }

    [FactIntegration]
    public async Task Les_paiements_et_la_facture_donnent_l_emplacement_de_leurs_dalles()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT");
        var hors = await Prep.DalleAsync(p.Id());
        await Dir.PostOk($"/api/projets/{p.Id()}/paiements", new { datePaiement = Preparation.Aujourdhui, mode = "virement", reference = "VIR-1", banque = (string?)null, motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId = dalles[0], montant = 1000m } } });
        var vue = await Dir.GetOk($"/api/projets/{p.Id()}/paiements");
        Assert.Equal("A · 1er étage", vue["paiements"]![0]!["dalles"]![0]!.Texte("emplacement"));
        Assert.EndsWith("-02A", Assert.Single(vue["horsDevis"]!.AsArray())!.GetValue<string>());
        Assert.Equal("A · 1er étage", Assert.Single(vue["horsDevisDalles"]!.AsArray())!.Texte("emplacement"));
        var bon = await Prep.BonLivraisonAsync(p.Id(), dalles);
        var facture = JsonNode.Parse(await (await Prep.CreerFactureAsync(Dir, p.Id(), [bon.Id()])).Content.ReadAsStringAsync())!;
        Assert.Equal("A · 1er étage", (await Dir.GetOk($"/api/factures/{facture.Id()}"))["encaissements"]![0]!["dalles"]![0]!.Texte("emplacement"));
    }
}
