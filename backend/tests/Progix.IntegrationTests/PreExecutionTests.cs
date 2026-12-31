using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Pré-exécution portée en production (2026-12-17) : saisie comme un devis, validation, exports ADAPT gardés à part
/// (case « Doubler les ancrages » respectée), et comparaison du devis à la seule pré-exécution (2026-12-22).
/// </summary>
public class PreExecutionTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static string Base(Guid pid) => $"/api/devis/projet/{pid}/pre-execution";
    private static string Comparaison(Guid pid) => $"/api/devis/projet/{pid}/comparaison";
    private static JsonNode Dalle(JsonNode c, Guid id) => c["dalles"]!.AsArray().Single(x => x!["dalleId"]!.GetValue<Guid>() == id)!;
    private static JsonNode Ligne(JsonNode p, Guid dalle) => p["lignes"]!.AsArray().Single(x => x!["dalleId"]!.GetValue<Guid>() == dalle)!;

    [FactIntegration]
    public async Task Parcours_complet_par_un_ingenieur_avec_surface_saisie_validation_et_hausse_signalee()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var pid = p.Id();
        var dalle = await Prep.DalleAsync(pid, 300);
        var ing = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur));
        // Un ingénieur ne saisit que sur ses projets (2026-12-31).
        await Dir.PutOk($"/api/etudes/projets/{pid}/ingenieur", new { userId = (await ing.GetOk("/api/auth/me")).Id() });
        var adm = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Administrateur));
        var des = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Dessinateur));

        // Sans devis validé : rien à commencer.
        var avant = await ing.GetOk(Base(pid));
        Assert.False(avant["existe"]!.GetValue<bool>());
        Assert.False(avant["peutDemarrer"]!.GetValue<bool>());
        await Session.Verifier(await ing.PostAsync(Base(pid)), HttpStatusCode.Conflict, "pré-exécution sans devis validé");

        await Prep.DevisValideAsync(pid);
        Assert.True((await ing.GetOk(Base(pid)))["peutDemarrer"]!.GetValue<bool>());
        // L'administrateur consulte sans saisir ; le dessinateur ne voit pas les montants.
        Assert.False((await adm.GetOk(Base(pid)))["peutDemarrer"]!.GetValue<bool>());
        await Session.Verifier(await adm.PostAsync(Base(pid)), HttpStatusCode.Forbidden, "administrateur");
        await Session.Verifier(await des.GetAsync(Base(pid)), HttpStatusCode.Forbidden, "dessinateur");

        var pre = await ing.PostOk(Base(pid));
        Assert.Equal("en_cours", pre.Texte("etat"));
        Assert.True(pre["peutValider"]!.GetValue<bool>());
        // Ratio actif repris du devis (0 ici) : la validation est refusée.
        await Session.Verifier(await ing.PostAsync($"{Base(pid)}/valider"), HttpStatusCode.Conflict, "validation sans ratio actif");

        // Saisie comme un devis : surface des nouveaux plans, ratios, ancrages et gaines.
        pre = await ing.PutOk(Base(pid), new
        {
            lignes = new[] { new { id = dalle, surface = 320m, ratioActif = 6m, ratioPassif = 4m, systemes = new[] { new { torons = 4, ancrages = 12m, gaine = 240m } } } },
        });
        var l = Ligne(pre, dalle);
        Assert.Equal((320m, 320m, 300m), (l.Nombre("surface"), l.Nombre("surfaceSaisie"), l.Nombre("surfaceDalle")));
        Assert.True(pre.Nombre("totalHT") > l["devis"]!.Nombre("montantHT"));

        // Comparaison : écart = devis moins pré-exécution, négatif ici ; la hausse est signalée au chef de projet.
        var c = await Dir.GetOk(Comparaison(pid));
        Assert.Equal("en_cours", c["preExecution"]!.Texte("etat"));
        var d = Dalle(c, dalle);
        Assert.True(d["hausse"]!.GetValue<bool>());
        Assert.Equal((48, 320m, 6m), (d["preExecution"]!["torons"]!.GetValue<int>(), d["preExecution"]!.Nombre("surface"), d["preExecution"]!.Nombre("ratioActif")));
        Assert.Equal((-48, -20m), (d["ecart"]!["torons"]!.GetValue<int>(), d["ecart"]!.Nombre("surface")));
        Assert.True(d["ecart"]!.Nombre("montantHT") < 0 && d["ecart"]!.Nombre("prixM2") < 0);
        Assert.All(d["ecarts"]!.AsArray(), e => Assert.True(e!.Nombre("ecart") < 0));
        await Session.Verifier(await des.GetAsync(Comparaison(pid)), HttpStatusCode.Forbidden, "comparaison lue par un dessinateur");
        var avis = (await Dir.GetOk("/api/notifications/ecarts"))["items"]!.AsArray();
        Assert.Contains(avis, a => a!.Texte("lien") == $"/projets/{pid}#preexecution");

        // Motif d'un ingénieur sur l'écart de prix de la dalle.
        var apres = await ing.PostOk($"{Comparaison(pid)}/motifs", new { dalleId = dalle, nature = "prix", motif = "Nouveau modèle ADAPT du BET" });
        Assert.True(Dalle(apres, dalle)["ecarts"]!.AsArray().Single(e => e!.Texte("nature") == "prix")!["justifie"]!.GetValue<bool>());

        // Validation : figée ; elle se rouvre.
        var validee = await ing.PostOk($"{Base(pid)}/valider");
        Assert.Equal("validee", validee.Texte("etat"));
        await Session.Verifier(await ing.PutAsync(Base(pid), new { lignes = Array.Empty<object>() }), HttpStatusCode.Conflict, "saisie d'une pré-exécution validée");
        await Session.Verifier(await adm.PostAsync($"{Base(pid)}/rouvrir"), HttpStatusCode.Forbidden, "réouverture par l'administrateur");
        Assert.Equal("en_cours", (await ing.PostOk($"{Base(pid)}/rouvrir")).Texte("etat"));

        // Trame Excel de la pré-exécution, au forfait du devis validé.
        var trame = await ing.GetAsync($"{Base(pid)}/import/modele");
        await Session.Verifier(trame, HttpStatusCode.OK, "trame de la pré-exécution");
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", trame.Content.Headers.ContentType?.MediaType);
    }

    [FactIntegration]
    public async Task Les_exports_ADAPT_de_pre_execution_suivent_la_case_doubler_les_ancrages_sans_toucher_au_devis()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var pid = p.Id();
        var simple = await Prep.DalleAsync(pid, 200);
        var double_ = await Prep.DalleAsync(pid, 200);
        await Prep.DevisValideAsync(pid);
        await Dir.PostOk(Base(pid));
        await Session.Verifier(await Dir.PostAsync($"{Base(pid)}/adapt"), HttpStatusCode.Conflict, "reprise sans export de pré-exécution");

        // Exports de pré-exécution lus pour les deux dalles (le dépôt passe par le stockage S3, absent ici) : 5 tendons S4.
        const string adapt = """
            {"RatioActif":2.5,"RatioPassif":7,"SurfacePlancher":200,"Plancher":"PH","FichierPt":"pt.rtf","FichierRebar":"rebar.rtf",
             "FichierPtId":null,"FichierRebarId":null,"ImporteLe":"2026-12-17T09:00:00Z","ImportePar":"ing",
             "Systemes":[{"Torons":4,"Cables":5,"ExtremitesActives":5,"LongueurTorons":400,"LongueurGaines":100}]}
            """;
        foreach (var d in new[] { simple, double_ })
            await Bd.SqlAsync($"UPDATE projets.dalles SET \"AdaptPreExecution\" = '{adapt}'::jsonb WHERE \"Id\" = @id", d);
        await Dir.PutOk($"/api/projets/{pid}/dalles/{double_}/doubler-ancrages", new { doubler = true });

        var pre = await Dir.PostOk($"{Base(pid)}/adapt");
        var s1 = Ligne(pre, simple)["systemes"]!.AsArray().Single()!;
        var s2 = Ligne(pre, double_)["systemes"]!.AsArray().Single()!;
        Assert.Equal((5m, 100m), (s1.Nombre("ancrages"), s1.Nombre("gaine")));
        Assert.Equal(10m, s2.Nombre("ancrages"));
        Assert.Equal((2.5m, 7m), (Ligne(pre, double_).Nombre("ratioActif"), Ligne(pre, double_).Nombre("ratioPassif")));

        // Les exports du devis ne bougent pas ; ceux de la pré-exécution sont rendus à part, ancrages selon la case.
        var dalles = (await Dir.GetOk($"/api/projets/{pid}/dalles"))["dalles"]!.AsArray();
        var vue = dalles.Single(x => x!.Id() == double_)!;
        Assert.Null(vue["adapt"]);
        Assert.Equal(10m, vue["adaptPreExecution"]!["systemes"]!.AsArray().Single()!.Nombre("ancrages"));

        // Comparaison : 5 tendons de 4 torons sur chaque dalle, qu'elle double ses ancrages ou non.
        var c = await Dir.GetOk(Comparaison(pid));
        Assert.Equal(20, Dalle(c, simple)["preExecution"]!["torons"]!.GetValue<int>());
        Assert.Equal(20, Dalle(c, double_)["preExecution"]!["torons"]!.GetValue<int>());
    }

    [FactIntegration]
    public async Task La_commande_usine_n_entre_plus_dans_la_comparaison()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT", dalles: 2);
        var pid = p.Id();
        await Dir.PostOk(Base(pid));
        await Dir.PutOk(Base(pid), new
        {
            lignes = dalles.Select(d => new { id = d, surface = 0m, ratioActif = 3m, ratioPassif = 0m, systemes = new[] { new { torons = 4, ancrages = 6m, gaine = 120m } } }).ToArray(),
        });
        await Bd.FixerEtapesAsync(pid, 3);
        await Dir.PutOk($"/api/projets/{pid}/dalles/{dalles[0]}/commande", new
        {
            tendons = new[] { new { numero = "01", torons = 4, sens = "X", longueur = 10m, ancrages = 1 } }, accessoires = Array.Empty<object>(), surface = 300m,
        });
        var c = await Dir.GetOk(Comparaison(pid));
        // La commande d'un seul tendon ne change rien : les deux dalles se lisent sur leur ligne de pré-exécution.
        Assert.All(dalles, d => Assert.Equal(24, Dalle(c, d)["preExecution"]!["torons"]!.GetValue<int>()));
        Assert.All(c["total"]!["ecarts"]!.AsArray(), e => Assert.Equal("pre_execution", e!.Texte("source")));
    }

    [FactIntegration]
    public async Task La_surface_du_PTTotal_de_pre_execution_est_arrondie_dans_la_ligne_sans_toucher_a_la_dalle_ni_aux_autres_lignes()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var pid = p.Id();
        var a = await Prep.DalleAsync(pid, 500);
        var b = await Prep.DalleAsync(pid, 200);
        await Prep.DevisValideAsync(pid);
        await Dir.PostOk(Base(pid));
        await Dir.PutOk(Base(pid), new { lignes = new[] { new { id = b, surface = 210m, ratioActif = 9m, ratioPassif = 1m, systemes = Array.Empty<object>() } } });
        foreach (var (d, lue) in new[] { (a, "544.56"), (b, "200") })
            await Bd.SqlAsync($$"""
                UPDATE projets.dalles SET "AdaptPreExecution" = '{"RatioActif":2.5,"RatioPassif":7,"SurfacePlancher":{{lue}},"Plancher":"PH","FichierPt":"pt.rtf","FichierRebar":"","FichierPtId":null,"FichierRebarId":null,
                "ImporteLe":"2026-12-22T09:00:00Z","ImportePar":"ing","Systemes":[{"Torons":4,"Cables":5,"ExtremitesActives":5,"LongueurTorons":400,"LongueurGaines":100}]}'::jsonb WHERE "Id" = @id
                """, d);

        // Seule la dalle dont les fichiers viennent d'arriver est recalculée : la saisie à la main de l'autre demeure.
        var pre = await Dir.PostOk($"{Base(pid)}/adapt", new { dalles = new[] { a } });
        Assert.Equal((545m, 545m, 500m), (Ligne(pre, a).Nombre("surface"), Ligne(pre, a).Nombre("surfaceSaisie"), Ligne(pre, a).Nombre("surfaceDalle")));
        Assert.Equal((210m, 9m), (Ligne(pre, b).Nombre("surface"), Ligne(pre, b).Nombre("ratioActif")));
        // Reprise de toutes : la surface du fichier est celle de la dalle, la ligne la suit de nouveau.
        pre = await Dir.PostOk($"{Base(pid)}/adapt");
        Assert.Equal(200m, Ligne(pre, b).Nombre("surface"));
        Assert.Null(Ligne(pre, b)["surfaceSaisie"]);

        var dalles = (await Dir.GetOk($"/api/projets/{pid}/dalles"))["dalles"]!.AsArray();
        var vue = dalles.Single(x => x!.Id() == a)!;
        Assert.Equal(500m, vue.Nombre("surface"));
        Assert.Equal((545m, 544.56m), (vue["adaptPreExecution"]!.Nombre("surfacePlancher"), vue["adaptPreExecution"]!.Nombre("surfaceLue")));
    }

    /// <summary>Projet avec devis validé et pré-exécution saisie à la hausse, écarts déjà relevés par une lecture de la comparaison.</summary>
    private async Task<(Guid Projet, Guid Dalle)> ProjetAvecEcartsAsync()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var pid = p.Id();
        var dalle = await Prep.DalleAsync(pid, 300);
        await Prep.DevisValideAsync(pid);
        await Dir.PostOk(Base(pid));
        await Dir.PutOk(Base(pid), new { lignes = new[] { new { id = dalle, surface = 320m, ratioActif = 6m, ratioPassif = 4m, systemes = new[] { new { torons = 4, ancrages = 12m, gaine = 240m } } } } });
        await Dir.GetOk(Comparaison(pid));
        Assert.True(await Bd.EntierAsync("SELECT count(*) FROM devis.ecarts_execution WHERE \"ProjetId\" = @id AND \"Actif\"", pid) > 0);
        return (pid, dalle);
    }

    [FactIntegration]
    public async Task Les_ecarts_sont_releves_apres_une_ecriture_sur_une_dalle_sans_lire_la_comparaison()
    {
        var (pid, dalle) = await ProjetAvecEcartsAsync();
        // Valeurs périmées posées à la main : la prochaine écriture sur la dalle doit les relever de nouveau.
        await Bd.SqlAsync("UPDATE devis.ecarts_execution SET \"ValeurExecution\" = -1 WHERE \"ProjetId\" = @id", pid);
        await Dir.PutOk($"/api/projets/{pid}/dalles/{dalle}/doubler-ancrages", new { doubler = true });
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM devis.ecarts_execution WHERE \"ProjetId\" = @id AND \"ValeurExecution\" = -1", pid));
    }

    [FactIntegration]
    public async Task La_migration_ferme_les_ecarts_de_commande_usine_et_garde_leurs_motifs()
    {
        var (pid, dalle) = await ProjetAvecEcartsAsync();
        await Dir.PostOk($"{Comparaison(pid)}/motifs", new { dalleId = dalle, nature = "torons", motif = "Tendons ajoutés par le BET" });
        await Bd.SqlAsync("UPDATE devis.ecarts_execution SET \"Source\" = CASE WHEN \"Nature\" = 'torons' THEN 'commande_usine' WHEN \"Nature\" = 'surface' THEN 'mixte' ELSE \"Source\" END WHERE \"ProjetId\" = @id", pid);
        await Bd.SqlAsync(Modules.Devis.Infrastructure.Migrations.FermetureEcartsCommandeUsine.Fermeture + " SELECT @id;", pid);
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM devis.ecarts_execution WHERE \"ProjetId\" = @id AND \"Actif\" AND \"Source\" <> 'pre_execution'", pid));
        Assert.Equal(2, await Bd.EntierAsync("SELECT count(*) FROM devis.ecarts_execution WHERE \"ProjetId\" = @id AND \"Actif\"", pid));
        Assert.Equal(1, await Bd.EntierAsync("SELECT count(*) FROM devis.ecarts_execution WHERE \"ProjetId\" = @id AND \"Nature\" = 'torons' AND \"DalleId\" <> '00000000-0000-0000-0000-000000000000' AND jsonb_array_length(\"Motifs\"::jsonb) = 1", pid));
    }

    [FactIntegration]
    public async Task Le_rejet_du_devis_valide_ferme_les_ecarts_releves_et_la_comparaison_s_arrete()
    {
        var (pid, _) = await ProjetAvecEcartsAsync();
        var c = await Dir.GetOk(Comparaison(pid));
        var devisId = c["devis"]!["id"]!.GetValue<Guid>();
        await Dir.PostOk($"/api/devis/{devisId}/annuler", new { motif = "Rejet de test" });
        Assert.Equal(0, await Bd.EntierAsync("SELECT count(*) FROM devis.ecarts_execution WHERE \"ProjetId\" = @id AND \"Actif\"", pid));
        Assert.False((await Dir.GetOk(Comparaison(pid)))["disponible"]!.GetValue<bool>());
    }

    [FactIntegration]
    public async Task La_comparaison_reste_disponible_a_tous_les_statuts_du_projet_jusqu_a_la_cloture()
    {
        var (pid, dalle) = await ProjetAvecEcartsAsync();
        foreach (var statut in new[] { "realisation", "termine" })
        {
            await Bd.SqlAsync($"UPDATE projets.projets SET \"Statut\" = '{statut}' WHERE \"Id\" = @id", pid);
            var c = await Dir.GetOk(Comparaison(pid));
            Assert.True(c["disponible"]!.GetValue<bool>(), statut);
            Assert.NotNull(Dalle(c, dalle)["ecart"]);
        }
    }

    [FactIntegration]
    public async Task Le_depot_ADAPT_de_pre_execution_est_refuse_avant_tout_envoi_quand_elle_est_validee()
    {
        var p = await Prep.ProjetAsync(await Prep.ClientAsync(), "APT");
        var pid = p.Id();
        var dalle = await Prep.DalleAsync(pid, 300);
        await Prep.DevisValideAsync(pid);
        await Dir.PostOk(Base(pid));
        await Dir.PutOk(Base(pid), new { lignes = new[] { new { id = dalle, surface = 0m, ratioActif = 6m, ratioPassif = 4m, systemes = new[] { new { torons = 4, ancrages = 12m, gaine = 240m } } } } });
        await Dir.PostOk($"{Base(pid)}/valider");

        HttpContent Depot(string? phase)
        {
            var corps = new MultipartFormDataContent { { new ByteArrayContent("{\\rtf1 export}"u8.ToArray()), "fichiers", "PTTotal.rtf" }, { new StringContent(""), "dalles" } };
            if (phase is not null) corps.Add(new StringContent(phase), "phase");
            return corps;
        }
        // Validée : refus Conflit, message prêt à afficher, avant toute lecture ou tout envoi au stockage (injoignable ici).
        var refus = await Dir.Client.PostAsync($"/api/projets/{pid}/dalles/adapt", Depot("pre_execution"));
        await Session.Verifier(refus, HttpStatusCode.Conflict, "dépôt de pré-exécution validée");
        Assert.Contains("La pré-exécution est validée", await refus.Content.ReadAsStringAsync());
        // Les exports du devis (sans phase) ne sont pas concernés : le refus ci-dessus vient bien de la phase.
        var devis = await Dir.Client.PostAsync($"/api/projets/{pid}/dalles/adapt", Depot(null));
        Assert.DoesNotContain("La pré-exécution est validée", await devis.Content.ReadAsStringAsync());
    }
}
