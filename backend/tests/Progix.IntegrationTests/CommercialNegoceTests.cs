using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Lot 3 de l'activité commerciale (Négoce) : retour impayé d'un paiement de vente directe, et contrats lus par le module Commercial
/// (chiffre d'affaires, créances, carnet des commandes, pièces des affaires), cessions entre sociétés du groupe exclues.
/// </summary>
public class CommercialNegoceTests(BaseDeTest bd) : TestIntegration(bd)
{
    private const decimal Prix = 100m;

    // ----- mise en place

    private async Task<Guid> ArticleEnStockAsync()
    {
        var article = await Prep.ArticleAsync(origine: "achete");
        await Session.Verifier(await Prep.MouvementAsync(article, "BBR", "entree", 1000), HttpStatusCode.OK, "entrée en stock BBR");
        return article;
    }

    private async Task<JsonNode> CommandeSansDevisAsync(Guid clientId, Guid article, decimal quantite = 10) =>
        await Dir.PostOk("/api/negoce/commandes", new
        {
            entite = "BBR", clientId, projetId = (Guid?)null, dateDocument = Preparation.Aujourdhui, echeance = (DateOnly?)null, notes = (string?)null,
            lignes = new[] { new { articleId = article, quantite, prixUnitaire = (decimal?)Prix } },
        });

    private async Task<Guid> LigneAsync(Guid commandeId) => (await Dir.GetOk($"/api/negoce/commandes/{commandeId}"))["lignes"]!.AsArray()[0]!.Id();

    private async Task<JsonNode> LivrerAsync(Guid commandeId, decimal quantite) =>
        await Dir.PostOk("/api/negoce/livraisons", new { commandeId, dateDocument = Preparation.Aujourdhui, notes = (string?)null, lignes = new[] { new { ligneId = await LigneAsync(commandeId), quantite } } });

    private async Task<JsonNode> FacturerAsync(Guid commandeId, decimal quantite) =>
        await Dir.PostOk("/api/negoce/factures", new
        {
            commandeId, dateDocument = Preparation.Aujourdhui, echeance = Preparation.Aujourdhui.AddDays(30), notes = (string?)null,
            lignes = new[] { new { ligneId = await LigneAsync(commandeId), quantite } },
        });

    private Task<HttpResponseMessage> EncaisserAsync(Guid factureId, decimal montant, string mode) =>
        Dir.PostAsync("/api/negoce/encaissements", new { factureId, date = Preparation.Aujourdhui, montant, mode, reference = mode == "cheque" ? "CHQ-0001" : null, notes = (string?)null });

    private static Task<HttpResponseMessage> RetournerAsync(Session s, Guid paiementId, DateOnly? date, string? motif) =>
        s.PostAsync($"/api/negoce/encaissements/{paiementId}/retour-impaye", new { date, motif });

    private async Task<decimal> ResteAsync(Guid factureId) => (await Dir.GetOk($"/api/negoce/factures/{factureId}")).Nombre("reste");

    private async Task<T> AvecServiceAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Bd.Api.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    private static ICreancesClients Creances(IServiceProvider sp) => sp.GetServices<ICreancesClients>().Single(s => s.Source == SourcesPieces.Negoce);
    private static IChiffreAffairesClients ChiffreAffaires(IServiceProvider sp) => sp.GetServices<IChiffreAffairesClients>().Single(s => s.Source == SourcesPieces.Negoce);
    private static IPiecesAffaire Pieces(IServiceProvider sp) => sp.GetServices<IPiecesAffaire>().Single(s => s.Source == SourcesPieces.Negoce);

    // ----- retour impayé

    [FactIntegration]
    public async Task Un_cheque_retourne_impaye_rend_la_facture_due_puis_se_regularise_par_un_nouveau_paiement()
    {
        var article = await ArticleEnStockAsync();
        var client = await Prep.ClientAsync();
        var commande = (await CommandeSansDevisAsync(client, article)).Id();
        await LivrerAsync(commande, 10);
        var facture = await FacturerAsync(commande, 10);
        var fid = facture.Id();
        var ttc = 10 * Prix * 1.2m;

        var r = await EncaisserAsync(fid, ttc, "cheque");
        await Session.Verifier(r, HttpStatusCode.OK, "chèque du client");
        var cheque = JsonNode.Parse(await r.Content.ReadAsStringAsync())!.Id();
        Assert.Equal(0m, await ResteAsync(fid));

        // Contrôles de la post-tension : date du retour et motif obligatoires, date entre le paiement et aujourd'hui.
        await Session.Verifier(await RetournerAsync(Dir, cheque, null, "Provision insuffisante"), HttpStatusCode.Conflict, "retour sans date");
        await Session.Verifier(await RetournerAsync(Dir, cheque, Preparation.Aujourdhui.AddDays(1), "Provision insuffisante"), HttpStatusCode.Conflict, "retour daté de demain");
        await Session.Verifier(await RetournerAsync(Dir, cheque, Preparation.Aujourdhui, " "), HttpStatusCode.Conflict, "retour sans motif");

        // Même droit que l'annulation d'un paiement de vente directe : le directeur commercial (factures en consultation) ne le peut pas.
        var dcom = await Bd.ConnecterAsync(await Prep.UtilisateurAsync(Roles.DirecteurCommercial));
        await Session.Verifier(await RetournerAsync(dcom, cheque, Preparation.Aujourdhui, "Provision insuffisante"), HttpStatusCode.Forbidden, "retour par le directeur commercial");

        await Session.Verifier(await RetournerAsync(Dir, cheque, Preparation.Aujourdhui, "Provision insuffisante"), HttpStatusCode.OK, "retour du chèque");
        Assert.Equal(ttc, await ResteAsync(fid));
        var detail = await Dir.GetOk($"/api/negoce/factures/{fid}");
        var paiement = detail["paiements"]!.AsArray().Single()!;
        Assert.True(paiement["retourneImpaye"]!.GetValue<bool>());
        Assert.True(paiement["annule"]!.GetValue<bool>());
        Assert.Equal("impayee", detail.Texte("statut"));
        var deuxieme = await RetournerAsync(Dir, cheque, Preparation.Aujourdhui, "Provision insuffisante");
        await Session.Verifier(deuxieme, HttpStatusCode.Conflict, "second retour");
        Assert.Equal("Ce paiement est déjà marqué retourné impayé.", await Session.Message(deuxieme));

        // Vu par l'activité commerciale : retour non régularisé, facture ouverte, règlement retiré.
        var retour = await AvecServiceAsync(async sp => (await Creances(sp).RetoursImpayesAsync("BBR")).Single(x => x.EncaissementId == cheque));
        Assert.False(retour.Regularise);
        Assert.Equal(ttc, retour.Montant);
        Assert.Equal(Preparation.Aujourdhui, retour.RetourneLe);
        Assert.Contains(await AvecServiceAsync(sp => Creances(sp).PiecesOuvertesAsync("BBR")), p => p.PieceId == fid && p.ResteTTC == ttc);
        Assert.DoesNotContain(await AvecServiceAsync(sp => Creances(sp).ReglementsAsync(Preparation.Aujourdhui, Preparation.Aujourdhui, "BBR")), x => x.Id == cheque);

        // Un virement solde la facture : régularisation constatée, plus de pièce ouverte.
        await Session.Verifier(await EncaisserAsync(fid, ttc, "virement"), HttpStatusCode.OK, "virement de régularisation");
        retour = await AvecServiceAsync(async sp => (await Creances(sp).RetoursImpayesAsync(null)).Single(x => x.EncaissementId == cheque));
        Assert.True(retour.Regularise);
        Assert.DoesNotContain(await AvecServiceAsync(sp => Creances(sp).PiecesOuvertesAsync(null)), p => p.PieceId == fid);
    }

    [FactIntegration]
    public async Task Un_virement_ne_se_retourne_pas_impaye()
    {
        var article = await ArticleEnStockAsync();
        var commande = (await CommandeSansDevisAsync(await Prep.ClientAsync(), article, 1)).Id();
        await LivrerAsync(commande, 1);
        var fid = (await FacturerAsync(commande, 1)).Id();
        var r = await EncaisserAsync(fid, 50, "virement");
        var virement = JsonNode.Parse(await r.Content.ReadAsStringAsync())!.Id();
        var refus = await RetournerAsync(Dir, virement, Preparation.Aujourdhui, "Provision insuffisante");
        await Session.Verifier(refus, HttpStatusCode.Conflict, "retour d'un virement");
        Assert.Equal("Seul un chèque ou un effet reçu du client peut être retourné impayé.", await Session.Message(refus));
    }

    // ----- contrats lus par l'activité commerciale

    [FactIntegration]
    public async Task Une_commande_sans_devis_est_lue_par_le_carnet_le_CA_et_les_creances()
    {
        var article = await ArticleEnStockAsync();
        var client = await Prep.ClientAsync();
        var commande = (await CommandeSansDevisAsync(client, article)).Id();
        var bl1 = await LivrerAsync(commande, 4);
        await LivrerAsync(commande, 6);
        var facture = await FacturerAsync(commande, 4);
        var avoir = await Dir.PostOk("/api/negoce/avoirs", new
        {
            factureId = facture.Id(), dateDocument = Preparation.Aujourdhui, motif = "Casse",
            lignes = new[] { new { ligneId = (await Dir.GetOk($"/api/negoce/factures/{facture.Id()}"))["lignes"]!.AsArray()[0]!.Id(), quantite = 1m } },
        });

        // Carnet : commande sans devis (CibleId nul côté affaire), entièrement livrée, facturé net d'avoir.
        var resume = (await AvecServiceAsync(sp => sp.GetRequiredService<ICarnetVentes>().CommandesAsync([commande], null, null))).Single();
        Assert.Null(resume.DevisId);
        Assert.Equal(1000m, resume.TotalHT);
        Assert.Equal(1000m, resume.LivreHT);
        Assert.Equal(300m, resume.FactureHT);
        Assert.True(resume.EntierementLivree);
        Assert.Contains(await AvecServiceAsync(sp => sp.GetRequiredService<ICarnetVentes>().CommandesAsync(null, client, "BBR")), c => c.Id == commande);
        Assert.Empty(await AvecServiceAsync(sp => sp.GetRequiredService<ICarnetVentes>().CommandesAsync(null, client, "APT")));

        // Pièces d'une affaire : la commande sans devis est sa propre cible.
        var piece = (await AvecServiceAsync(sp => Pieces(sp).PiecesAsync([commande]))).Single();
        Assert.Equal(TypesPiece.CommandeVente, piece.Type);
        Assert.Equal(commande, piece.CibleId);

        // CA commercial : facture et avoir à leur date, en net HT, avoir négatif ; filtre par société.
        var lignes = (await AvecServiceAsync(sp => ChiffreAffaires(sp).LignesAsync(Preparation.Aujourdhui, Preparation.Aujourdhui, "BBR"))).Where(l => l.ClientId == client).ToList();
        Assert.Equal(400m, lignes.Single(l => l.Type == TypesPiece.Facture).MontantHT);
        var ligneAvoir = lignes.Single(l => l.Type == TypesPiece.Avoir);
        Assert.Equal(-100m, ligneAvoir.MontantHT);
        Assert.Equal(avoir.Id(), ligneAvoir.PieceId);
        Assert.Equal(commande, ligneAvoir.CommandeVenteId);
        Assert.All(lignes, l => Assert.Equal("vente_directe", l.Activite));
        Assert.DoesNotContain(await AvecServiceAsync(sp => ChiffreAffaires(sp).LignesAsync(Preparation.Aujourdhui, Preparation.Aujourdhui, "APT")), l => l.ClientId == client);

        // Créances : facture (480 - 120 d'avoir = 360 TTC) et bon non facturé (6 × 100 HT = 720 TTC), BL-1 étant entièrement facturé.
        var ouvertes = (await AvecServiceAsync(sp => Creances(sp).PiecesOuvertesAsync("BBR"))).Where(p => p.ClientId == client).ToList();
        Assert.Equal(360m, ouvertes.Single(p => p.Type == TypesPiece.Facture).ResteTTC);
        var bon = ouvertes.Single(p => p.Type == TypesPiece.BonNonFacture);
        Assert.NotEqual(bl1.Id(), bon.PieceId);
        Assert.Equal(720m, bon.ResteTTC);
    }

    [FactIntegration]
    public async Task Un_devis_signe_puis_commande_est_lu_comme_piece_d_affaire()
    {
        var article = await ArticleEnStockAsync();
        var devis = (await Dir.PostOk("/api/negoce/devis", new
        {
            entite = "BBR", clientId = await Prep.ClientAsync(), projetId = (Guid?)null, dateDocument = Preparation.Aujourdhui, echeance = (DateOnly?)null, notes = (string?)null,
            lignes = new[] { new { articleId = article, quantite = 2m, prixUnitaire = (decimal?)Prix } },
        })).Id();
        await Dir.PostOk($"/api/negoce/devis/{devis}/signer");
        var signe = (await AvecServiceAsync(sp => Pieces(sp).PiecesAsync([devis]))).Single();
        Assert.Equal(TypesPiece.DevisVente, signe.Type);
        Assert.NotNull(signe.EnvoyeLe);
        Assert.Null(signe.ValideLe);

        var commande = (await Dir.PostOk($"/api/negoce/devis/{devis}/commande")).Id();
        var pieces = await AvecServiceAsync(sp => Pieces(sp).PiecesAsync([devis]));
        Assert.Equal(2, pieces.Count);
        Assert.NotNull(pieces.Single(p => p.Id == devis).ValideLe);
        var issue = pieces.Single(p => p.Id == commande);
        Assert.Equal(devis, issue.CibleId);
        Assert.Equal(200m, issue.MontantHT);
        Assert.Equal(devis, (await AvecServiceAsync(sp => sp.GetRequiredService<ICarnetVentes>().CommandesAsync([commande], null, null))).Single().DevisId);
    }

    [FactIntegration]
    public async Task Une_cession_au_sein_du_groupe_est_exclue_des_quatre_contrats()
    {
        var article = await ArticleEnStockAsync();
        var fiche = (await Dir.GetOk("/api/partenaires?q=AFRICA&pageSize=20"))["items"]!.AsArray()
            .First(p => p!["entiteGroupe"]?.GetValue<string>() == "APT")!.Id();
        var commande = (await CommandeSansDevisAsync(fiche, article, 5)).Id();
        var bl = await LivrerAsync(commande, 3);
        var facture = await FacturerAsync(commande, 2);

        var jour = Preparation.Aujourdhui;
        Assert.Empty(await AvecServiceAsync(sp => sp.GetRequiredService<ICarnetVentes>().CommandesAsync([commande], null, null)));
        Assert.Empty(await AvecServiceAsync(sp => sp.GetRequiredService<ICarnetVentes>().CommandesAsync(null, fiche, null)));
        Assert.DoesNotContain(await AvecServiceAsync(sp => ChiffreAffaires(sp).LignesAsync(jour, jour, null)), l => l.ClientId == fiche);
        var ouvertes = await AvecServiceAsync(sp => Creances(sp).PiecesOuvertesAsync(null));
        Assert.DoesNotContain(ouvertes, p => p.ClientId == fiche || p.PieceId == facture.Id() || p.PieceId == bl.Id());
        Assert.Empty(await AvecServiceAsync(sp => Pieces(sp).PiecesAsync([commande])));
    }
}
