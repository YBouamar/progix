using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>Corrections de la recette du 2026-12-13 (suite) : AN-04, AN-05, AN-08, AN-09, page Interventions et reprise du stock.</summary>
public class RecetteCorrectionsSuiteTests(BaseDeTest bd) : TestIntegration(bd)
{
    private Task<JsonNode> PayerAsync(Guid projet, Guid dalle, decimal montant) =>
        Dir.PostOk($"/api/projets/{projet}/paiements", new
        {
            datePaiement = Preparation.Aujourdhui, mode = "virement", reference = $"VIR-{Preparation.Lettres()}", banque = (string?)null, echeanceEffet = (DateOnly?)null,
            motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId = dalle, montant } },
        });

    /// <summary>AN-04 : le reste à payer de la fiche 360° vaut commandé moins avoirs moins encaissé, trop-perçu d'une dalle déduit, comme sur la fiche projet.</summary>
    [FactIntegration]
    public async Task AN04_le_reste_a_payer_du_client_deduit_le_trop_percu_d_une_dalle()
    {
        var (p, client, dalles) = await Prep.ProjetLivrableAsync("APT", dalles: 2);
        var pid = p.Id();
        var situationDalles = (await Dir.GetOk($"/api/projets/{pid}/paiements"))["dalles"]!.AsArray();
        var du0 = situationDalles.First(d => d!["dalleId"]!.GetValue<Guid>() == dalles[0])!.Nombre("du");

        // Dalle 1 payée en entier, dalle 2 en partie ; puis un avoir partiel sur la facture de la dalle 1 la met en trop-perçu.
        await PayerAsync(pid, dalles[0], du0);
        await PayerAsync(pid, dalles[1], 1000m);
        var bl = await Prep.BonLivraisonAsync(pid, [dalles[0]]);
        var r = await Prep.CreerFactureAsync(Dir, pid, [bl.Id()]);
        await Session.Verifier(r, HttpStatusCode.OK, "facture de la dalle 1");
        var facture = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        await Dir.PostOk($"/api/factures/{facture.Id()}/avoirs", new { total = false, montantHT = 500m, dateAvoir = Preparation.Aujourdhui, motif = "Geste commercial" });

        var paiements = await Dir.GetOk($"/api/projets/{pid}/paiements");
        var trop = paiements["dalles"]!.AsArray().Sum(d => d!.Nombre("tropPercu"));
        Assert.True(trop > 0, "La dalle 1 doit être en trop-perçu après l'avoir.");
        var resteProjet = paiements["totaux"]!.Nombre("reste");
        var situation = await Dir.GetOk($"/api/factures/situation?projetId={pid}");

        var i = (await Dir.GetOk($"/api/clients/{client}/synthese"))["indicateurs"]!;
        Assert.Equal(situation.Nombre("resteDu"), i.Nombre("resteAPayer"));
        Assert.Equal(resteProjet, i.Nombre("resteAPayer"));
        var restesPositifs = paiements["dalles"]!.AsArray().Sum(d => Math.Max(0, d!.Nombre("reste")));
        Assert.Equal(restesPositifs - trop, i.Nombre("resteAPayer"));
    }

    /// <summary>AN-05 : un partenaire non client (bureau d'études) n'a pas de situation financière.</summary>
    [FactIntegration]
    public async Task AN05_un_partenaire_non_client_n_a_pas_de_situation_financiere()
    {
        var nom = $"BET {Preparation.Lettres()}";
        var bet = (await Dir.PostOk("/api/partenaires", new
        {
            type = "bet", nature = "autre", raisonSociale = nom, nom, adresse = "Rue 1", ville = "Rabat", contacts = Array.Empty<object>(),
        })).Id();
        var r = await Dir.GetAsync($"/api/clients/{bet}/synthese");
        await Session.Verifier(r, HttpStatusCode.Conflict, "fiche 360° d'un bureau d'études");
        Assert.Contains("n'est pas un client", await Session.Message(r));

        // Un client final garde sa fiche, même sans projet.
        await Dir.GetOk($"/api/clients/{await Prep.ClientAsync()}/synthese");
    }

    /// <summary>AN-09 : la réponse de création d'une facture donne le même statut et le même réglé que sa lecture.</summary>
    [FactIntegration]
    public async Task AN09_la_creation_d_une_facture_renvoie_les_paiements_deja_imputes()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("BBR");
        var pid = p.Id();
        await PayerAsync(pid, dalles[0], 5000m);
        var bl = await Prep.BonLivraisonAsync(pid, dalles);
        var r = await Prep.CreerFactureAsync(Dir, pid, [bl.Id()]);
        await Session.Verifier(r, HttpStatusCode.OK, "création de la facture");
        var creee = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        var lue = await Dir.GetOk($"/api/factures/{creee.Id()}");

        Assert.Equal(5000m, creee.Nombre("regle"));
        Assert.Equal("partielle", creee.Texte("statut"));
        Assert.Equal(lue.Nombre("regle"), creee.Nombre("regle"));
        Assert.Equal(lue.Texte("statut"), creee.Texte("statut"));
        Assert.Equal(lue.Nombre("reste"), creee.Nombre("reste"));
        Assert.Equal(lue["encaissements"]!.AsArray().Count, creee["encaissements"]!.AsArray().Count);
    }

    /// <summary>AN-08 : un accessoire retiré ou désactivé du paramétrage désactive son article de stock ; réactivé, l'article revient.</summary>
    [FactIntegration]
    public async Task AN08_retirer_un_accessoire_desactive_son_article_de_stock()
    {
        object Ligne(JsonNode a) => new { id = a.Id(), libelle = a.Texte("libelle"), actif = a["actif"]!.GetValue<bool>(), unite = a["unite"]?.GetValue<string>() };
        var existants = (await Dir.GetOk("/api/parametres/accessoires"))["accessoires"]!.AsArray().Select(a => a!).ToList();
        var libelle = $"Accessoire recette {Preparation.Lettres()}";
        var apres = (await Dir.PutOk("/api/parametres/accessoires", new
        {
            accessoires = existants.Select(Ligne).Append(new { id = (Guid?)null, libelle, actif = true, unite = "u" }).ToList(),
        }))["accessoires"]!.AsArray().Select(a => a!).ToList();
        var nouveau = apres.First(a => a.Texte("libelle") == libelle);

        async Task<bool> ActifAsync() =>
            (await Dir.GetOk($"/api/negoce/articles?recherche={Uri.EscapeDataString(libelle)}")).AsArray().Single()!["actif"]!.GetValue<bool>();
        Assert.True(await ActifAsync());

        // Désactivé puis réactivé dans le paramétrage : l'article suit.
        object Liste(bool actif) => new
        {
            accessoires = existants.Select(Ligne).Append(new { id = (Guid?)nouveau.Id(), libelle, actif, unite = "u" }).ToList(),
        };
        await Dir.PutOk("/api/parametres/accessoires", Liste(false));
        Assert.False(await ActifAsync());
        await Dir.PutOk("/api/parametres/accessoires", Liste(true));
        Assert.True(await ActifAsync());

        // Retiré de la liste : l'article est désactivé.
        await Dir.PutOk("/api/parametres/accessoires", new { accessoires = existants.Select(Ligne).ToList() });
        Assert.False(await ActifAsync());
    }

    /// <summary>Décision du 2026-12-13 : filtres de la page Interventions (période, technicien, projet) et accès du responsable des chantiers.</summary>
    [FactIntegration]
    public async Task Interventions_filtres_et_acces_du_responsable_des_chantiers()
    {
        await Prep.ActiviteSansDocumentsAsync("inspection");
        var client = await Prep.ClientAsync();
        var jour = Preparation.Aujourdhui;

        async Task<(Guid Projet, Guid Zone1, Guid Zone2)> ServiceAsync()
        {
            var p = (await Prep.ProjetAsync(client, "BBR", activite: "inspection")).Id();
            var z1 = await Prep.DalleAsync(p, 100, "Zone 1");
            var z2 = await Prep.DalleAsync(p, 100, "Zone 2");
            await Prep.DevisValideAsync(p, prixLibre: 10000, forfait: true);
            await Dir.PutOk($"/api/projets/{p}/suivi-activite/zones/{z1}/date", new { date = jour.AddDays(5) });
            await Dir.PutOk($"/api/projets/{p}/suivi-activite/zones/{z2}/date", new { date = jour.AddDays(40) });
            return (p, z1, z2);
        }
        var a = await ServiceAsync();
        var b = await ServiceAsync();

        // Un technicien affecté au seul projet A.
        var nom = Preparation.Lettres(8);
        var technicien = (await Dir.PostOk("/api/users", new { prenom = "Tech", nom, email = $"{nom}@progix.example", role = Roles.Technicien, password = BaseDeTest.MotDePasse })).Id();
        await Dir.PostOk($"/api/projets/{a.Projet}/equipe", new { fonction = "technicien", userId = technicien });

        static List<Guid> Zones(JsonNode n) => n.AsArray().Select(z => z!["dalleId"]!.GetValue<Guid>()).ToList();

        // Le responsable des chantiers ouvre la page par défaut, sans le droit Projets.
        var rc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableChantier));
        var toutes = Zones(await rc.GetOk("/api/interventions"));
        Assert.Contains(a.Zone1, toutes);
        Assert.Contains(b.Zone2, toutes);
        await Session.Verifier(await rc.GetAsync("/api/projets?pageSize=5"), HttpStatusCode.Forbidden, "liste des projets par le responsable des chantiers");

        // Période sur la date prévue (bornes comprises).
        var periode = Zones(await rc.GetOk($"/api/interventions?du={jour:yyyy-MM-dd}&au={jour.AddDays(10):yyyy-MM-dd}"));
        Assert.Contains(a.Zone1, periode);
        Assert.Contains(b.Zone1, periode);
        Assert.DoesNotContain(a.Zone2, periode);
        Assert.DoesNotContain(b.Zone2, periode);
        var bornes = Zones(await rc.GetOk($"/api/interventions?du={jour.AddDays(40):yyyy-MM-dd}&au={jour.AddDays(40):yyyy-MM-dd}"));
        Assert.Contains(a.Zone2, bornes);
        Assert.DoesNotContain(a.Zone1, bornes);

        // Technicien : seulement les zones des projets où il est affecté.
        var parTechnicien = Zones(await rc.GetOk($"/api/interventions?technicienId={technicien}"));
        Assert.Equal(new[] { a.Zone1, a.Zone2 }.Order(), parTechnicien.Order());

        // Projet.
        var parProjet = Zones(await rc.GetOk($"/api/interventions?projetId={b.Projet}"));
        Assert.Equal(new[] { b.Zone1, b.Zone2 }.Order(), parProjet.Order());

        // Valeurs des filtres : les deux projets et le technicien.
        var filtres = await rc.GetOk("/api/interventions/filtres");
        Assert.Contains(filtres["projets"]!.AsArray(), x => x!.Id() == a.Projet);
        Assert.Contains(filtres["projets"]!.AsArray(), x => x!.Id() == b.Projet);
        Assert.Contains(filtres["techniciens"]!.AsArray(), x => x!.Id() == technicien);

        // Une fonction sans les projets ni le droit Interventions n'y a pas accès, avec un message.
        var chef = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ChefChantier));
        var refus = await chef.GetAsync("/api/interventions");
        await Session.Verifier(refus, HttpStatusCode.Forbidden, "interventions par un chef de chantier");
        Assert.Equal("Votre fonction n'a pas accès à la page Interventions.", await Session.Message(refus));
    }

    /// <summary>Décision du 2026-12-14 : une page par activité ; l'inspection (Technique) et le renforcement (Chantier) se lisent séparément.</summary>
    [FactIntegration]
    public async Task Les_interventions_se_filtrent_par_activite()
    {
        await Prep.ActiviteSansDocumentsAsync("inspection");
        await Prep.ActiviteSansDocumentsAsync("renforcement");
        var client = await Prep.ClientAsync();
        async Task<Guid> ZoneAsync(string activite)
        {
            var p = (await Prep.ProjetAsync(client, "BBR", activite: activite)).Id();
            var z = await Prep.DalleAsync(p, 100, "Zone 1");
            await Prep.DevisValideAsync(p, prixLibre: 10000, forfait: true);
            return z;
        }
        var inspection = await ZoneAsync("inspection");
        var renforcement = await ZoneAsync("renforcement");
        static List<Guid> Zones(JsonNode n) => n.AsArray().Select(z => z!["dalleId"]!.GetValue<Guid>()).ToList();

        var toutes = Zones(await Dir.GetOk("/api/interventions"));
        Assert.Contains(inspection, toutes);
        Assert.Contains(renforcement, toutes);
        var inspections = Zones(await Dir.GetOk("/api/interventions?activite=inspection"));
        Assert.Contains(inspection, inspections);
        Assert.DoesNotContain(renforcement, inspections);
        var renforcements = Zones(await Dir.GetOk("/api/interventions?activite=renforcement"));
        Assert.Contains(renforcement, renforcements);
        Assert.DoesNotContain(inspection, renforcements);
        // Une activité qui n'est pas une prestation ne donne aucune intervention.
        Assert.Empty(Zones(await Dir.GetOk("/api/interventions?activite=post_tension")));
        // Les zones à poser du chantier se filtrent aussi : aucune zone de service n'y figure sous une autre activité.
        Assert.DoesNotContain(Zones(await Dir.GetOk("/api/chantier/zones?activite=dalles_alveolees")), z => z == inspection || z == renforcement);
    }

    /// <summary>La reprise de l'ancien stock concerne les deux sociétés : refusée à un compte limité à une société, avec un message.</summary>
    [FactIntegration]
    public async Task La_reprise_du_stock_est_refusee_a_un_compte_limite_a_une_societe()
    {
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Directeur, "BBR"));
        var r = await limite.PostAsync("/api/logistique/reprise-stock", new { couts = new Dictionary<string, decimal>() });
        await Session.Verifier(r, HttpStatusCode.Forbidden, "reprise du stock par un compte limité à BECOMAR");
        Assert.Equal(RefusEntite.MessageDeuxSocietes("La reprise de l'ancien stock", "BBR"), await Session.Message(r));
    }
}
