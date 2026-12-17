using System.Net;
using System.Text.Json.Nodes;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Retours de l'équipe du 2026-12-17 : factures de BECOMAR émises sans numéro puis numérotées, surface d'exécution sur le bon de livraison,
/// réajustement de la surface à la facturation.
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

    [FactIntegration]
    public async Task Une_facture_BBR_sort_sans_numero_puis_recoit_son_numero_FAC()
    {
        var reglage = (await Dir.GetOk("/api/parametres/entites"))["entites"]!.AsArray();
        Assert.True(reglage.Single(e => e!.Texte("code") == "BBR")!["facturesSansNumero"]!.GetValue<bool>());
        Assert.False(reglage.Single(e => e!.Texte("code") == "APT")!["facturesSansNumero"]!.GetValue<bool>());

        var f = await Prep.FactureAsync("BBR");
        Assert.True(f["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^SN-\\d{{5}}-{Annee}$", f.Texte("numero"));
        Assert.Equal(f.Texte("numero"), f.Texte("referenceInterne"));
        Assert.StartsWith("Sans numéro", f.Texte("numeroAffiche"));

        // Pièce émise : imprimable une fois signée, retrouvée par sa référence interne.
        await Dir.PostOk($"/api/factures/{f.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/factures/{f.Id()}/pdf"), HttpStatusCode.OK, "PDF de la facture sans numéro");
        var trouvees = (await Dir.GetOk($"/api/factures?q={f.Texte("referenceInterne")}"))["items"]!.AsArray();
        Assert.Contains(trouvees, x => x!.Id() == f.Id());

        // Le numéro FAC vient du compteur normal de BBR, dans l'ordre des attributions.
        var avant = await Prep.FactureAsync("BBR");
        var n1 = await Dir.PostOk($"/api/factures/{avant.Id()}/numeroter");
        var n2 = await Dir.PostOk($"/api/factures/{f.Id()}/numeroter");
        Assert.False(n2["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", n2.Texte("numero"));
        Assert.Equal(Preparation.Rang(n1.Texte("numero")) + 1, Preparation.Rang(n2.Texte("numero")));
        Assert.Equal(f.Texte("numero"), n2.Texte("referenceInterne"));
        Assert.False(string.IsNullOrEmpty(n2.Texte("numerotePar")));
        await Session.Verifier(await Dir.GetAsync($"/api/factures/{f.Id()}/pdf"), HttpStatusCode.OK, "PDF de la facture numérotée");

        // Une seule attribution.
        var deux = await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter");
        await Session.Verifier(deux, HttpStatusCode.Conflict, "seconde attribution du numéro");
        Assert.Contains("porte déjà son numéro", await Session.Message(deux));
    }

    [FactIntegration]
    public async Task Les_autres_societes_ne_changent_pas()
    {
        var f = await Prep.FactureAsync("APT");
        Assert.False(f["sansNumero"]!.GetValue<bool>());
        Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", f.Texte("numero"));
        var r = await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter");
        await Session.Verifier(r, HttpStatusCode.Conflict, "numérotation d'une facture déjà numérotée");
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

        // Avoir partiel : numéroté AV comme tout avoir ; son PDF s'imprime.
        var apres = await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = false, montantHT = 100m, dateAvoir = Preparation.Aujourdhui, motif = "Geste commercial" });
        var avoir = apres["avoirs"]!.AsArray().Single()!;
        Assert.Matches($"^AV-\\d{{5}}-{Annee}$", avoir.Texte("numero"));
        await Dir.PostOk($"/api/avoirs/{avoir.Id()}/signer");
        await Session.Verifier(await Dir.GetAsync($"/api/avoirs/{avoir.Id()}/pdf"), HttpStatusCode.OK, "PDF de l'avoir d'une facture sans numéro");

        // Annulation par un avoir total (motif obligatoire) : elle ne reçoit plus de numéro, son bon redevient facturable.
        await Dir.PostOk($"/api/factures/{f.Id()}/avoirs", new { total = true, montantHT = (decimal?)null, dateAvoir = Preparation.Aujourdhui, motif = "Facture à refaire" });
        var refus = await Dir.PostAsync($"/api/factures/{f.Id()}/numeroter");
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
        Assert.Matches($"^FAC-\\d{{5}}-{Annee}$", (await Dir.PostOk($"/api/factures/{f.Id()}/numeroter")).Texte("numero"));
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

        // La facture garde la surface de la dalle (décision du 2026-11-22) ; l'écart se règle par un réajustement.
        var prep = await Dir.GetOk($"/api/factures/preparation?projetId={p.Id()}");
        var ligne = prep["bons"]!.AsArray().Single(b => b!.Id() == bl.Id())!["lignes"]!.AsArray().Single()!;
        Assert.Equal(300m, ligne.Nombre("surface"));
        Assert.Equal(312.5m, ligne.Nombre("surfaceExecution"));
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
