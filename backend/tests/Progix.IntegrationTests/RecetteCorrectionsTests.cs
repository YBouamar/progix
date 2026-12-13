using System.Net;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Corrections de la recette du 2026-12-13 : AN-01, AN-02, AN-07 et AN-10.</summary>
public class RecetteCorrectionsTests(BaseDeTest bd) : TestIntegration(bd)
{
    /// <summary>AN-01 : un compte limité à BECOMAR ne voit aucun projet APT dans les devis à créer, les filtres, le compteur ni les écrans techniques.</summary>
    [FactIntegration]
    public async Task AN01_un_compte_limite_a_BBR_ne_voit_pas_les_projets_APT_hors_des_listes_filtrees()
    {
        var client = await Prep.ClientAsync();
        // Projet APT sans devis (devis à créer) et projet APT au devis validé (filtres de la liste des devis).
        var sansDevis = await Prep.ProjetAsync(client, "APT");
        await Prep.DalleAsync(sansDevis.Id());
        var avecDevis = await Prep.ProjetAsync(client, "APT");
        await Prep.DalleAsync(avecDevis.Id());
        await Prep.DevisValideAsync(avecDevis.Id());
        var bbr = await Prep.ProjetAsync(client, "BBR");
        await Prep.DalleAsync(bbr.Id());
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefProjet, "BBR"));

        // Devis à créer : jamais de projet APT, même en demandant l'autre société.
        foreach (var chemin in new[] { "/api/devis/a-creer", "/api/devis/a-creer?entite=APT" })
        {
            var items = (await limite.GetOk(chemin))["items"]!.AsArray();
            Assert.All(items, x => Assert.Equal("BBR", x!.Texte("entite")));
            Assert.DoesNotContain(items, x => x!["projetId"]!.GetValue<Guid>() == sansDevis.Id());
        }
        Assert.Contains((await limite.GetOk("/api/devis/a-creer"))["items"]!.AsArray(), x => x!["projetId"]!.GetValue<Guid>() == bbr.Id());
        Assert.Contains((await Dir.GetOk("/api/devis/a-creer"))["items"]!.AsArray(), x => x!["projetId"]!.GetValue<Guid>() == sansDevis.Id());

        // Filtres de la liste des devis : aucun projet APT proposé.
        Assert.DoesNotContain((await limite.GetOk("/api/devis/filtres"))["projets"]!.AsArray(), p => p!.Id() == avecDevis.Id());
        Assert.Contains((await Dir.GetOk("/api/devis/filtres"))["projets"]!.AsArray(), p => p!.Id() == avecDevis.Id());

        // Compteur du menu : le projet APT sans devis ne compte que pour qui voit APT.
        var nbLimite = (await limite.GetOk("/api/devis/a-traiter"))["nb"]!.GetValue<int>();
        var nbDirecteur = (await Dir.GetOk("/api/devis/a-traiter"))["nb"]!.GetValue<int>();
        Assert.True(nbDirecteur > nbLimite, $"Le directeur compte {nbDirecteur}, le compte limité {nbLimite} : le projet APT ne doit pas compter pour lui.");

        // Écrans techniques filtrés par le code du projet : vide pour le compte limité, le projet pour le directeur.
        var code = sansDevis.Texte("code");
        foreach (var chemin in new[] { $"/api/etudes?q={code}", $"/api/execution?q={code}" })
        {
            Assert.DoesNotContain(sansDevis.Id().ToString(), (await limite.GetOk(chemin)).ToJsonString());
            Assert.Contains(sansDevis.Id().ToString(), (await Dir.GetOk(chemin)).ToJsonString());
        }
        Assert.DoesNotContain(sansDevis.Id().ToString(), (await limite.GetOk("/api/tableau-de-bord/mes-projets")).ToJsonString());

        // AN-03 : la fiche d'un projet APT est refusée avec un message prêt à afficher.
        var fiche = await limite.GetAsync($"/api/projets/{sansDevis.Id()}");
        await Session.Verifier(fiche, HttpStatusCode.Forbidden, "fiche d'un projet APT");
        Assert.Equal(RefusEntite.MessageProjet("APT", "BBR"), await Session.Message(fiche));
    }

    /// <summary>AN-02 : le responsable des ventes directes cherche un client existant par la recherche en lecture seule, sans le droit « Clients et partenaires ».</summary>
    [FactIntegration]
    public async Task AN02_les_ventes_directes_lisent_les_clients_sans_pouvoir_en_creer()
    {
        var nom = $"Client ventes {Preparation.Lettres()} SARL";
        var client = await Prep.ClientAsync(nom);
        var ventes = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableVentesDirectes));

        var trouves = (await ventes.GetOk($"/api/clients/recherche?q={Uri.EscapeDataString(nom)}"))["items"]!.AsArray();
        Assert.Contains(trouves, c => c!.Id() == client && c!.Texte("nom") == nom);

        // Le droit complet reste fermé : ni la liste des partenaires, ni la création d'un client.
        await Session.Verifier(await ventes.GetAsync("/api/partenaires?pageSize=5"), HttpStatusCode.Forbidden, "liste des partenaires");
        var creation = await ventes.PostAsync("/api/partenaires", new { type = "client_final", nature = "morale", raisonSociale = "Interdit SARL" });
        await Session.Verifier(creation, HttpStatusCode.Forbidden, "création d'un client par les ventes directes");
        Assert.False(string.IsNullOrWhiteSpace(await Session.Message(creation)));

        // Une fonction sans vente ni client n'y a pas accès.
        var dessinateur = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Dessinateur));
        var refus = await dessinateur.GetAsync("/api/clients/recherche?q=a");
        await Session.Verifier(refus, HttpStatusCode.Forbidden, "recherche de clients par un dessinateur");
        Assert.Equal("Votre fonction ne permet pas de rechercher des clients.", await Session.Message(refus));

        // Le responsable des achats lit et crée ses fournisseurs.
        var achats = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAchats));
        await achats.PostOk("/api/negoce/fournisseurs", new { nom = $"Fournisseur {Preparation.Lettres()}", telephone = "0522000000" });
        await Session.Verifier(await achats.GetAsync("/api/negoce/fournisseurs"), HttpStatusCode.OK, "liste des fournisseurs");
    }

    /// <summary>AN-07 : un refus d'un point d'accès sans message propre (Forbid) porte quand même un message en français.</summary>
    [FactIntegration]
    public async Task AN07_un_refus_sans_message_propre_porte_le_message_par_defaut()
    {
        var projet = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var admin = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAdministratif));
        var refus = await admin.PostAsync($"/api/projets/{projet.Id()}/equipe", new { fonction = "ingenieur", userId = Guid.NewGuid() });
        await Session.Verifier(refus, HttpStatusCode.Forbidden, "affectation d'un ingénieur sans le droit");
        Assert.Equal(ControleDroits.RefusParDefaut, await Session.Message(refus));

        // Les refus qui ont leur propre message le gardent (contrôle des droits par chemin).
        var dessinateur = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Dessinateur));
        var parChemin = await dessinateur.GetAsync("/api/factures");
        await Session.Verifier(parChemin, HttpStatusCode.Forbidden, "liste des factures par un dessinateur");
        Assert.StartsWith("Votre fonction n'a pas accès à", await Session.Message(parChemin));
    }

    /// <summary>AN-10 : sans le droit sur les prix de vente, un article avec des prix de vente est refusé avec un message, sans prix il passe.</summary>
    [FactIntegration]
    public async Task AN10_un_prix_de_vente_sans_le_droit_est_refuse_avec_un_message()
    {
        var achats = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableAchats));
        var categorie = (await Dir.GetOk("/api/negoce/categories")).AsArray()[0]!.Id();
        var unite = (await Dir.GetOk("/api/negoce/unites")).AsArray()[0]!.Id();
        object Article(decimal? prixApt, decimal? prixBbr) => new
        {
            code = $"R-{Preparation.Lettres(5).ToUpperInvariant()}", designation = $"Article recette {Preparation.Lettres()}", categorieId = categorie, uniteId = unite,
            prixVente = (decimal?)null, origine = "achete", coutMoyen = (decimal?)null, seuilAlerte = 0m,
            entites = new[]
            {
                new { entite = "APT", seuilAlerte = 0m, coutMoyen = (decimal?)null, prixVente = prixApt },
                new { entite = "BBR", seuilAlerte = 0m, coutMoyen = (decimal?)null, prixVente = prixBbr },
            },
        };

        var refus = await achats.PostAsync("/api/negoce/articles", Article(100m, 90m));
        await Session.Verifier(refus, HttpStatusCode.Forbidden, "article avec prix de vente sans le droit");
        Assert.Contains("prix de vente", await Session.Message(refus));

        // Sans prix de vente : créé, prix à fixer ; une modification qui ne touche pas aux prix passe aussi.
        var cree = await achats.PostOk("/api/negoce/articles", Article(null, null));
        await Session.Verifier(await achats.PutAsync($"/api/negoce/articles/{cree.Id()}", Article(null, null)), HttpStatusCode.OK, "modification sans prix");
        await Session.Verifier(await achats.PutAsync($"/api/negoce/articles/{cree.Id()}", Article(0m, 0m)), HttpStatusCode.OK, "prix inchangés (à fixer)");
        var modif = await achats.PutAsync($"/api/negoce/articles/{cree.Id()}", Article(50m, null));
        await Session.Verifier(modif, HttpStatusCode.Forbidden, "modification d'un prix de vente sans le droit");

        // Le directeur fixe les prix sans refus.
        await Session.Verifier(await Dir.PutAsync($"/api/negoce/articles/{cree.Id()}", Article(100m, 90m)), HttpStatusCode.OK, "prix fixés par le directeur");
    }
}
