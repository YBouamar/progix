using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Retours de l'équipe et décisions de Yassine du 2026-12-17 : factures et avoirs de BECOMAR émis sans numéro puis numérotés à la main,
/// surface d'exécution sur le bon de livraison et surface facturée par défaut, réajustement de la surface à la facturation.
/// </summary>
public class FacturesSansNumeroTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static int Annee => Preparation.Aujourdhui.Year;

    private Task<JsonNode> PayerAsync(Guid projet, Guid dalle, decimal montant) =>
        Dir.PostOk($"/api/projets/{projet}/paiements", new
        {
            datePaiement = Preparation.Aujourdhui, mode = "virement", reference = $"VIR-{Preparation.Lettres()}", banque = (string?)null, echeanceEffet = (DateOnly?)null,
            motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId = dalle, montant } },
        });

    /// <summary>Numéro unique pour un test : la base de test est partagée entre les tests.</summary>
    private static string NumeroSaisi(string prefixe = "F") => $"{prefixe}{Annee}/{Preparation.Lettres(5).ToUpperInvariant()}";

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
        Assert.StartsWith("Sans numéro", f.Texte("numeroAffiche"));

        // Pièce émise : imprimable une fois signée, retrouvée par sa référence interne.
        await Dir.PostOk($"/api/factures/{f.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/factures/{f.Id()}/pdf"), HttpStatusCode.OK, "PDF de la facture sans numéro");
        var trouvees = (await Dir.GetOk($"/api/factures?q={f.Texte("referenceInterne")}"))["items"]!.AsArray();
        Assert.Contains(trouvees, x => x!.Id() == f.Id() && x["numerotationManuelle"]!.GetValue<bool>());

        // Le numéro ne vient pas du compteur : sans saisie, refus ; une référence interne SN- ne se reprend pas.
        foreach (var (corps, attendu) in new (object, string)[] { (new { numero = "  " }, "Saisissez le numéro"), (new { numero = "SN-00001-2026" }, "réservé") })
        {
            var r = await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", corps);
            await Session.Verifier(r, HttpStatusCode.Conflict, "numéro absent ou réservé");
            Assert.Contains(attendu, await Session.Message(r));
        }

        var numero = NumeroSaisi();
        var n = await Dir.PostOk($"/api/factures/{f.Id()}/numeroter", new { numero = $" {numero} " });
        Assert.False(n["sansNumero"]!.GetValue<bool>());
        Assert.Equal(numero, n.Texte("numero"));
        Assert.Equal(f.Texte("numero"), n.Texte("referenceInterne"));
        Assert.False(string.IsNullOrEmpty(n.Texte("numerotePar")));
        Assert.False(string.IsNullOrEmpty(n.Texte("numeroteLe")));
        var pdf = await Dir.GetAsync($"/api/factures/{f.Id()}/pdf");
        await Session.Verifier(pdf, HttpStatusCode.OK, "PDF de la facture numérotée");
        Assert.DoesNotContain("/", pdf.Content.Headers.ContentDisposition?.FileName ?? "");

        // Figé : une seule saisie.
        var deux = await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { numero = NumeroSaisi() });
        await Session.Verifier(deux, HttpStatusCode.Conflict, "seconde saisie du numéro");
        Assert.Contains("porte déjà son numéro", await Session.Message(deux));

        // Unicité par société, sans tenir compte de la casse : une autre facture BBR ne reprend pas ce numéro ; le compteur FAC n'a pas bougé.
        var autre = await Prep.FactureAsync("BBR");
        var doublon = await Dir.PostAsync($"/api/factures/{autre.Id()}/numeroter", new { numero = numero.ToLowerInvariant() });
        await Session.Verifier(doublon, HttpStatusCode.Conflict, "numéro déjà utilisé");
        Assert.Contains("déjà utilisé", await Session.Message(doublon));
        Assert.True((await Dir.GetOk($"/api/factures/{autre.Id()}"))["sansNumero"]!.GetValue<bool>());
    }

    [FactIntegration]
    public async Task Le_meme_numero_reste_libre_dans_l_autre_societe_et_pour_un_avoir()
    {
        // Facture BBR numérotée à la main ; la même suite de caractères reste possible pour un avoir BBR (autre type de pièce).
        var numero = NumeroSaisi("X");
        var f = await Prep.FactureAsync("BBR");
        await Dir.PostOk($"/api/factures/{f.Id()}/numeroter", new { numero });
        var apres = await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = false, montantHT = 50m, dateAvoir = Preparation.Aujourdhui, motif = "Geste" });
        var avoir = apres["avoirs"]!.AsArray().Single()!;
        var a = await Dir.PostOk($"/api/avoirs/{avoir.Id()}/numeroter", new { numero });
        Assert.Equal(numero, a["avoirs"]!.AsArray().Single()!.Texte("numero"));
    }

    [FactIntegration]
    public async Task Les_autres_societes_ne_changent_pas()
    {
        var f = await Prep.FactureAsync("APT");
        Assert.False(f["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", f.Texte("numero"));
        Assert.False(f["numerotationManuelle"]!.GetValue<bool>());
        var r = await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { numero = "F-APT-1" });
        await Session.Verifier(r, HttpStatusCode.Conflict, "numérotation d'une facture déjà numérotée");

        // Avoir d'APT : numéroté AV par le compteur, comme avant.
        var apres = await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = false, montantHT = 50m, dateAvoir = Preparation.Aujourdhui, motif = "Geste" });
        var avoir = apres["avoirs"]!.AsArray().Single()!;
        Assert.False(avoir["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^AV-\\d{{5}}-{Annee}$", avoir.Texte("numero"));
    }

    [FactIntegration]
    public async Task Avoir_paiement_et_annulation_d_une_facture_sans_numero()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("BBR");
        var bl = await Prep.BonLivraisonAsync(p.Id(), dalles);
        var r = await Prep.CreerFactureAsync(Dir, p.Id(), [bl.Id()]);
        await Session.Verifier(r, HttpStatusCode.OK, "facture sans numéro");
        var f = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        Assert.True(f["sansNumero"]!.GetValue<bool>());

        // Paiement sur la dalle : imputé à la facture sans numéro.
        await PayerAsync(p.Id(), dalles[0], 1000m);
        Assert.Equal(1000m, (await Dir.GetOk($"/api/factures/{f.Id()}")).Nombre("regle"));

        // Avoir partiel : sans numéro lui aussi (référence interne SN-AV), imprimable une fois signé.
        var apres = await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = false, montantHT = 100m, dateAvoir = Preparation.Aujourdhui, motif = "Geste commercial" });
        var avoir = apres["avoirs"]!.AsArray().Single()!;
        Assert.True(avoir["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^SN-AV-\\d{{5}}-{Annee}$", avoir.Texte("numero"));
        Assert.Equal(avoir.Texte("numero"), avoir.Texte("referenceInterne"));
        await Dir.PostOk($"/api/avoirs/{avoir.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/avoirs/{avoir.Id()}/pdf"), HttpStatusCode.OK, "PDF de l'avoir sans numéro");
        var liste = (await Dir.GetOk($"/api/avoirs?q={avoir.Texte("referenceInterne")}")).AsArray();
        Assert.Contains(liste, x => x!.Id() == avoir.Id() && x["sansNumero"]!.GetValue<bool>() && x["numerotationManuelle"]!.GetValue<bool>());

        // Numéro de l'avoir saisi à la main : unique parmi les avoirs de la société, puis figé et tracé.
        var numeroAvoir = NumeroSaisi("AV");
        var numerote = (await Dir.PostOk($"/api/avoirs/{avoir.Id()}/numeroter", new { numero = numeroAvoir }))["avoirs"]!.AsArray().Single()!;
        Assert.False(numerote["sansNumero"]!.GetValue<bool>());
        Assert.Equal(numeroAvoir, numerote.Texte("numero"));
        Assert.False(string.IsNullOrEmpty(numerote.Texte("numerotePar")));
        await Session.Verifier(await Dir.GetAsync($"/api/avoirs/{avoir.Id()}/pdf"), HttpStatusCode.OK, "PDF de l'avoir numéroté");
        var encore = await Dir.PostAsync($"/api/avoirs/{avoir.Id()}/numeroter", new { numero = NumeroSaisi("AV") });
        await Session.Verifier(encore, HttpStatusCode.Conflict, "seconde saisie du numéro de l'avoir");

        // Annulation par un avoir total (motif obligatoire) : elle ne reçoit plus de numéro (à confirmer), son bon redevient facturable.
        var totale = await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = true, montantHT = (decimal?)null, dateAvoir = Preparation.Aujourdhui, motif = "Facture à refaire" });
        var avoirTotal = totale["avoirs"]!.AsArray().Single(x => x!["total"]!.GetValue<bool>())!;
        var dejaPris = await Dir.PostAsync($"/api/avoirs/{avoirTotal.Id()}/numeroter", new { numero = numeroAvoir.ToLowerInvariant() });
        await Session.Verifier(dejaPris, HttpStatusCode.Conflict, "numéro d'avoir déjà utilisé");
        Assert.Contains("déjà utilisé", await Session.Message(dejaPris));
        var refus = await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter", new { numero = NumeroSaisi() });
        await Session.Verifier(refus, HttpStatusCode.Conflict, "numérotation d'une facture annulée");
        Assert.Contains("annulée", await Session.Message(refus));
        var prep = await Dir.GetOk($"/api/factures/preparation?projetId={p.Id()}");
        Assert.Contains(prep["bons"]!.AsArray(), b => b!.Id() == bl.Id());
    }

    [FactIntegration]
    public async Task Le_reglage_se_change_dans_la_fiche_de_la_societe()
    {
        var bbr = (await Dir.GetOk("/api/parametres/entites"))["entites"]!.AsArray().Single(e => e!.Texte("code") == "BBR")!;
        object Fiche(bool sansNumero) => new
        {
            raisonSociale = bbr.Texte("raisonSociale"), formeJuridique = bbr["formeJuridique"]?.GetValue<string>(), capital = bbr["capital"]?.GetValue<decimal>(),
            siege = bbr["siege"]?.GetValue<string>(), ville = bbr["ville"]?.GetValue<string>(), telephone = bbr["telephone"]?.GetValue<string>(), email = bbr["email"]?.GetValue<string>(),
            ice = bbr["ice"]?.GetValue<string>(), identifiantFiscal = bbr["identifiantFiscal"]?.GetValue<string>(), rc = bbr["rc"]?.GetValue<string>(), tribunalRc = bbr["tribunalRc"]?.GetValue<string>(),
            patente = bbr["patente"]?.GetValue<string>(), cnss = bbr["cnss"]?.GetValue<string>(), banque = bbr["banque"]?.GetValue<string>(), rib = bbr["rib"]?.GetValue<string>(),
            facturesSansNumero = sansNumero,
        };
        try
        {
            Assert.False((await Dir.PutOk("/api/parametres/entites/BBR", Fiche(false)))["facturesSansNumero"]!.GetValue<bool>());
            var f = await Prep.FactureAsync("BBR");
            Assert.False(f["sansNumero"]!.GetValue<bool>());
            Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", f.Texte("numero"));
        }
        finally
        {
            Assert.True((await Dir.PutOk("/api/parametres/entites/BBR", Fiche(true)))["facturesSansNumero"]!.GetValue<bool>());
        }
    }

    [FactIntegration]
    public async Task Reaffectee_a_l_autre_societe_elle_reste_sans_numero()
    {
        var f = await Prep.FactureAsync("BBR");
        await Dir.PostOk($"/api/projets/{f["projetId"]!.GetValue<Guid>()}/reaffecter", new { entite = "APT" });
        var r = await Dir.GetOk($"/api/factures/{f.Id()}");
        Assert.Equal("APT", r.Texte("entite"));
        Assert.True(r["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^SN-\\d{{5}}-{Annee}$", r.Texte("numero"));
        Assert.Equal($"{f.Texte("numero")} (BBR)", r.Texte("ancienNumero"));
        // Arrivée chez APT (compteur) : « Attribuer le numéro » tire le numéro FAC, sans saisie.
        Assert.False(r["numerotationManuelle"]!.GetValue<bool>());
        Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", (await Dir.PostOk($"/api/factures/{f.Id()}/numeroter")).Texte("numero"));
    }

    [FactIntegration]
    public async Task Reaffectee_a_BECOMAR_une_facture_numerotee_repasse_sans_numero()
    {
        var f = await Prep.FactureAsync("APT");
        await Dir.PostOk($"/api/projets/{f["projetId"]!.GetValue<Guid>()}/reaffecter", new { entite = "BBR" });
        var r = await Dir.GetOk($"/api/factures/{f.Id()}");
        Assert.Equal("BBR", r.Texte("entite"));
        Assert.True(r["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^SN-\\d{{5}}-{Annee}$", r.Texte("numero"));
        Assert.Equal($"{f.Texte("numero")} (APT)", r.Texte("ancienNumero"));
    }

    [FactIntegration]
    public async Task Un_compte_qui_ne_peut_pas_emettre_ne_numerote_pas()
    {
        var f = await Prep.FactureAsync("BBR");
        var ingenieur = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.Ingenieur));
        var r = await ingenieur.PostAsync($"/api/factures/{f.Id()}/numeroter");
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.True((await Dir.GetOk($"/api/factures/{f.Id()}"))["sansNumero"]!.GetValue<bool>());
    }

    [FactIntegration]
    public async Task Le_bon_de_livraison_affiche_la_surface_d_execution_de_la_commande()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT");
        // Commande usine de la dalle avec une surface saisie différente de celle de la dalle (300 m²) ; une commande annulée ne compte pas.
        await Bd.SqlAsync("""
            INSERT INTO projets.commandes_usine ("Id", "DalleId", "Numero", "NbCables", "Surface", "CreatedAt", "Lignes", "Accessoires")
            VALUES (gen_random_uuid(), @id, 1, 0, 312.5, now(), '[]', '[]');
            INSERT INTO projets.commandes_usine ("Id", "DalleId", "Numero", "NbCables", "Surface", "CreatedAt", "Lignes", "Accessoires", "AnnuleeLe", "MotifAnnulation")
            VALUES (gen_random_uuid(), @id, 2, 0, 40, now(), '[]', '[]', now(), 'Erreur');
            """, dalles[0]);

        var bl = await Prep.BonLivraisonAsync(p.Id(), dalles);
        Assert.Equal(312.5m, bl.Nombre("surface"));
        Assert.Equal(300m, bl.Nombre("surfaceFacturable"));
        Assert.Equal(312.5m, bl["dalles"]!.AsArray().Single()!.Nombre("surface"));
        await Dir.PostOk($"/api/livraisons/{bl.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/livraisons/{bl.Id()}/pdf"), HttpStatusCode.OK, "PDF du bon");

        // La facture part de la surface du bon, l'exécution (décision du 2026-12-17) ; l'écart avec la dalle est montré et se règle par un réajustement.
        var prep = await Dir.GetOk($"/api/factures/preparation?projetId={p.Id()}");
        var bon = prep["bons"]!.AsArray().Single(b => b!.Id() == bl.Id())!;
        Assert.Equal(312.5m, bon.Nombre("surface"));
        Assert.Equal(300m, bon.Nombre("surfaceDalle"));
        var ligne = bon["lignes"]!.AsArray().Single()!;
        Assert.Equal(312.5m, ligne.Nombre("surface"));
        Assert.Equal(312.5m, ligne.Nombre("surfaceExecution"));
        Assert.Equal(300m, ligne.Nombre("surfaceDalle"));
        Assert.Equal(12.5m, ligne.Nombre("ecartDalle"));
        var prix = ligne.Nombre("prixM2");
        Assert.Equal(Math.Round(prix * 312.5m, 2), ligne.Nombre("montantHT"));

        // Émise sans réajustement : facturée à 312,5 m² ; un réajustement ramène à la surface de la dalle, avec la surface du bon pour origine.
        var f = await Dir.PostOk("/api/factures", new
        {
            projetId = p.Id(), type = "livraison", bonIds = new[] { bl.Id() }, dateFacture = Preparation.Aujourdhui, echeance = Preparation.Aujourdhui.AddDays(30), modeReglement = "virement",
            reajustements = new[] { new { dalleId = dalles[0], surface = 300m, type = "reajustement_interne", motif = "Facturé à la surface du devis" } },
        });
        var lf = f["lignes"]!.AsArray().Single()!;
        Assert.Equal(300m, lf.Nombre("surface"));
        Assert.Equal(312.5m, lf.Nombre("surfaceOrigine"));
        Assert.Equal(Math.Round(prix * 300m, 2), lf.Nombre("montantHT"));
    }

    [FactIntegration]
    public async Task Reajustement_de_la_surface_a_la_facturation()
    {
        var (p, _, dalles) = await Prep.ProjetLivrableAsync("APT", dalles: 2);
        var bl = await Prep.BonLivraisonAsync(p.Id(), dalles);
        var prep = await Dir.GetOk($"/api/factures/preparation?projetId={p.Id()}");
        var lignes = prep["bons"]!.AsArray().Single(b => b!.Id() == bl.Id())!["lignes"]!.AsArray();
        var prix = lignes[0]!.Nombre("prixM2");

        object Corps(params object[] reajustements) => new
        {
            projetId = p.Id(), type = "livraison", bonIds = new[] { bl.Id() }, dateFacture = Preparation.Aujourdhui, echeance = Preparation.Aujourdhui.AddDays(30),
            modeReglement = "virement", reajustements,
        };

        // Motif absent, type inconnu, surface identique : refus.
        foreach (var (corps, attendu) in new (object, string)[]
        {
            (Corps(new { dalleId = dalles[0], surface = 310m, type = "demande_client", motif = "" }), "motif"),
            (Corps(new { dalleId = dalles[0], surface = 310m, type = "remise", motif = "x" }), "Type de réajustement inconnu"),
            (Corps(new { dalleId = dalles[0], surface = 300m, type = "autre", motif = "x" }), "égale à celle du bon"),
        })
        {
            var r = await Dir.PostAsync("/api/factures", corps);
            await Session.Verifier(r, HttpStatusCode.Conflict, "réajustement invalide");
            Assert.Contains(attendu, await Session.Message(r));
        }

        // Un réajustement en plus sur la première dalle, un en moins sur la seconde.
        var f = await Dir.PostOk("/api/factures", Corps(
            new { dalleId = dalles[0], surface = 310m, type = "demande_client", motif = "Débord de balcon ajouté" },
            new { dalleId = dalles[1], surface = 295.5m, type = "reajustement_interne", motif = "Trémie déduite" }));
        var lf = f["lignes"]!.AsArray();
        Assert.Equal(310m, lf[0]!.Nombre("surface"));
        Assert.Equal(300m, lf[0]!.Nombre("surfaceOrigine"));
        Assert.Equal(Math.Round(prix * 310m, 2), lf[0]!.Nombre("montantHT"));
        Assert.Equal(295.5m, lf[1]!.Nombre("surface"));
        Assert.Equal(Math.Round(prix * 310m, 2) + Math.Round(prix * 295.5m, 2), f.Nombre("totalHT"));

        var reaj = (await Dir.GetOk($"/api/factures/{f.Id()}"))["reajustements"]!.AsArray();
        Assert.Equal(2, reaj.Count);
        var premier = reaj.Single(x => x!.Nombre("surfaceReajustee") == 310m)!;
        Assert.Equal(300m, premier.Nombre("surfaceOrigine"));
        Assert.Equal(10m, premier.Nombre("ecart"));
        Assert.Equal("Demande client", premier.Texte("typeLabel"));
        Assert.Equal("Débord de balcon ajouté", premier.Texte("motif"));
        Assert.False(string.IsNullOrEmpty(premier.Texte("par")));
        Assert.Equal(-4.5m, reaj.Single(x => x!.Nombre("surfaceReajustee") == 295.5m)!.Nombre("ecart"));

        await Dir.PostOk($"/api/factures/{f.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/factures/{f.Id()}/pdf"), HttpStatusCode.OK, "PDF de la facture réajustée");
    }
}
