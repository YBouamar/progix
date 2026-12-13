using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Endpoints;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Paramètres commerciaux (lot 16) : régions, équipe, listes, services des réclamations, concurrents et délais, réglés par le directeur commercial.</summary>
public class CommercialParametresTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Racine = "/api/commercial/parametres";

    private async Task<Session> DirecteurCommercialAsync() => await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.DirecteurCommercial));

    private static JsonNode Trouver(JsonNode tableau, string cle, string valeur) => tableau.AsArray().First(x => x![cle]!.GetValue<string>() == valeur)!;

    [FactIntegration]
    public async Task Le_directeur_commercial_regle_tout_sans_le_droit_parametrage()
    {
        var dc = await DirecteurCommercialAsync();
        var moi = await dc.GetOk("/api/auth/me");
        Assert.True(moi["fonctionnalites"]![Droits.ComParametres]!.GetValue<int>() >= Droits.Modification);
        Assert.False(moi["fonctionnalites"]!.AsObject().TryGetPropertyValue(Droits.Parametrage, out var p) && p!.GetValue<int>() > 0);

        var vue = await dc.GetOk(Racine);
        Assert.True(vue["modifiable"]!.GetValue<bool>());
        Assert.Equal(5, vue["listes"]!.AsObject().Count);
        Assert.Equal(6, vue["services"]!.AsArray().Count);
        Assert.Equal(24, vue["delais"]!["heuresH24"]!.GetValue<int>());
        Assert.Equal(120, vue["delais"]!["heuresPlus48h"]!.GetValue<int>());
        Assert.NotEmpty(vue["fonctions"]!.AsArray());

        var nom = "Région " + Preparation.Lettres(6);
        var region = await dc.PostOk(Racine + "/regions", new { nom });
        Assert.Equal(nom, region.Texte("nom"));
    }

    [FactIntegration]
    public async Task Un_technico_commercial_ne_regle_rien_mais_lit_les_referentiels()
    {
        var tc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial, Entites.Bbr));
        await Session.Verifier(await tc.GetAsync(Racine), HttpStatusCode.Forbidden, "vue des paramètres par un technico-commercial");
        await Session.Verifier(await tc.PostAsync(Racine + "/regions", new { nom = "Interdite" }), HttpStatusCode.Forbidden, "création de région par un technico-commercial");
        await Session.Verifier(await tc.PutAsync(Racine + "/delais", new { heuresH24 = 24, heuresH48 = 48, heuresPlus48h = 120, joursVerification = 7, joursActions = 7, moisConservationAvis = 6 }),
            HttpStatusCode.Forbidden, "délais par un technico-commercial");

        // Les listes se lisent quel que soit le niveau (formulaires des autres écrans).
        var ref_ = await tc.GetOk(Racine + "/referentiels");
        Assert.Contains(ref_["listes"]!["source"]!.AsArray(), v => v!.Texte("code") == "salon");
        Assert.Contains(ref_["services"]!.AsArray(), s => s!.Texte("code") == "qualite");
    }

    [FactIntegration]
    public async Task Une_region_se_cree_se_renomme_se_reordonne_et_ne_double_pas_un_nom()
    {
        var dc = await DirecteurCommercialAsync();
        var a = "Nord " + Preparation.Lettres(5);
        var b = "Sud " + Preparation.Lettres(5);
        var ra = await dc.PostOk(Racine + "/regions", new { nom = a });
        var rb = await dc.PostOk(Racine + "/regions", new { nom = b });
        Assert.True(rb["ordre"]!.GetValue<int>() > ra["ordre"]!.GetValue<int>());

        // Même nom, casse différente : refusé.
        var doublon = await dc.PostAsync(Racine + "/regions", new { nom = a.ToUpperInvariant() });
        await Session.Verifier(doublon, HttpStatusCode.Conflict, "région en double");
        await Session.Verifier(await dc.PostAsync(Racine + "/regions", new { nom = "  " }), HttpStatusCode.BadRequest, "région sans nom");

        await dc.PutOk($"{Racine}/regions/{ra.Id()}", new { nom = a + " bis", actif = false });
        await dc.PutOk(Racine + "/regions/ordre", new { ids = new[] { rb.Id(), ra.Id() } });
        var regions = (await dc.GetOk(Racine))["regions"]!.AsArray();
        var posA = regions.ToList().FindIndex(r => r!.Id() == ra.Id());
        var posB = regions.ToList().FindIndex(r => r!.Id() == rb.Id());
        Assert.True(posB < posA);
        Assert.False(regions[posA]!["actif"]!.GetValue<bool>());
        Assert.Equal(a + " bis", regions[posA]!.Texte("nom"));

        // Libre : se supprime.
        Assert.Equal(HttpStatusCode.NoContent, (await dc.Client.DeleteAsync($"{Racine}/regions/{rb.Id()}")).StatusCode);
    }

    [FactIntegration]
    public async Task L_equipe_ne_prend_que_des_personnes_commerciales_et_une_region_utilisee_ne_se_supprime_pas()
    {
        var dc = await DirecteurCommercialAsync();
        var region = await dc.PostOk(Racine + "/regions", new { nom = "Centre " + Preparation.Lettres(5) });

        var loginTc = await Prep.UtilisateurAsync(Roles.TechnicoCommercial, Entites.Bbr);
        var tc = await Bd.ConnecterAsync(loginTc);
        var tcId = Guid.Parse((await tc.GetOk("/api/auth/me")).Texte("id"));

        var vue = await dc.GetOk(Racine);
        Assert.Contains(vue["equipe"]!["disponibles"]!.AsArray(), d => d!.Id() == tcId);

        var membre = await dc.PutOk($"{Racine}/equipe/{tcId}", new { regionId = region.Id(), initiales = "ab", dansStatistiques = false });
        Assert.Equal("AB", membre.Texte("initiales"));
        Assert.False(membre["dansStatistiques"]!.GetValue<bool>());
        Assert.Equal(region.Id(), Guid.Parse(membre.Texte("regionId")));

        vue = await dc.GetOk(Racine);
        Assert.DoesNotContain(vue["equipe"]!["disponibles"]!.AsArray(), d => d!.Id() == tcId);
        Assert.Contains(vue["equipe"]!["membres"]!.AsArray(), m => m!.Texte("userId") == tcId.ToString());

        // Initiales : trois lettres au plus. Région inconnue : refusée.
        await Session.Verifier(await dc.PutAsync($"{Racine}/equipe/{tcId}", new { regionId = region.Id(), initiales = "ABCD", dansStatistiques = true }), HttpStatusCode.BadRequest, "initiales trop longues");
        await Session.Verifier(await dc.PutAsync($"{Racine}/equipe/{tcId}", new { regionId = Guid.NewGuid(), initiales = "AB", dansStatistiques = true }), HttpStatusCode.BadRequest, "région inconnue");

        // Un ingénieur n'a pas de fonction commerciale : il ne rejoint pas l'équipe.
        var ingenieur = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur));
        var ingId = Guid.Parse((await ingenieur.GetOk("/api/auth/me")).Texte("id"));
        await Session.Verifier(await dc.PutAsync($"{Racine}/equipe/{ingId}", new { initiales = "ZZ", dansStatistiques = true }), HttpStatusCode.Conflict, "ingénieur dans l'équipe commerciale");

        // La région est portée par un membre : désactivation possible, suppression refusée.
        var refus = await dc.Client.DeleteAsync($"{Racine}/regions/{region.Id()}");
        await Session.Verifier(refus, HttpStatusCode.Conflict, "suppression d'une région utilisée");
        Assert.Contains("désactivez", await Session.Message(refus));

        // Retirer le membre libère la région.
        Assert.Equal(HttpStatusCode.NoContent, (await dc.Client.DeleteAsync($"{Racine}/equipe/{tcId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await dc.Client.DeleteAsync($"{Racine}/regions/{region.Id()}")).StatusCode);
    }

    [FactIntegration]
    public async Task Une_liste_garde_son_code_une_valeur_utilisee_se_desactive_sans_se_supprimer()
    {
        var dc = await DirecteurCommercialAsync();
        var libelle = "Réseau d'amis " + Preparation.Lettres(4);
        var valeur = await dc.PostOk(Racine + "/listes/source", new { libelle });
        var code = valeur.Texte("code");
        Assert.StartsWith("reseau_d_amis_", code);

        await Session.Verifier(await dc.PostAsync(Racine + "/listes/source", new { libelle = libelle.ToUpperInvariant() }), HttpStatusCode.Conflict, "libellé en double");
        await Session.Verifier(await dc.PostAsync(Racine + "/listes/inconnue", new { libelle = "x" }), HttpStatusCode.NotFound, "liste inconnue");

        // Le renommage ne touche pas au code.
        await dc.PutOk($"{Racine}/listes/source/{valeur.Id()}", new { libelle = libelle + " renommé", actif = true });
        var source = (await dc.GetOk(Racine))["listes"]!["source"]!;
        Assert.Equal(libelle + " renommé", Trouver(source, "code", code).Texte("libelle"));

        // Une fiche l'utilise : suppression refusée, désactivation acceptée.
        using (var scope = Bd.Api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
            db.Fiches.Add(new FicheCommerciale { RaisonSociale = "Prospect " + Preparation.Lettres(6), CleDoublon = Preparation.Lettres(12), Source = code });
            await db.SaveChangesAsync();
        }
        var refus = await dc.Client.DeleteAsync($"{Racine}/listes/source/{valeur.Id()}");
        await Session.Verifier(refus, HttpStatusCode.Conflict, "suppression d'une source utilisée");
        await dc.PutOk($"{Racine}/listes/source/{valeur.Id()}", new { libelle, actif = false });
        source = (await dc.GetOk(Racine))["listes"]!["source"]!;
        var v = Trouver(source, "code", code);
        Assert.False(v["actif"]!.GetValue<bool>());
        Assert.Equal(1, v["usages"]!.GetValue<int>());

        // Une valeur libre se supprime.
        var libre = await dc.PostOk(Racine + "/listes/segment", new { libelle = "Segment " + Preparation.Lettres(5) });
        Assert.Equal(HttpStatusCode.NoContent, (await dc.Client.DeleteAsync($"{Racine}/listes/segment/{libre.Id()}")).StatusCode);
    }

    [FactIntegration]
    public async Task Une_liste_garde_au_moins_une_valeur_active_et_le_produit_porte_son_activite()
    {
        var dc = await DirecteurCommercialAsync();
        var produit = await dc.PostOk(Racine + "/listes/produit", new { libelle = "Dalle spéciale " + Preparation.Lettres(4), activite = "post_tension" });
        Assert.Equal("post_tension", produit.Texte("activite"));

        // L'activité et la catégorie se vérifient par les contrats de lecture des projets et du négoce.
        var vue = await dc.GetOk(Racine);
        Assert.Contains(vue["activites"]!.AsArray(), x => x!.Texte("code") == "post_tension");
        var categorie = vue["categories"]!.AsArray()[0]!.Id();
        var inconnue = await dc.PostAsync(Racine + "/listes/produit", new { libelle = "Produit inconnu " + Preparation.Lettres(4), activite = "activite_inexistante" });
        await Session.Verifier(inconnue, HttpStatusCode.BadRequest, "activité inconnue");
        await Session.Verifier(await dc.PostAsync(Racine + "/listes/produit", new { libelle = "Produit sans catégorie " + Preparation.Lettres(4), categorieArticleId = Guid.NewGuid() }),
            HttpStatusCode.BadRequest, "catégorie inconnue");
        await dc.PutOk($"{Racine}/listes/produit/{produit.Id()}", new { libelle = produit.Texte("libelle"), activite = "post_tension", categorieArticleId = categorie });

        // Désactiver toutes les valeurs d'une liste est refusé à la dernière : on le vérifie sur la liste des motifs de perte.
        var motifs = (await dc.GetOk(Racine))["listes"]!["motif_perte"]!.AsArray().ToList();
        for (var i = 0; i < motifs.Count - 1; i++)
            await dc.PutOk($"{Racine}/listes/motif_perte/{motifs[i]!.Id()}", new { libelle = motifs[i]!.Texte("libelle"), actif = false });
        var derniere = motifs[^1]!;
        var refus = await dc.PutAsync($"{Racine}/listes/motif_perte/{derniere.Id()}", new { libelle = derniere.Texte("libelle"), actif = false });
        await Session.Verifier(refus, HttpStatusCode.Conflict, "dernière valeur active");
        // On remet les valeurs en service pour les autres tests.
        foreach (var m in motifs.Take(motifs.Count - 1).Select(x => x!))
            await dc.PutOk($"{Racine}/listes/motif_perte/{m.Id()}", new { libelle = m.Texte("libelle"), actif = true });
    }

    [FactIntegration]
    public async Task Un_service_se_rattache_a_des_fonctions_existantes_et_un_service_utilise_ne_se_supprime_pas()
    {
        var dc = await DirecteurCommercialAsync();
        var libelle = "Achats " + Preparation.Lettres(5);

        await Session.Verifier(await dc.PostAsync(Racine + "/services", new { libelle, fonctions = Array.Empty<string>() }), HttpStatusCode.BadRequest, "service sans fonction");
        await Session.Verifier(await dc.PostAsync(Racine + "/services", new { libelle, fonctions = new[] { "fonction_inexistante" } }), HttpStatusCode.BadRequest, "fonction inconnue");

        var service = await dc.PostOk(Racine + "/services", new { libelle, fonctions = new[] { Roles.ResponsableAchats, Roles.ResponsableAchats } });
        Assert.Equal([Roles.ResponsableAchats], service["fonctions"]!.AsArray().Select(f => f!.GetValue<string>()).ToArray());
        await Session.Verifier(await dc.PostAsync(Racine + "/services", new { libelle = libelle.ToLowerInvariant(), fonctions = new[] { Roles.Magasinier } }), HttpStatusCode.Conflict, "service en double");

        await dc.PutOk($"{Racine}/services/{service.Id()}", new { libelle, actif = true, fonctions = new[] { Roles.ResponsableAchats, Roles.Magasinier } });
        var services = (await dc.GetOk(Racine))["services"]!;
        Assert.Equal(2, Trouver(services, "code", service.Texte("code"))["fonctions"]!.AsArray().Count);
        await Session.Verifier(await dc.PutAsync($"{Racine}/services/{service.Id()}", new { libelle, actif = true, fonctions = Array.Empty<string>() }), HttpStatusCode.BadRequest, "retrait de toutes les fonctions");

        // Un service qui porte une réclamation se désactive, il ne se supprime pas.
        using (var scope = Bd.Api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
            var fiche = new FicheCommerciale { RaisonSociale = "Client " + Preparation.Lettres(6), CleDoublon = Preparation.Lettres(12) };
            db.Fiches.Add(fiche);
            db.Reclamations.Add(new Reclamation
            {
                Numero = "RCL-" + Preparation.Lettres(5), Entite = Entites.Bbr, DateReception = Preparation.Aujourdhui, FicheId = fiche.Id, Description = "Test",
                Support = SupportsReclamation.Mail, Origine = OriginesReclamation.Decideur, Etape = EtapesReclamation.Traitement,
                EnregistreeParId = Guid.NewGuid(), EnregistreeParNom = "Test", ServiceCode = service.Texte("code"),
            });
            await db.SaveChangesAsync();
        }
        await Session.Verifier(await dc.Client.DeleteAsync($"{Racine}/services/{service.Id()}"), HttpStatusCode.Conflict, "suppression d'un service utilisé");
        await dc.PutOk($"{Racine}/services/{service.Id()}", new { libelle, actif = false, fonctions = new[] { Roles.ResponsableAchats } });
    }

    [FactIntegration]
    public async Task Les_concurrents_ne_se_doublent_pas_et_se_gerent()
    {
        var dc = await DirecteurCommercialAsync();
        var nom = "Béton " + Preparation.Lettres(6);
        var c = await dc.PostOk(Racine + "/concurrents", new { nom, ville = "Casablanca" });
        Assert.Equal("Casablanca", c.Texte("ville"));
        await Session.Verifier(await dc.PostAsync(Racine + "/concurrents", new { nom = nom.ToUpperInvariant() }), HttpStatusCode.Conflict, "concurrent en double");
        await Session.Verifier(await dc.PostAsync(Racine + "/concurrents", new { nom = "" }), HttpStatusCode.BadRequest, "concurrent sans nom");

        await dc.PutOk($"{Racine}/concurrents/{c.Id()}", new { nom = nom + " SA", ville = "Settat" });
        var liste = (await dc.GetOk(Racine))["concurrents"]!;
        Assert.Equal("Settat", Trouver(liste, "nom", nom + " SA").Texte("ville"));
        Assert.Equal(HttpStatusCode.NoContent, (await dc.Client.DeleteAsync($"{Racine}/concurrents/{c.Id()}")).StatusCode);
    }

    [FactIntegration]
    public async Task Les_delais_se_reglent_dans_des_bornes_et_se_relisent()
    {
        var dc = await DirecteurCommercialAsync();
        var corps = new { heuresH24 = 24, heuresH48 = 48, heuresPlus48h = 144, joursVerification = 10, joursActions = 5, moisConservationAvis = 12 };
        var rendu = await dc.PutOk(Racine + "/delais", corps);
        Assert.Equal(144, rendu["heuresPlus48h"]!.GetValue<int>());

        var vue = await dc.GetOk(Racine);
        Assert.Equal(10, vue["delais"]!["joursVerification"]!.GetValue<int>());
        Assert.Equal(12, vue["delais"]!["moisConservationAvis"]!.GetValue<int>());

        // Le délai se lit dans les mêmes clés que les tâches du module.
        using (var scope = Bd.Api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
            Assert.Equal("144", db.Parametres.Single(p => p.Cle == ClesParametre.HeuresPlus48h).Valeur);
        }

        await Session.Verifier(await dc.PutAsync(Racine + "/delais", new { heuresH24 = 0, heuresH48 = 48, heuresPlus48h = 144, joursVerification = 10, joursActions = 5, moisConservationAvis = 12 }),
            HttpStatusCode.BadRequest, "délai nul");
        await Session.Verifier(await dc.PutAsync(Racine + "/delais", new { heuresH24 = 24, heuresH48 = 48, heuresPlus48h = 144, joursVerification = 10, joursActions = 5 }),
            HttpStatusCode.BadRequest, "délai manquant");

        // Retour aux valeurs de départ.
        await dc.PutOk(Racine + "/delais", new { heuresH24 = 24, heuresH48 = 48, heuresPlus48h = 120, joursVerification = 7, joursActions = 7, moisConservationAvis = 6 });
    }

    [Fact]
    public void Le_code_d_une_valeur_est_sans_accent_ni_ponctuation_et_unique()
    {
        Assert.Equal("reseau_d_amis", ParametresEndpoints.CodeUnique("Réseau d'amis", []));
        Assert.Equal("salon_2", ParametresEndpoints.CodeUnique("Salon", ["salon"]));
        Assert.Equal("salon_3", ParametresEndpoints.CodeUnique("SALON !", ["salon", "salon_2"]));
        Assert.Equal("valeur", ParametresEndpoints.CodeUnique("???", []));
    }
}
