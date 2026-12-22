using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Décision de Yassine du 2026-12-14 : « pour les commerciaux le plus important c'est qu'ils ne peuvent voir que les projets qui les concernent
/// et uniquement en mode consultation ». Un technico-commercial dont la fonction ouvre les projets (ici réglée à la main jusqu'à la modification,
/// pour vérifier que le réglage ne l'emporte pas) ne voit que ses projets (commercial du projet, ou client de son portefeuille chez la société du
/// projet), dans la liste, la fiche, le chantier et les fichiers, et toute écriture lui est refusée avec un message.
/// </summary>
public class CommercialProjetsConsultationTests(BaseDeTest bd) : TestIntegration(bd)
{
    private async Task<string> FonctionCommercialeAvecProjetsAsync()
    {
        var code = (await Dir.PostOk("/api/fonctions", new { label = $"Commercial terrain {Preparation.Lettres()}", copieDe = Roles.TechnicoCommercial })).Texte("code");
        var niveaux = new Dictionary<string, int>(Droits.Origine(Roles.TechnicoCommercial).Niveaux)
        {
            [Droits.Projets] = Droits.Modification, [Droits.Dalles] = Droits.Suppression, [Droits.EquipeProjet] = Droits.Modification,
            [Droits.Chantier] = Droits.Modification, [Droits.Etape(3)] = Droits.Autorise,
        };
        await Dir.PutOk($"/api/fonctions/{code}", new
        {
            label = $"Commercial terrain {code[^6..]}", accesComplet = false, qualites = new[] { Droits.QualiteCommercial }, seulementAffectations = true,
            pageArrivee = (string?)null, niveaux,
        });
        return code;
    }

    private async Task<Guid> ProjetAsync(Guid clientId, string activite, Guid? commercialId = null) =>
        (await Dir.PostOk("/api/projets", new
        {
            libelle = $"Projet {Preparation.Lettres()}", clientId, entite = Entites.Bbr, typeConstruction = "immeuble", activite, description = (string?)null,
            adresse = "Lot 12", ville = "Casablanca", dateCreation = Preparation.Aujourdhui, commercialId,
        })).Id();

    private static List<Guid> Ids(JsonNode n, string cle) => n.AsArray().Select(x => x![cle]!.GetValue<Guid>()).ToList();

    [FactIntegration]
    public async Task Un_commercial_ne_voit_que_ses_projets_et_ne_peut_rien_y_modifier()
    {
        await Prep.ActiviteSansDocumentsAsync("renforcement");
        var tc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(await FonctionCommercialeAvecProjetsAsync(), Entites.Bbr));
        var moi = (await tc.GetOk("/api/auth/me")).Id();

        // Projet dont il est le commercial ; projet d'un client de son portefeuille ; projet d'un autre client.
        var sien = await ProjetAsync(await Prep.ClientAsync(), "post_tension", moi);
        var clientPortefeuille = await Prep.ClientAsync();
        await tc.PostOk($"/api/commercial/fiches/partenaire/{clientPortefeuille}");
        var portefeuille = await ProjetAsync(clientPortefeuille, "renforcement");
        var autre = await ProjetAsync(await Prep.ClientAsync(), "renforcement");
        var zonePortefeuille = await Prep.DalleAsync(portefeuille, 100, "Zone 1");
        await Prep.DevisValideAsync(portefeuille, prixLibre: 10000, forfait: true);
        var zoneAutre = await Prep.DalleAsync(autre, 100, "Zone 1");
        var alveolees = await ProjetAsync(await Prep.ClientAsync(), "dalles_alveolees");
        var zoneAlveolee = await Prep.DalleAsync(alveolees, 100, "Zone 1");
        var alveoleesSiennes = await ProjetAsync(clientPortefeuille, "dalles_alveolees");
        var zoneAlveoleeSienne = await Prep.DalleAsync(alveoleesSiennes, 100, "Zone 1");

        // Ses droits sur les projets sont ramenés à la consultation, quel que soit le réglage de sa fonction.
        var me = await tc.GetOk("/api/auth/me");
        Assert.Equal(Droits.Consultation, me["fonctionnalites"]![Droits.Projets]!.GetValue<int>());
        Assert.Equal(Droits.Aucun, me["fonctionnalites"]![Droits.Etape(3)]!.GetValue<int>());

        // Liste des projets : les siens seulement.
        var liste = Ids((await tc.GetOk("/api/projets?pageSize=100"))["items"]!, "id");
        Assert.Contains(sien, liste);
        Assert.Contains(portefeuille, liste);
        Assert.DoesNotContain(autre, liste);
        Assert.DoesNotContain(alveolees, liste);

        // Fiche : la sienne s'ouvre, celle d'un autre projet est refusée avec un message, sous-ressources comprises.
        await tc.GetOk($"/api/projets/{sien}");
        await tc.GetOk($"/api/projets/{portefeuille}/suivi-activite");
        foreach (var chemin in new[] { $"/api/projets/{autre}", $"/api/projets/{autre}/dalles", $"/api/projets/{autre}/suivi-activite", $"/api/projets/{autre}/equipe" })
        {
            var refus = await tc.GetAsync(chemin);
            await Session.Verifier(refus, HttpStatusCode.Forbidden, $"GET {chemin} par un commercial non concerné");
            Assert.Equal(ControleDroits.RefusProjetCommercial, await Session.Message(refus));
        }

        // Chantier, page par activité : interventions et zones à poser des seuls projets qui le concernent, sans pose possible.
        var interventions = Ids(await tc.GetOk("/api/interventions?activite=renforcement"), "dalleId");
        Assert.Contains(zonePortefeuille, interventions);
        Assert.DoesNotContain(zoneAutre, interventions);
        Assert.DoesNotContain((await tc.GetOk("/api/interventions/filtres?activite=renforcement"))["projets"]!.AsArray(), p => p!.Id() == autre);
        await Session.Verifier(await tc.GetAsync($"/api/interventions?projetId={autre}"), HttpStatusCode.Forbidden, "interventions d'un projet non concerné");
        var zones = (await tc.GetOk("/api/chantier/zones?activite=dalles_alveolees")).AsArray();
        Assert.Contains(zones, z => z!["dalleId"]!.GetValue<Guid>() == zoneAlveoleeSienne);
        Assert.DoesNotContain(zones, z => z!["dalleId"]!.GetValue<Guid>() == zoneAlveolee);
        Assert.All(zones, z => Assert.False(z!["pose"]!["peutPoser"]!.GetValue<bool>()));

        // Fichiers : ceux de ses projets se lisent sans dépôt possible ; ceux d'un autre projet sont refusés.
        Assert.False((await tc.GetOk($"/api/fichiers?contexte=projet&cibleId={sien}"))["peutDeposer"]!.GetValue<bool>());
        Assert.False((await tc.GetOk($"/api/fichiers?contexte=dalle&cibleId={zonePortefeuille}"))["peutDeposer"]!.GetValue<bool>());
        var lectureAutre = await tc.GetAsync($"/api/fichiers?contexte=projet&cibleId={autre}");
        await Session.Verifier(lectureAutre, HttpStatusCode.Forbidden, "fichiers d'un projet non concerné");
        Assert.Equal(ControleDroits.RefusProjetCommercial, await Session.Message(lectureAutre));

        // Écritures : toutes refusées avec le message du commercial, même sur ses projets.
        var suivi = await Dir.GetOk($"/api/projets/{portefeuille}/suivi-activite");
        var etapeZone = suivi["zones"]!.AsArray()[0]!["etapes"]!.AsArray().First(e => e!["courante"]!.GetValue<bool>())!["etapeZoneId"]!.GetValue<Guid>();
        var ecritures = new (string Quoi, Func<Task<HttpResponseMessage>> Requete)[]
        {
            ("remarque", () => tc.PostAsync($"/api/projets/{sien}/remarques", new { texte = "Bonjour" })),
            ("ajout d'une dalle", () => tc.PostAsync($"/api/projets/{sien}/dalles", new { bloc = "B", immeuble = (string?)null, niveau = 2, detail = (string?)null, surface = 50 })),
            ("affectation à l'équipe", () => tc.PostAsync($"/api/projets/{portefeuille}/equipe", new { fonction = "technicien", userId = moi })),
            ("étape d'une zone", () => tc.PostAsync($"/api/projets/{portefeuille}/suivi-activite/{etapeZone}/faire", new { remarque = (string?)null })),
            ("date prévue d'une zone", () => tc.PutAsync($"/api/projets/{portefeuille}/suivi-activite/zones/{zonePortefeuille}/date", new { date = Preparation.Aujourdhui })),
            ("pose d'une zone", () => tc.PostAsync($"/api/chantier/zones/{zoneAlveoleeSienne}/poser", new { remarque = (string?)null })),
            ("dépôt d'un fichier", () => tc.PostAsync("/api/fichiers/envois", new { contexte = "projet", cibleId = sien, nom = "plan.pdf", taille = 10, contentType = "application/pdf" })),
            ("dépôt sur une zone", () => tc.PostAsync("/api/fichiers/envois", new { contexte = "etape_zone", cibleId = etapeZone, nom = "pv.pdf", taille = 10, contentType = "application/pdf" })),
        };
        foreach (var (quoi, requete) in ecritures)
        {
            var r = await requete();
            await Session.Verifier(r, HttpStatusCode.Forbidden, $"{quoi} par un commercial");
            Assert.Equal(ControleDroits.RefusEcritureCommercial, await Session.Message(r));
        }
        // Rien n'a changé.
        Assert.Empty((await Dir.GetOk($"/api/projets/{sien}/dalles"))["dalles"]!.AsArray());

        // Son activité commerciale reste ouverte.
        Assert.Contains((await tc.GetOk("/api/commercial/clients"))["items"]!.AsArray(), c => c!["partenaireId"]!.GetValue<Guid>() == clientPortefeuille);
    }

    [FactIntegration]
    public async Task Un_commercial_lit_la_messagerie_de_ses_projets_sans_y_ecrire()
    {
        var tc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(await FonctionCommercialeAvecProjetsAsync(), Entites.Bbr));
        var sien = await ProjetAsync(await Prep.ClientAsync(), "post_tension", (await tc.GetOk("/api/auth/me")).Id());
        var autre = await ProjetAsync(await Prep.ClientAsync(), "post_tension");
        var dalle = await Prep.DalleAsync(sien);
        foreach (var id in new[] { sien, autre }) await Dir.PostOk($"/api/projets/{id}/remarques", new { texte = "Bonjour" });

        await Session.Verifier(await tc.GetAsync($"/api/messagerie/{autre}"), HttpStatusCode.Forbidden, "messagerie d'un projet qui ne le concerne pas");
        await Session.Verifier(await tc.PostAsync($"/api/messagerie/{autre}/lu"), HttpStatusCode.Forbidden, "lecture d'un projet qui ne le concerne pas");
        // Ouvrir le fil le marque lu : ce n'est pas écrire dans le projet.
        Assert.Equal(1, (await tc.GetOk($"/api/messagerie/{sien}"))["nonLus"]!.GetValue<int>());
        Assert.Equal(0, (await tc.PostOk($"/api/messagerie/{sien}/lu"))["nonLus"]!.GetValue<int>());
        await Session.Verifier(await tc.PostAsync($"/api/projets/{sien}/remarques", new { texte = "x" }), HttpStatusCode.Forbidden, "message d'un commercial");
        await Session.Verifier(await tc.PostAsync($"/api/projets/{sien}/dalles/{dalle}/remarques", new { niveau = "execution", texte = "x" }), HttpStatusCode.Forbidden, "remarque de dalle d'un commercial");
    }
}
