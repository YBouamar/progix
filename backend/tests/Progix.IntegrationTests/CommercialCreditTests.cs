using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Crédit client (lot 7) : ouverture de compte (manager commercial, ressources, comptabilité client) et demande de plafond (avis du directeur
/// commercial, décision de la direction), par société, avec les comptes de test. La comptabilité client agit sans modifier les fiches.
/// </summary>
public class CommercialCreditTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Ouvertures = "/api/commercial/ouvertures";
    private const string Plafonds = "/api/commercial/plafonds";
    private const string Fiches = "/api/commercial/fiches";

    private static readonly Random Hasard = new();
    private static string Chiffres(int n) => new(Enumerable.Range(0, n).Select(_ => (char)('0' + Hasard.Next(10))).ToArray());

    private sealed record Equipe(Session Tc, Session Manager, Session Ressources, Session Compta, Session Dc);

    private async Task<Equipe> EquipeAsync(string? entite = null)
    {
        async Task<Session> Se(string fonction) => await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        return new(await Se(Roles.TechnicoCommercial), await Se(Roles.ManagerCommercial), await Se(Roles.ResponsableAdministratif), await Se(Roles.ComptabiliteClient), await Se(Roles.DirecteurCommercial));
    }

    /// <summary>Prospect saisi par le technico-commercial (il en devient le titulaire), avec ou sans RC et IF.</summary>
    private static async Task<Guid> ProspectAsync(Session tc, bool identifie = true) =>
        (await tc.PostOk("/api/commercial/prospects", new
        {
            raisonSociale = $"Prospect {Preparation.Lettres()} SARL", source = "terrain", ville = "Casablanca", ice = identifie ? Chiffres(15) : null,
            rc = identifie ? Chiffres(6) : null, identifiantFiscal = identifie ? Chiffres(8) : null, produitsInteret = new[] { "post_tension" },
        })).Id();

    private static async Task<bool> AAvisAsync(Session s, string debut) =>
        (await s.GetOk("/api/notifications/commercial"))["items"]!.AsArray().Any(a => a!.Texte("titre").StartsWith(debut, StringComparison.Ordinal));

    private static async Task<JsonNode> SocieteAsync(Session s, Guid ficheId, string entite = "BBR") =>
        (await s.GetOk($"/api/commercial/credit/fiches/{ficheId}"))["societes"]!.AsArray().First(x => x!.Texte("entite") == entite)!;

    [FactIntegration]
    public async Task L_ouverture_de_compte_se_joue_de_bout_en_bout_et_la_comptabilite_ecrit_sans_modifier_les_fiches()
    {
        var e = await EquipeAsync();
        var fiche = await ProspectAsync(e.Tc);

        // La comptabilité client n'a que la consultation des fiches : elle n'a donc pas le droit d'en modifier.
        var compta = await e.Compta.GetOk("/api/auth/me");
        Assert.Equal(Droits.Consultation, compta["fonctionnalites"]!["com_tiers"]!.GetValue<int>());

        // Demande : le prospect est rattaché à un partenaire créé, la demande attend le manager.
        var demande = await e.Tc.PostOk(Ouvertures, new { ficheId = fiche, entite = "BBR", commentaire = "Gros chantier à Berrechid" });
        var id = demande.Id();
        Assert.Equal("validation_manager", demande.Texte("etape"));
        Assert.NotNull((await e.Tc.GetOk($"{Fiches}/{fiche}"))["fiche"]!["partenaireId"]);
        Assert.True(await AAvisAsync(e.Manager, "Ouverture de compte à valider"));
        Assert.True(await AAvisAsync(e.Dc, "Ouverture de compte à valider"));
        // La base est partagée entre les tests : la pastille compte au moins cette demande, et la liste la nomme.
        Assert.True((await e.Manager.GetOk("/api/commercial/a-traiter"))["cValidations"]!.GetValue<int>() >= 1);
        Assert.Contains((await e.Manager.GetOk("/api/commercial/validations"))["aTraiter"]!["ouvertures"]!.AsArray(), o => o!.Id() == id);
        Assert.DoesNotContain((await e.Ressources.GetOk("/api/commercial/validations"))["aTraiter"]!["ouvertures"]!.AsArray(), o => o!.Id() == id);

        // Une seule demande en cours par société.
        await Session.Verifier(await e.Tc.PostAsync(Ouvertures, new { ficheId = fiche, entite = "BBR" }), HttpStatusCode.Conflict, "deuxième demande chez la même société");

        // Chacun n'agit qu'à son étape.
        await Session.Verifier(await e.Tc.PostAsync($"{Ouvertures}/{id}/traiter", new { decision = "valider" }), HttpStatusCode.Forbidden, "validation par le technico-commercial");
        await Session.Verifier(await e.Ressources.PostAsync($"{Ouvertures}/{id}/traiter", new { decision = "valider" }), HttpStatusCode.Forbidden, "revue avant la validation du manager");
        await Session.Verifier(await e.Compta.PostAsync($"{Ouvertures}/{id}/traiter", new { decision = "valider", code = "X1" }), HttpStatusCode.Forbidden, "saisie avant les validations");
        Assert.True((await e.Manager.GetOk($"{Ouvertures}/{id}"))["ouverture"]!["droits"]!["peutTraiter"]!.GetValue<bool>());

        // Le manager valide ; les détenteurs du droit de revue sont prévenus.
        var v1 = await e.Manager.PostOk($"{Ouvertures}/{id}/traiter", new { decision = "valider", commentaire = "OK pour moi" });
        Assert.Equal("revue_ressources", v1.Texte("etape"));
        Assert.True(await AAvisAsync(e.Ressources, "Ouverture de compte à traiter"));
        var v2 = await e.Ressources.PostOk($"{Ouvertures}/{id}/traiter", new { decision = "valider" });
        Assert.Equal("saisie_comptabilite", v2.Texte("etape"));
        Assert.True(await AAvisAsync(e.Compta, "Ouverture de compte à traiter"));

        // La comptabilité client dépose au dossier d'ouverture et saisit le code, sans droit de modification sur la fiche.
        var chemin = $"/api/fichiers?contexte=commercial_fiche&cibleId={fiche}&categorie=ouverture_compte";
        Assert.True((await e.Compta.GetOk(chemin))["peutDeposer"]!.GetValue<bool>());
        Assert.False((await e.Compta.GetOk($"/api/fichiers?contexte=commercial_fiche&cibleId={fiche}&categorie=plafond"))["peutDeposer"]!.GetValue<bool>());
        await Session.Verifier(await e.Compta.PutAsync($"{Fiches}/{fiche}", new { raisonSociale = "Renommé" }), HttpStatusCode.Forbidden, "modification de la fiche par la comptabilité");
        await Session.Verifier(await e.Compta.PostAsync($"{Ouvertures}/{id}/traiter", new { decision = "valider", code = " " }), HttpStatusCode.Conflict, "code client vide");
        var fin = await e.Compta.PostOk($"{Ouvertures}/{id}/traiter", new { decision = "valider", code = "bbr-0042" });
        Assert.Equal("terminee", fin.Texte("etape"));

        // La fiche est cliente (D3), le code et la date d'ouverture sont chez la société, la chronologie et les avis le disent.
        var f = await e.Tc.GetOk($"{Fiches}/{fiche}");
        Assert.Equal("client", f["fiche"]!.Texte("statut"));
        var bbr = f["conditions"]!.AsArray().First(c => c!.Texte("entite") == "BBR")!;
        Assert.Equal("BBR-0042", bbr.Texte("codeClient"));
        Assert.NotNull(bbr["compteOuvertLe"]);
        Assert.Contains(f["chronologie"]!.AsArray(), t => t!.Texte("contenu").Contains("Compte client ouvert chez BECOMAR, code BBR-0042", StringComparison.Ordinal));
        Assert.True(await AAvisAsync(e.Tc, "Compte ouvert"));
        Assert.False((await e.Compta.GetOk(chemin))["peutDeposer"]!.GetValue<bool>());
        Assert.DoesNotContain((await e.Compta.GetOk("/api/commercial/validations"))["aTraiter"]!["ouvertures"]!.AsArray(), o => o!.Id() == id);

        // Le compte est ouvert chez BECOMAR : pas de nouvelle demande là.
        await Session.Verifier(await e.Tc.PostAsync(Ouvertures, new { ficheId = fiche, entite = "BBR" }), HttpStatusCode.Conflict, "demande sur un compte ouvert");
    }

    [FactIntegration]
    public async Task Un_refus_exige_un_motif_previent_le_demandeur_et_la_demande_se_refait_avec_un_code_unique()
    {
        var e = await EquipeAsync();
        var fiche = await ProspectAsync(e.Tc);
        var id = (await e.Tc.PostOk(Ouvertures, new { ficheId = fiche })).Id();

        await e.Manager.PostOk($"{Ouvertures}/{id}/traiter", new { decision = "valider" });
        await Session.Verifier(await e.Ressources.PostAsync($"{Ouvertures}/{id}/traiter", new { decision = "refuser" }), HttpStatusCode.Conflict, "refus sans motif");
        var refus = await e.Ressources.PostOk($"{Ouvertures}/{id}/traiter", new { decision = "refuser", commentaire = "Registre de commerce illisible" });
        Assert.Equal("refusee", refus.Texte("etape"));
        Assert.True(await AAvisAsync(e.Tc, "Ouverture de compte refusée"));
        Assert.Equal("Registre de commerce illisible", refus.Texte("commentaire"));
        await Session.Verifier(await e.Manager.PostAsync($"{Ouvertures}/{id}/traiter", new { decision = "valider" }), HttpStatusCode.Conflict, "traiter une demande refusée");

        // Refaite : même ligne, retour à la validation du manager, anciennes traces effacées.
        var refaite = await e.Tc.PostOk(Ouvertures, new { ficheId = fiche, commentaire = "RC corrigé" });
        Assert.Equal(id, refaite.Id());
        Assert.Equal("validation_manager", refaite.Texte("etape"));
        Assert.Null(refaite["validationLe"]);
        await e.Manager.PostOk($"{Ouvertures}/{id}/traiter", new { decision = "valider" });
        await e.Ressources.PostOk($"{Ouvertures}/{id}/traiter", new { decision = "valider" });
        await e.Compta.PostOk($"{Ouvertures}/{id}/traiter", new { decision = "valider", code = "CLI-7" });

        // Le code client est unique par société : un autre client ne le reprend pas.
        var autre = await ProspectAsync(e.Tc);
        var idAutre = (await e.Tc.PostOk(Ouvertures, new { ficheId = autre })).Id();
        await e.Manager.PostOk($"{Ouvertures}/{idAutre}/traiter", new { decision = "valider" });
        await e.Ressources.PostOk($"{Ouvertures}/{idAutre}/traiter", new { decision = "valider" });
        var doublon = await e.Compta.PostAsync($"{Ouvertures}/{idAutre}/traiter", new { decision = "valider", code = "cli-7" });
        await Session.Verifier(doublon, HttpStatusCode.Conflict, "code client déjà attribué");
        Assert.Contains("déjà attribué", await Session.Message(doublon));
        await e.Compta.PostOk($"{Ouvertures}/{idAutre}/traiter", new { decision = "valider", code = "CLI-8" });
    }

    [FactIntegration]
    public async Task La_demande_exige_le_registre_de_commerce_et_l_identifiant_fiscal_et_respecte_le_portefeuille()
    {
        var e = await EquipeAsync();
        var sansIdentite = await ProspectAsync(e.Tc, identifie: false);
        var refus = await e.Tc.PostAsync(Ouvertures, new { ficheId = sansIdentite });
        await Session.Verifier(refus, HttpStatusCode.Conflict, "demande sans RC ni IF");
        Assert.Contains("registre de commerce", await Session.Message(refus));
        Assert.Empty((await e.Tc.GetOk($"{Ouvertures}?ficheId={sansIdentite}"))["items"]!.AsArray());

        // Une fiche qui n'est pas dans le portefeuille du technico-commercial reste inexistante pour lui.
        var autreTc = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.TechnicoCommercial));
        var fiche = await ProspectAsync(e.Tc);
        await Session.Verifier(await autreTc.PostAsync(Ouvertures, new { ficheId = fiche }), HttpStatusCode.NotFound, "fiche d'un autre portefeuille");
        await Session.Verifier(await autreTc.PostAsync(Plafonds, new { ficheId = fiche, montantDemande = 1000 }), HttpStatusCode.NotFound, "plafond d'un autre portefeuille");
        // Comptabilité et ressources ne demandent pas : elles n'écrivent pas sur les fiches.
        await Session.Verifier(await e.Compta.PostAsync(Ouvertures, new { ficheId = fiche }), HttpStatusCode.Forbidden, "demande par la comptabilité");

        // Le technico-commercial titulaire demande ; la direction commerciale voit la société et la synthèse de la fiche.
        var synthese = await SocieteAsync(e.Tc, fiche);
        Assert.True(synthese["droits"]!["peutDemanderOuverture"]!.GetValue<bool>());
        Assert.True(synthese["droits"]!["peutDemanderPlafond"]!.GetValue<bool>());
    }

    [FactIntegration]
    public async Task Une_demande_de_plafond_passe_par_l_avis_puis_la_decision_et_met_a_jour_la_societe_sans_rien_bloquer()
    {
        var e = await EquipeAsync();
        var fiche = await ProspectAsync(e.Tc);
        var demande = await e.Tc.PostOk(Plafonds, new { ficheId = fiche, entite = "BBR", montantDemande = 500000, modaliteDemandee = "60 jours fin de mois", garantie = "caution_bancaire", garantieDetail = "BMCE", motif = "Grand chantier" });
        var id = demande.Id();
        Assert.Equal("attente_dc", demande.Texte("statut"));
        Assert.True(await AAvisAsync(e.Dc, "Plafond de crédit à examiner"));
        Assert.True((await e.Dc.GetOk("/api/commercial/a-traiter"))["cValidations"]!.GetValue<int>() >= 1);

        // Une demande à la fois ; montant et garantie contrôlés.
        await Session.Verifier(await e.Tc.PostAsync(Plafonds, new { ficheId = fiche, montantDemande = 1000 }), HttpStatusCode.Conflict, "deuxième demande en cours");
        await Session.Verifier(await e.Tc.PostAsync(Plafonds, new { ficheId = fiche, entite = "BBR", montantDemande = -5 }), HttpStatusCode.BadRequest, "montant négatif");
        await Session.Verifier(await e.Tc.PostAsync(Plafonds, new { ficheId = fiche, entite = "BBR", montantDemande = 1000, garantie = "magie" }), HttpStatusCode.BadRequest, "garantie inconnue");

        // Les validations du directeur commercial et les demandes du technico-commercial sont listées.
        var liste = await e.Dc.GetOk("/api/commercial/validations");
        Assert.Contains(liste["aTraiter"]!["plafonds"]!.AsArray(), p => p!.Id() == id && p!.Texte("action") == "avis");
        Assert.Contains((await e.Tc.GetOk("/api/commercial/validations"))["mesDemandes"]!["plafonds"]!.AsArray(), p => p!.Id() == id);
        Assert.Empty((await e.Tc.GetOk("/api/commercial/validations"))["aTraiter"]!["plafonds"]!.AsArray());

        // Avis : seul le directeur commercial ; la décision n'est pas encore ouverte.
        await Session.Verifier(await e.Tc.PostAsync($"{Plafonds}/{id}/avis", new { decision = "favorable", avis = "Oui" }), HttpStatusCode.Forbidden, "avis du technico-commercial");
        await Session.Verifier(await e.Dc.PostAsync($"{Plafonds}/{id}/decision", new { decision = "accorder", montantAccorde = 300000 }), HttpStatusCode.Forbidden, "décision par le directeur commercial");
        await Session.Verifier(await Dir.PostAsync($"{Plafonds}/{id}/decision", new { decision = "accorder", montantAccorde = 300000 }), HttpStatusCode.Conflict, "décision avant l'avis");
        await Session.Verifier(await e.Dc.PostAsync($"{Plafonds}/{id}/avis", new { decision = "favorable" }), HttpStatusCode.Conflict, "avis sans texte");
        var avis = await e.Dc.PostOk($"{Plafonds}/{id}/avis", new { decision = "favorable", avis = "Bon payeur, garantie sérieuse" });
        Assert.Equal("attente_direction", avis.Texte("statut"));
        Assert.True(await AAvisAsync(Dir, "Plafond de crédit à décider"));

        // Décision de la direction générale : montant accordé obligatoire, puis plafond de la société mis à jour (rien d'autre ne change).
        await Session.Verifier(await Dir.PostAsync($"{Plafonds}/{id}/decision", new { decision = "accorder" }), HttpStatusCode.Conflict, "accord sans montant");
        var decision = await Dir.PostOk($"{Plafonds}/{id}/decision", new { decision = "accorder", montantAccorde = 300000, modaliteAccordee = "45 jours", conditions = "Caution à fournir" });
        Assert.Equal("accordee", decision.Texte("statut"));
        var bbr = await SocieteAsync(e.Tc, fiche);
        Assert.Equal(300000m, bbr["conditions"]!.Nombre("plafondCredit"));
        Assert.Equal("45 jours", bbr["conditions"]!.Texte("plafondModalite"));
        Assert.True(await AAvisAsync(e.Tc, "Plafond accordé"));
        Assert.True(await AAvisAsync(e.Dc, "Plafond accordé"));
        var apt = await SocieteAsync(e.Tc, fiche, "APT");
        Assert.Null(apt["conditions"]!["plafondCredit"]);

        // Une nouvelle demande est possible ; elle reprend le plafond actuel, et le refus direct du directeur commercial la clôt.
        var suivante = await e.Tc.PostOk(Plafonds, new { ficheId = fiche, entite = "BBR", montantDemande = 800000 });
        Assert.Equal(300000m, suivante.Nombre("plafondActuel"));
        var refus = await e.Dc.PostOk($"{Plafonds}/{suivante.Id()}/avis", new { decision = "refuser", avis = "Impayés en cours" });
        Assert.Equal("refusee", refus.Texte("statut"));
        Assert.True(await AAvisAsync(e.Tc, "Plafond refusé"));
        Assert.Equal(300000m, (await SocieteAsync(e.Tc, fiche))["conditions"]!.Nombre("plafondCredit"));
        Assert.Equal(2, (await e.Tc.GetOk($"{Plafonds}?ficheId={fiche}"))["items"]!.AsArray().Count);
    }

    [FactIntegration]
    public async Task La_demande_du_directeur_commercial_porte_son_avis_d_office_et_la_direction_peut_refuser()
    {
        var e = await EquipeAsync();
        var fiche = await ProspectAsync(e.Tc);
        var demande = await e.Dc.PostOk(Plafonds, new { ficheId = fiche, entite = "BBR", montantDemande = 200000 });
        Assert.Equal("attente_direction", demande.Texte("statut"));
        Assert.True(demande["avisDCFavorable"]!.GetValue<bool>());
        Assert.True(await AAvisAsync(Dir, "Plafond de crédit à décider"));
        var refus = await Dir.PostOk($"{Plafonds}/{demande.Id()}/decision", new { decision = "refuser", conditions = "Pas de plafond tant que le solde n'est pas réglé" });
        Assert.Equal("refusee", refus.Texte("statut"));
        Assert.Null((await SocieteAsync(e.Tc, fiche))["conditions"]!["plafondCredit"]);
    }

    [FactIntegration]
    public async Task Un_compte_limite_a_une_societe_ne_voit_ni_ne_traite_les_demandes_de_l_autre()
    {
        var e = await EquipeAsync();
        var fiche = await ProspectAsync(e.Tc);
        var plafond = (await e.Tc.PostOk(Plafonds, new { ficheId = fiche, entite = "BBR", montantDemande = 100000 })).Id();
        var ouverture = (await e.Tc.PostOk(Ouvertures, new { ficheId = fiche, entite = "BBR" })).Id();

        var dcApt = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.DirecteurCommercial, "APT"));
        await Session.Verifier(await dcApt.GetAsync($"{Plafonds}/{plafond}"), HttpStatusCode.NotFound, "demande de plafond de l'autre société");
        await Session.Verifier(await dcApt.PostAsync($"{Plafonds}/{plafond}/avis", new { decision = "favorable", avis = "Oui" }), HttpStatusCode.NotFound, "avis sur l'autre société");
        await Session.Verifier(await dcApt.GetAsync($"{Ouvertures}/{ouverture}"), HttpStatusCode.NotFound, "ouverture de l'autre société");
        await Session.Verifier(await dcApt.PostAsync(Plafonds, new { ficheId = fiche, entite = "BBR", montantDemande = 1000 }), HttpStatusCode.Forbidden, "demande pour l'autre société");

        var validations = await dcApt.GetOk("/api/commercial/validations");
        Assert.Empty(validations["aTraiter"]!["plafonds"]!.AsArray());
        Assert.Empty(validations["aTraiter"]!["ouvertures"]!.AsArray());
        var societes = (await dcApt.GetOk($"/api/commercial/credit/fiches/{fiche}"))["societes"]!.AsArray();
        Assert.Single(societes);
        Assert.Equal("APT", societes[0]!.Texte("entite"));
        // Le directeur commercial limité n'est pas prévenu d'une demande de l'autre société ; celui des deux sociétés l'est.
        Assert.False(await AAvisAsync(dcApt, "Plafond de crédit à examiner"));
        Assert.True(await AAvisAsync(e.Dc, "Plafond de crédit à examiner"));
    }
}
