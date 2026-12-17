using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;

namespace Progix.IntegrationTests;

/// <summary>
/// Retours de l'équipe et décisions de Yassine du 2026-12-17 : factures et avoirs de BECOMAR émis sans numéro puis numérotés à la main,
/// surface d'exécution sur le bon de livraison et surface facturée par défaut, réajustement de la surface à la facturation.
/// </summary>
public class FacturesSansNumeroTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static int Annee => Preparation.Aujourdhui.Year;

    /// <summary>Numéro unique pour un test : la base de test est partagée entre les tests.</summary>
    private static string NumeroSaisi(string prefixe = "F") => $"{prefixe}{Annee}/{Preparation.Lettres(5).ToUpperInvariant()}";

    private static async Task<string> RefusAsync(HttpResponseMessage r, string quoi)
    {
        await Session.Verifier(r, HttpStatusCode.Conflict, quoi);
        return await Session.Message(r);
    }

    [FactIntegration]
    public async Task Une_facture_BBR_sort_sans_numero_puis_son_numero_est_saisi_a_la_main()
    {
        var reglage = (await Dir.GetOk("/api/parametres/entites"))["entites"]!.AsArray();
        Assert.True(reglage.Single(e => e!.Texte("code") == "BBR")!["facturesSansNumero"]!.GetValue<bool>());
        Assert.False(reglage.Single(e => e!.Texte("code") == "APT")!["facturesSansNumero"]!.GetValue<bool>());

        var f = await Prep.FactureAsync("BBR");
        Assert.True(f["sansNumero"]!.GetValue<bool>());
        Assert.True(f["numerotationManuelle"]!.GetValue<bool>());
        Assert.Matches($"^SN-\\d{{5}}-{Annee}$", f.Texte("numero"));
        Assert.Equal(f.Texte("numero"), f.Texte("referenceInterne"));

        // Pièce émise : imprimable une fois signée, retrouvée par sa référence interne.
        await Dir.PostOk($"/api/factures/{f.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/factures/{f.Id()}/pdf"), HttpStatusCode.OK, "PDF de la facture sans numéro");
        var trouvees = (await Dir.GetOk($"/api/factures?q={f.Texte("referenceInterne")}&annee={Annee}"))["items"]!.AsArray();
        Assert.Contains(trouvees, x => x!.Id() == f.Id() && x!["numerotationManuelle"]!.GetValue<bool>());

        // Le numéro ne vient pas du compteur : vide, réservé (SN-) ou trop long, refusé.
        foreach (var (numero, attendu) in new[] { ("  ", "Saisissez le numéro"), ("sn-00001-2026", "réservé"), (new string('9', 21), "20 caractères") })
            Assert.Contains(attendu, await RefusAsync(await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { numero }), $"numéro « {numero} »"));
        Assert.Contains("Saisissez le numéro", await RefusAsync(await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { }), "numéro absent"));

        var saisi = NumeroSaisi();
        var n = await Dir.PostOk($"/api/factures/{f.Id()}/numeroter", new { numero = $" {saisi} " });
        Assert.False(n["sansNumero"]!.GetValue<bool>());
        Assert.Equal(saisi, n.Texte("numero"));
        Assert.Equal(f.Texte("numero"), n.Texte("referenceInterne"));
        Assert.Equal("Directeur PROGIX", n.Texte("numerotePar"));
        Assert.False(string.IsNullOrEmpty(n.Texte("numeroteLe")));
        var pdf = await Dir.GetAsync($"/api/factures/{f.Id()}/pdf");
        await Session.Verifier(pdf, HttpStatusCode.OK, "PDF de la facture numérotée");
        Assert.DoesNotContain("/", pdf.Content.Headers.ContentDisposition?.FileName ?? "");

        // Figé : une seule saisie.
        Assert.Contains("porte déjà son numéro", await RefusAsync(await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { numero = NumeroSaisi() }), "seconde saisie"));

        // Unicité par société, sans tenir compte de la casse ni des espaces : une autre facture BBR ne reprend pas ce numéro.
        var autre = await Prep.FactureAsync("BBR");
        Assert.Contains("déjà utilisé", await RefusAsync(await Dir.PostAsync($"/api/factures/{autre.Id()}/numeroter", new { numero = $"{saisi.ToLowerInvariant()}  " }), "doublon"));
        Assert.True((await Dir.GetOk($"/api/factures/{autre.Id()}"))["sansNumero"]!.GetValue<bool>());
        // La référence interne d'une autre facture n'est pas non plus un numéro libre (préfixe réservé de toute façon).
        Assert.Contains("réservé", await RefusAsync(await Dir.PostAsync($"/api/factures/{autre.Id()}/numeroter", new { numero = f.Texte("referenceInterne") }), "référence interne"));
    }

    [FactIntegration]
    public async Task Les_autres_societes_gardent_le_compteur()
    {
        var f = await Prep.FactureAsync("APT");
        Assert.False(f["sansNumero"]!.GetValue<bool>());
        Assert.False(f["numerotationManuelle"]!.GetValue<bool>());
        Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", f.Texte("numero"));
        Assert.Contains("porte déjà son numéro", await RefusAsync(await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { numero = "F-APT-1" }), "facture déjà numérotée"));

        var apres = await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = false, montantHT = 50m, dateAvoir = Preparation.Aujourdhui, motif = "Geste" });
        var avoir = apres["avoirs"]!.AsArray().Single()!;
        Assert.False(avoir["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^AV-\\d{{5}}-{Annee}$", avoir.Texte("numero"));
    }

    [FactIntegration]
    public async Task Les_avoirs_BBR_sortent_sans_numero_puis_leur_numero_est_saisi()
    {
        var f = await Prep.FactureAsync("BBR");
        var numeroFacture = NumeroSaisi("X");
        await Dir.PostOk($"/api/factures/{f.Id()}/numeroter", new { numero = numeroFacture });

        var apres = await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = false, montantHT = 50m, dateAvoir = Preparation.Aujourdhui, motif = "Geste" });
        var avoir = apres["avoirs"]!.AsArray().Single()!;
        Assert.True(avoir["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^SN-AV-\\d{{5}}-{Annee}$", avoir.Texte("numero"));
        var liste = (await Dir.GetOk($"/api/avoirs?q={avoir.Texte("numero")}")).AsArray();
        Assert.Contains(liste, a => a!.Id() == avoir.Id() && a!["sansNumero"]!.GetValue<bool>() && a!["numerotationManuelle"]!.GetValue<bool>());

        // PDF sobre tant que l'avoir est sans numéro, complet ensuite.
        await Dir.PostOk($"/api/avoirs/{avoir.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/avoirs/{avoir.Id()}/pdf"), HttpStatusCode.OK, "PDF de l'avoir sans numéro");

        Assert.Contains("Saisissez le numéro de l'avoir", await RefusAsync(await Dir.PostAsync($"/api/avoirs/{avoir.Id()}/numeroter", new { numero = "" }), "numéro d'avoir vide"));
        // Le même texte qu'une facture reste possible pour un avoir (types de pièce distincts).
        var n = await Dir.PostOk($"/api/avoirs/{avoir.Id()}/numeroter", new { numero = numeroFacture });
        var numerote = n["avoirs"]!.AsArray().Single()!;
        Assert.Equal(numeroFacture, numerote.Texte("numero"));
        Assert.Equal(avoir.Texte("numero"), numerote.Texte("referenceInterne"));
        Assert.False(numerote["sansNumero"]!.GetValue<bool>());
        await Session.Verifier(await Dir.GetAsync($"/api/avoirs/{avoir.Id()}/pdf"), HttpStatusCode.OK, "PDF de l'avoir numéroté");
        Assert.Contains("porte déjà son numéro", await RefusAsync(await Dir.PostAsync($"/api/avoirs/{avoir.Id()}/numeroter", new { numero = "AUTRE-1" }), "seconde saisie d'avoir"));

        // Unicité parmi les avoirs de la société.
        var deux = (await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = false, montantHT = 20m, dateAvoir = Preparation.Aujourdhui, motif = "Geste 2" }))["avoirs"]!
            .AsArray().Single(a => a!["sansNumero"]!.GetValue<bool>())!;
        Assert.Contains("déjà utilisé", await RefusAsync(await Dir.PostAsync($"/api/avoirs/{deux.Id()}/numeroter", new { numero = numeroFacture.ToLowerInvariant() }), "doublon d'avoir"));

        // Avoir annulé : il ne reçoit pas de numéro.
        await Dir.PostOk($"/api/avoirs/{deux.Id()}/annuler", new { motif = "Erreur" });
        Assert.Contains("annulé", await RefusAsync(await Dir.PostAsync($"/api/avoirs/{deux.Id()}/numeroter", new { numero = NumeroSaisi("Y") }), "avoir annulé"));
    }

    [FactIntegration]
    public async Task Une_facture_annulee_par_avoir_total_ne_recoit_pas_de_numero()
    {
        var f = await Prep.FactureAsync("BBR");
        await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = true, dateAvoir = Preparation.Aujourdhui, motif = "Annulation" });
        Assert.Contains("annulée", await RefusAsync(await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { numero = NumeroSaisi() }), "facture annulée"));
    }

    [FactIntegration]
    public async Task L_option_se_regle_dans_la_fiche_societe()
    {
        var bbr = (await Dir.GetOk("/api/parametres/entites"))["entites"]!.AsArray().Single(e => e!.Texte("code") == "BBR")!;
        var corps = JsonNode.Parse(bbr.ToJsonString())!.AsObject();
        corps["facturesSansNumero"] = false;
        Assert.False((await Dir.PutOk("/api/parametres/entites/BBR", corps))["facturesSansNumero"]!.GetValue<bool>());
        try
        {
            // Décochée : la facture BBR suit le compteur FAC.
            var f = await Prep.FactureAsync("BBR");
            Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", f.Texte("numero"));
            // Sans le champ, le réglage ne change pas.
            corps.Remove("facturesSansNumero");
            Assert.False((await Dir.PutOk("/api/parametres/entites/BBR", corps))["facturesSansNumero"]!.GetValue<bool>());
        }
        finally
        {
            corps["facturesSansNumero"] = true;
            Assert.True((await Dir.PutOk("/api/parametres/entites/BBR", corps))["facturesSansNumero"]!.GetValue<bool>());
        }
    }

    [FactIntegration]
    public async Task Le_BL_porte_la_surface_d_execution_et_la_facture_part_de_cette_surface()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT", dalles: 2, surface: 300);
        // Dalle 1 : deux commandes actives (200 + 120) et une annulée, surface d'exécution 320 m². Dalle 2 : aucune commande, 300 m².
        await Bd.CommandeUsineAsync(dalles[0], 1, 200m);
        await Bd.CommandeUsineAsync(dalles[0], 2, 120m);
        await Bd.CommandeUsineAsync(dalles[0], 3, 999m, annulee: true);

        var choix = (await Dir.GetOk($"/api/livraisons/dalles?projetId={p.Id()}"))["dalles"]!.AsArray();
        Assert.Equal(320m, choix.Single(d => d!.Id() == dalles[0])!.Nombre("surfaceExecution"));

        var bl = await Prep.BonLivraisonAsync(p.Id(), dalles);
        Assert.Equal(620m, bl.Nombre("surface"));
        Assert.Equal(600m, bl.Nombre("surfaceDalles"));
        Assert.Equal(320m, bl["dalles"]!.AsArray()[0]!.Nombre("surface"));
        // Figée sur le bon : une commande ajoutée ensuite ne la change pas.
        await Bd.CommandeUsineAsync(dalles[1], 1, 10m);
        Assert.Equal(620m, (await Dir.GetOk($"/api/livraisons/{bl.Id()}")).Nombre("surface"));
        await Dir.PostOk($"/api/livraisons/{bl.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/livraisons/{bl.Id()}/pdf"), HttpStatusCode.OK, "PDF du bon de livraison");

        // Préparation : surface du bon facturée par défaut, écart avec la dalle affiché.
        var prep = await Dir.GetOk($"/api/factures/preparation?projetId={p.Id()}");
        var bon = prep["bons"]!.AsArray().Single(b => b!.Id() == bl.Id())!;
        Assert.Equal(620m, bon.Nombre("surface"));
        Assert.Equal(600m, bon.Nombre("surfaceDalle"));
        var l1 = bon["lignes"]!.AsArray().Single(l => l!["dalleId"]!.GetValue<Guid>() == dalles[0])!;
        Assert.Equal(320m, l1.Nombre("surface"));
        Assert.Equal(20m, l1.Nombre("ecartDalle"));
        Assert.Contains(prep["typesReajustement"]!.AsArray(), t => t!.Texte("code") == "demande_client");
        var prix = l1.Nombre("prixM2");

        // Réajustements refusés : motif absent, type inconnu, dalle hors des bons, surface égale à celle du bon.
        foreach (var (reaj, attendu) in new (object, string)[]
        {
            (new[] { new { dalleId = dalles[0], surface = 300m, type = "demande_client", motif = " " } }, "motif"),
            (new[] { new { dalleId = dalles[0], surface = 300m, type = "inconnu", motif = "X" } }, "Type de réajustement inconnu"),
            (new[] { new { dalleId = Guid.NewGuid(), surface = 300m, type = "autre", motif = "X" } }, "absente des bons"),
            (new[] { new { dalleId = dalles[0], surface = 320m, type = "autre", motif = "X" } }, "égale à celle du bon"),
        })
            Assert.Contains(attendu, await RefusAsync(await Prep.CreerFactureAsync(Dir, p.Id(), [bl.Id()], reajustements: reaj), $"réajustement ({attendu})"));

        // Réajustement de la dalle 1 à 300 m² (demande du client) : montant de la ligne recalculé, réajustement tracé.
        var r = await Prep.CreerFactureAsync(Dir, p.Id(), [bl.Id()], reajustements: new[] { new { dalleId = dalles[0], surface = 300m, type = "demande_client", motif = "Surface du plan validé" } });
        await Session.Verifier(r, HttpStatusCode.OK, "facture avec réajustement");
        var f = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        var detail = await Dir.GetOk($"/api/factures/{f.Id()}");
        var lignes = detail["lignes"]!.AsArray();
        Assert.Equal(300m, lignes[0]!.Nombre("surface"));
        Assert.Equal(320m, lignes[0]!.Nombre("surfaceOrigine"));
        Assert.Equal(Math.Round(prix * 300m, 2), lignes[0]!.Nombre("montantHT"));
        Assert.Equal(300m, lignes[1]!.Nombre("surface"));
        Assert.Null(lignes[1]!["surfaceOrigine"]);
        Assert.Equal(lignes.Sum(l => l!.Nombre("montantHT")), detail.Nombre("totalHT"));
        var trace = detail["reajustements"]!.AsArray().Single()!;
        Assert.Equal(320m, trace.Nombre("surfaceOrigine"));
        Assert.Equal(300m, trace.Nombre("surfaceReajustee"));
        Assert.Equal(-20m, trace.Nombre("ecart"));
        Assert.Equal("Demande client", trace.Texte("typeLabel"));
        Assert.Equal("Surface du plan validé", trace.Texte("motif"));
        Assert.Equal("Directeur PROGIX", trace.Texte("par"));
        await Dir.PostOk($"/api/factures/{f.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/factures/{f.Id()}/pdf"), HttpStatusCode.OK, "PDF de la facture réajustée");
    }

    [FactIntegration]
    public async Task Reaffectee_a_BECOMAR_une_facture_numerotee_repasse_sans_numero_et_revient_au_compteur_ailleurs()
    {
        var f = await Prep.FactureAsync("APT");
        var projet = f["projetId"]!.GetValue<Guid>();
        var numeroApt = f.Texte("numero");
        await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = false, montantHT = 10m, dateAvoir = Preparation.Aujourdhui, motif = "Geste" });

        // Vers BECOMAR : PROGIX n'y tire pas les numéros, facture et avoir arrivent sans numéro (ancien numéro gardé).
        await Dir.PostOk($"/api/projets/{projet}/reaffecter", new { entite = "BBR" });
        var bbr = await Dir.GetOk($"/api/factures/{f.Id()}");
        Assert.True(bbr["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^SN-\\d{{5}}-{Annee}$", bbr.Texte("numero"));
        Assert.StartsWith(numeroApt, bbr.Texte("ancienNumero"));
        Assert.True(bbr["avoirs"]!.AsArray().Single()!["sansNumero"]!.GetValue<bool>());

        // Retour vers Africa PT encore sans numéro : la facture reste sans numéro, son numéro FAC s'attribue alors par le compteur.
        await Dir.PostOk($"/api/projets/{projet}/reaffecter", new { entite = "APT" });
        var apt = await Dir.GetOk($"/api/factures/{f.Id()}");
        Assert.True(apt["sansNumero"]!.GetValue<bool>());
        Assert.False(apt["numerotationManuelle"]!.GetValue<bool>());
        Assert.Contains("compteur", await RefusAsync(await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { numero = "LIBRE-1" }), "saisie dans une société à compteur"));
        var n = await Dir.PostOk($"/api/factures/{f.Id()}/numeroter", new { });
        Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", n.Texte("numero"));
    }

    [FactIntegration]
    public async Task Sans_reajustement_la_facture_reprend_la_surface_du_bon()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("BBR", surface: 250);
        await Bd.CommandeUsineAsync(dalles[0], 1, 262.5m);
        var bl = await Prep.BonLivraisonAsync(p.Id(), dalles);
        var r = await Prep.CreerFactureAsync(Dir, p.Id(), [bl.Id()]);
        await Session.Verifier(r, HttpStatusCode.OK, "facture");
        var f = await Dir.GetOk($"/api/factures/{JsonNode.Parse(await r.Content.ReadAsStringAsync())!.Id()}");
        Assert.Equal(262.5m, f["lignes"]!.AsArray().Single()!.Nombre("surface"));
        Assert.Empty(f["reajustements"]!.AsArray());
        Assert.True(f["sansNumero"]!.GetValue<bool>());
    }
}
