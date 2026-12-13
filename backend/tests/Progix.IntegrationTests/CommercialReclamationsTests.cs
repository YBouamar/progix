using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Commercial.Application;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Réclamations (lot 8) : circuit en quatre étapes, responsable désigné sans droit commercial (D17), délais (D11), escalade unique par échéance,
/// réaffectation, société respectée.
/// </summary>
public class CommercialReclamationsTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const string Reclamations = "/api/commercial/reclamations";

    private sealed record Equipe(Session Secretariat, Session Responsable, Guid ResponsableId, Session Qualite, Session DirecteurCommercial, Guid ClientId);

    private async Task<(Session Session, Guid Id)> PersonneAsync(string fonction, string? entite = null)
    {
        var s = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(fonction, entite));
        return (s, (await s.GetOk("/api/auth/me"))["id"]!.GetValue<Guid>());
    }

    private async Task<Equipe> EquipeAsync()
    {
        var (resp, respId) = await PersonneAsync(Roles.ResponsableProduction);
        return new(await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.SecretariatCommercial)), resp, respId,
            await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.ResponsableQualite)),
            await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.DirecteurCommercial)), await Prep.ClientAsync());
    }

    private static object Saisie(Guid clientId, Guid responsableId, string delai = "h48", string service = "production", string? entite = null) => new
    {
        partenaireId = clientId, support = "telephone", origine = "decideur", description = "Casse de deux hourdis à la livraison",
        natureProduits = new[] { "hourdis" }, natureServices = Array.Empty<string>(), serviceCode = service, responsableId, delai, entite,
    };

    private static async Task<JsonNode> CreerAsync(Session s, object corps) => await s.PostOk(Reclamations, corps);

    private async Task ForcerEcheanceAsync(Guid id, DateTime echeance)
    {
        var chaine = new NpgsqlConnectionStringBuilder(BaseDeTest.ServeurPostgres) { Database = Bd.NomBase }.ConnectionString;
        await using var c = new NpgsqlConnection(chaine);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("UPDATE commercial.reclamations SET \"Echeance\" = @e WHERE \"Id\" = @id", c);
        cmd.Parameters.AddWithValue("e", echeance);
        cmd.Parameters.AddWithValue("id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<int> EscaladerAsync()
    {
        using var portee = Bd.Api.Services.CreateScope();
        return await portee.ServiceProvider.GetRequiredService<EscaladeReclamations>().ExecuterAsync();
    }

    private static double HeuresAvantEcheance(JsonNode r) => (r["echeance"]!.GetValue<DateTime>().ToUniversalTime() - DateTime.UtcNow).TotalHours;

    private static async Task<bool> AAvisAsync(Session s, string debut) =>
        (await s.GetOk("/api/notifications/commercial"))["items"]!.AsArray().Any(a => a!.Texte("titre").StartsWith(debut, StringComparison.Ordinal));

    [FactIntegration]
    public async Task Le_responsable_sans_droit_commercial_traite_et_la_qualite_cloture()
    {
        var e = await EquipeAsync();
        var creee = await CreerAsync(e.Secretariat, Saisie(e.ClientId, e.ResponsableId));
        var id = creee.Id();
        Assert.Matches(@"^RCL-\d{5}-\d{4}$", creee.Texte("numero"));
        Assert.True(await AAvisAsync(e.Responsable, "Réclamation à traiter"));

        // Le responsable désigné n'a aucun droit commercial, mais voit et traite sa réclamation.
        var moi = await e.Responsable.GetOk("/api/auth/me");
        Assert.DoesNotContain(moi["fonctionnalites"]!.AsObject(), x => x.Key.StartsWith("com_", StringComparison.Ordinal) && x.Value!.GetValue<int>() > 0);
        Assert.Contains((await e.Responsable.GetOk(Reclamations))["items"]!.AsArray(), x => x!.Id() == id);
        var fiche = await e.Responsable.GetOk($"{Reclamations}/{id}");
        Assert.True(fiche["droits"]!["peutTraiter"]!.GetValue<bool>());
        Assert.InRange(HeuresAvantEcheance(fiche["reclamation"]!), 47.5, 48.1);
        Assert.False((await e.Responsable.GetOk(Reclamations))["peutSaisir"]!.GetValue<bool>());

        // Ni le secrétariat ni la Qualité ne visent le traitement ; la Qualité ne vérifie pas avant.
        await Session.Verifier(await e.Secretariat.PostAsync($"{Reclamations}/{id}/traiter", new { typeTraitement = "corriger", actionMenee = "Remplacement" }), HttpStatusCode.Forbidden, "traitement par le secrétariat");
        await Session.Verifier(await e.Qualite.PostAsync($"{Reclamations}/{id}/verifier", new { resultat = "efficace" }), HttpStatusCode.Conflict, "vérification trop tôt");

        // Traitement : champs obligatoires.
        await Session.Verifier(await e.Responsable.PostAsync($"{Reclamations}/{id}/traiter", new { typeTraitement = "corriger", actionMenee = "abc" }), HttpStatusCode.Conflict, "action trop courte");
        await e.Responsable.PostOk($"{Reclamations}/{id}/traiter", new { typeTraitement = "remplacer", actionMenee = "Deux hourdis remplacés" });
        Assert.True(await AAvisAsync(e.Qualite, "Traitement à vérifier"));
        var apres = (await e.Responsable.GetOk($"{Reclamations}/{id}"))["reclamation"]!;
        Assert.Equal("verification", apres.Texte("etape"));
        Assert.Equal(Preparation.Aujourdhui.AddDays(7), DateOnly.Parse(apres.Texte("verificationPrevueLe")));

        // Qualité : non efficace sans commentaire refusé, puis renvoi avec nouvelle échéance et relance comptée.
        await Session.Verifier(await e.Responsable.PostAsync($"{Reclamations}/{id}/verifier", new { resultat = "efficace" }), HttpStatusCode.Forbidden, "vérification par le responsable");
        await Session.Verifier(await e.Qualite.PostAsync($"{Reclamations}/{id}/verifier", new { resultat = "non_efficace" }), HttpStatusCode.Conflict, "commentaire obligatoire");
        var renvoi = await e.Qualite.PostOk($"{Reclamations}/{id}/verifier", new { resultat = "non_efficace", commentaire = "Une palette manque encore" });
        Assert.Equal("traitement", renvoi.Texte("etape"));
        Assert.Equal(1, renvoi["nombreRelances"]!.GetValue<int>());
        Assert.True(await AAvisAsync(e.Responsable, "Réclamation renvoyée en traitement"));

        // Deuxième tour : efficace, puis analyse et clôture (fiche progrès obligatoire avec une action corrective).
        await e.Responsable.PostOk($"{Reclamations}/{id}/traiter", new { typeTraitement = "remplacer", actionMenee = "Palette complétée" });
        await e.Qualite.PostOk($"{Reclamations}/{id}/verifier", new { resultat = "efficace" });
        await Session.Verifier(await e.Qualite.PostAsync($"{Reclamations}/{id}/analyser", new { commentaire = "Cause : chargement", actionCorrective = true }), HttpStatusCode.Conflict, "fiche progrès obligatoire");
        await e.Qualite.PostOk($"{Reclamations}/{id}/analyser", new { commentaire = "Cause : chargement", actionCorrective = true, ficheProgresNumero = "FP-2026-014" });

        var finale = await e.Qualite.GetOk($"{Reclamations}/{id}");
        Assert.Equal("cloturee", finale["reclamation"]!.Texte("etape"));
        Assert.Equal("FP-2026-014", finale["reclamation"]!.Texte("ficheProgresNumero"));
        Assert.True(await AAvisAsync(e.Secretariat, "Réclamation clôturée"));
        Assert.Contains(finale["chronologie"]!.AsArray(), t => t!.Texte("contenu").Contains("clôturée", StringComparison.Ordinal));
        // Clôturée, elle sort de la vue « en cours » et reste dans la vue des clôturées.
        Assert.DoesNotContain((await e.Secretariat.GetOk(Reclamations))["items"]!.AsArray(), x => x!.Id() == id);
        Assert.Contains((await e.Secretariat.GetOk($"{Reclamations}?etape=cloturee"))["items"]!.AsArray(), x => x!.Id() == id);
    }

    [FactIntegration]
    public async Task Plus_de_48_h_donne_cinq_jours_et_la_saisie_est_controlee()
    {
        var e = await EquipeAsync();
        var longue = await CreerAsync(e.Secretariat, Saisie(e.ClientId, e.ResponsableId, "plus_48h"));
        Assert.InRange(HeuresAvantEcheance((await Dir.GetOk($"{Reclamations}/{longue.Id()}"))["reclamation"]!), 119.5, 120.1);
        var courte = await CreerAsync(e.Secretariat, Saisie(e.ClientId, e.ResponsableId, "h24"));
        Assert.InRange(HeuresAvantEcheance((await Dir.GetOk($"{Reclamations}/{courte.Id()}"))["reclamation"]!), 23.5, 24.1);

        // Nature absente, description trop courte : refus de saisie.
        await Session.Verifier(await e.Secretariat.PostAsync(Reclamations, new
        {
            partenaireId = e.ClientId, support = "mail", origine = "tc", description = "Court", natureProduits = Array.Empty<string>(), natureServices = Array.Empty<string>(),
            serviceCode = "production", responsableId = e.ResponsableId,
        }), HttpStatusCode.BadRequest, "saisie incomplète");

        // Le responsable doit appartenir au service choisi (D17) ; un service inconnu est refusé.
        await Session.Verifier(await e.Secretariat.PostAsync(Reclamations, Saisie(e.ClientId, e.ResponsableId, service: "qualite")), HttpStatusCode.Conflict, "responsable hors du service");
        await Session.Verifier(await e.Secretariat.PostAsync(Reclamations, Saisie(e.ClientId, e.ResponsableId, service: "inconnu")), HttpStatusCode.Conflict, "service inconnu");
        // Qui ne saisit pas les réclamations ne les enregistre pas.
        await Session.Verifier(await e.Responsable.PostAsync(Reclamations, Saisie(e.ClientId, e.ResponsableId)), HttpStatusCode.Forbidden, "saisie par le responsable");

        // Les options proposent les services actifs avec leurs responsables.
        var options = await e.Secretariat.GetOk($"{Reclamations}/options");
        var production = options["services"]!.AsArray().Single(s => s!.Texte("code") == "production")!;
        Assert.Contains(production["responsables"]!.AsArray(), r => r!.Id() == e.ResponsableId);
        Assert.Equal(120, options["delais"]!.AsArray().Single(d => d!.Texte("code") == "plus_48h")!["heures"]!.GetValue<int>());
    }

    [FactIntegration]
    public async Task L_escalade_part_une_seule_fois_par_echeance_et_repart_apres_reaffectation()
    {
        var e = await EquipeAsync();
        var id = (await CreerAsync(e.Secretariat, Saisie(e.ClientId, e.ResponsableId))).Id();
        await ForcerEcheanceAsync(id, DateTime.UtcNow.AddHours(-2));

        Assert.True(await EscaladerAsync() >= 1);
        var escaladee = (await e.DirecteurCommercial.GetOk($"{Reclamations}/{id}"))["reclamation"]!;
        Assert.NotNull(escaladee["escaladeLe"]);
        Assert.True(escaladee["horsDelai"]!.GetValue<bool>());
        Assert.True(await AAvisAsync(e.DirecteurCommercial, "Réclamation hors délai"));
        Assert.True(await AAvisAsync(e.Responsable, "Réclamation hors délai"));
        var avisResponsable = (await e.Responsable.GetOk("/api/notifications/commercial"))["items"]!.AsArray().Count(a => a!.Texte("titre").StartsWith("Réclamation hors délai", StringComparison.Ordinal));
        Assert.Equal(1, avisResponsable);

        // Deuxième passage : même échéance, pas de nouvel avis.
        await EscaladerAsync();
        Assert.Equal(avisResponsable, (await e.Responsable.GetOk("/api/notifications/commercial"))["items"]!.AsArray().Count(a => a!.Texte("titre").StartsWith("Réclamation hors délai", StringComparison.Ordinal)));
        // Le menu compte la réclamation hors délai du périmètre.
        Assert.True((await e.Responsable.GetOk("/api/commercial/a-traiter"))["cReclamations"]!.GetValue<int>() >= 1);

        // Seul le directeur commercial réaffecte ; l'échéance est recalculée et l'escalade remise à zéro.
        var (autre, autreId) = await PersonneAsync(Roles.ResponsableProduction);
        await Session.Verifier(await e.Secretariat.PostAsync($"{Reclamations}/{id}/reaffecter", new { responsableId = autreId }), HttpStatusCode.Forbidden, "réaffectation par le secrétariat");
        await Session.Verifier(await e.DirecteurCommercial.PostAsync($"{Reclamations}/{id}/reaffecter", new { responsableId = Guid.NewGuid() }), HttpStatusCode.Conflict, "responsable inconnu");
        await e.DirecteurCommercial.PostOk($"{Reclamations}/{id}/reaffecter", new { responsableId = autreId, delai = "plus_48h" });
        var reaffectee = (await e.DirecteurCommercial.GetOk($"{Reclamations}/{id}"))["reclamation"]!;
        Assert.Equal(autreId, reaffectee["responsableId"]!.GetValue<Guid>());
        Assert.Null(reaffectee["escaladeLe"]);
        Assert.False(reaffectee["horsDelai"]!.GetValue<bool>());
        Assert.InRange(HeuresAvantEcheance(reaffectee), 119.5, 120.1);
        Assert.True(await AAvisAsync(autre, "Réclamation à traiter"));
        // L'ancien responsable ne la voit plus ; le nouveau la traite sans autre droit.
        Assert.DoesNotContain((await e.Responsable.GetOk(Reclamations))["items"]!.AsArray(), x => x!.Id() == id);
        await Session.Verifier(await e.Responsable.GetAsync($"{Reclamations}/{id}"), HttpStatusCode.NotFound, "ancien responsable");
        await autre.PostOk($"{Reclamations}/{id}/traiter", new { typeTraitement = "corriger", actionMenee = "Reprise du dossier" });

        // En vérification, on ne réaffecte plus.
        await Session.Verifier(await e.DirecteurCommercial.PostAsync($"{Reclamations}/{id}/reaffecter", new { responsableId = autreId }), HttpStatusCode.Conflict, "réaffectation hors traitement");

        // Nouvelle échéance dépassée après un renvoi en traitement : l'escalade repart.
        await e.Qualite.PostOk($"{Reclamations}/{id}/verifier", new { resultat = "non_effectue", commentaire = "Rien constaté sur place" });
        await ForcerEcheanceAsync(id, DateTime.UtcNow.AddMinutes(-5));
        Assert.True(await EscaladerAsync() >= 1);
        Assert.NotNull((await e.DirecteurCommercial.GetOk($"{Reclamations}/{id}"))["reclamation"]!["escaladeLe"]);
    }

    [FactIntegration]
    public async Task Un_compte_limite_a_une_societe_ne_voit_et_ne_cree_que_dans_sa_societe()
    {
        var e = await EquipeAsync();
        var (_, autreId) = await PersonneAsync(Roles.ResponsableProduction);
        var apt = (await CreerAsync(Dir, Saisie(e.ClientId, e.ResponsableId, entite: "APT"))).Id();
        var limite = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.SecretariatCommercial, "BBR"));

        // Une réclamation de l'autre société n'existe pas pour ce compte.
        await Session.Verifier(await limite.GetAsync($"{Reclamations}/{apt}"), HttpStatusCode.NotFound, "réclamation APT");
        Assert.DoesNotContain((await limite.GetOk(Reclamations))["items"]!.AsArray(), x => x!.Id() == apt);
        // Création dans l'autre société refusée avec le message commun ; sans choix, la société du compte.
        var refus = await limite.PostAsync(Reclamations, Saisie(e.ClientId, e.ResponsableId, entite: "APT"));
        await Session.Verifier(refus, HttpStatusCode.Forbidden, "création pour APT");
        Assert.Equal(RefusEntite.MessagePiece("APT", "BBR"), await Session.Message(refus));
        var bbr = await CreerAsync(limite, Saisie(e.ClientId, e.ResponsableId));
        Assert.Equal("BBR", (await limite.GetOk($"{Reclamations}/{bbr.Id()}"))["reclamation"]!.Texte("entite"));

        // Un responsable limité à l'autre société est refusé : il ne verrait pas la réclamation.
        var (_, aptId) = await PersonneAsync(Roles.ResponsableProduction, "APT");
        await Session.Verifier(await Dir.PostAsync(Reclamations, Saisie(e.ClientId, aptId, entite: "BBR")), HttpStatusCode.Conflict, "responsable limité à APT pour BBR");
        _ = autreId;
    }

    [FactIntegration]
    public async Task Le_depot_de_pieces_jointes_se_juge_par_reclamation_et_par_personne()
    {
        var e = await EquipeAsync();
        var id = (await CreerAsync(e.Secretariat, Saisie(e.ClientId, e.ResponsableId))).Id();
        var (etranger, _) = await PersonneAsync(Roles.ResponsableProduction);
        var chemin = $"/api/fichiers?contexte=commercial_reclamation&cibleId={id}";

        // Le responsable désigné, l'auteur et la Qualité déposent ; une autre personne sans lien ne dépose pas.
        Assert.True((await e.Responsable.GetOk(chemin))["peutDeposer"]!.GetValue<bool>());
        Assert.True((await e.Secretariat.GetOk(chemin))["peutDeposer"]!.GetValue<bool>());
        Assert.True((await e.Qualite.GetOk(chemin))["peutDeposer"]!.GetValue<bool>());
        Assert.False((await etranger.GetOk(chemin))["peutDeposer"]!.GetValue<bool>());

        // Une réclamation clôturée est figée.
        await e.Responsable.PostOk($"{Reclamations}/{id}/traiter", new { typeTraitement = "corriger", actionMenee = "Reprise de la livraison" });
        await e.Qualite.PostOk($"{Reclamations}/{id}/verifier", new { resultat = "efficace" });
        await e.Qualite.PostOk($"{Reclamations}/{id}/analyser", new { commentaire = "Cas isolé", actionCorrective = false });
        Assert.False((await e.Qualite.GetOk(chemin))["peutDeposer"]!.GetValue<bool>());
    }
}
