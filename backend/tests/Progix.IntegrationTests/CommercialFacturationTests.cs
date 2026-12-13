using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Progix.IntegrationTests.Infrastructure;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.IntegrationTests;

/// <summary>
/// Lectures de l'activité commerciale dans la facturation (lot 2), sur un jeu fixe : ancienne facture d'acompte, avoir partiel et total,
/// effet non échu, chèque retourné puis régularisé, cession. Les restes se comparent à <see cref="IEncoursProjet"/> et à la liste des factures.
/// </summary>
public class CommercialFacturationTests(BaseDeTest bd) : TestIntegration(bd)
{
    private static DateOnly J => Preparation.Aujourdhui;

    private async Task<T> AvecAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Bd.Api.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    private Task<IReadOnlyList<LigneChiffreAffaires>> CaAsync(DateOnly du, DateOnly au, string? entite) =>
        AvecAsync(sp => sp.GetServices<IChiffreAffairesClients>().Single(s => s.Source == SourcesPieces.Projets).LignesAsync(du, au, entite));

    private Task<ICreancesClients> Creances(IServiceProvider sp) =>
        Task.FromResult(sp.GetServices<ICreancesClients>().Single(s => s.Source == SourcesPieces.Projets));

    private Task<IReadOnlyList<PieceOuverte>> PiecesAsync(string? entite) => AvecAsync(async sp => await (await Creances(sp)).PiecesOuvertesAsync(entite));
    private Task<IReadOnlyList<RetourImpaye>> RetoursAsync(string? entite) => AvecAsync(async sp => await (await Creances(sp)).RetoursImpayesAsync(entite));
    private Task<IReadOnlyList<ReglementClient>> ReglementsAsync(DateOnly du, DateOnly au, string? entite) => AvecAsync(async sp => await (await Creances(sp)).ReglementsAsync(du, au, entite));
    private Task<IReadOnlyList<LivraisonsProjet>> CarnetAsync(params Guid[] projets) => AvecAsync(sp => sp.GetRequiredService<ICarnetProjets>().LivraisonsAsync(projets));

    private async Task<JsonNode> FactureAsync(Guid projetId, Guid bonId, DateOnly date)
    {
        var r = await Prep.CreerFactureAsync(Dir, projetId, [bonId], date);
        await Session.Verifier(r, HttpStatusCode.OK, "création de la facture");
        return JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
    }

    private Task<JsonNode> PaiementAsync(Guid projetId, Guid dalleId, decimal montant, string mode, DateOnly date, DateOnly? echeanceEffet = null) =>
        Dir.PostOk($"/api/projets/{projetId}/paiements", new
        {
            datePaiement = date, mode, reference = mode == "virement" ? "VIR-TEST" : $"N-{Preparation.Lettres(5)}", banque = (string?)null, echeanceEffet,
            motDePasse = BaseDeTest.MotDePasse, dalles = new[] { new { dalleId, montant } },
        });

    private async Task<decimal> ACouvrirAsync(Guid projetId, Guid dalleId) =>
        (await Dir.GetOk($"/api/projets/{projetId}/paiements"))["dalles"]!.AsArray().First(d => d!["dalleId"]!.GetValue<Guid>() == dalleId)!.Nombre("aCouvrir");

    /// <summary>Ancienne facture d'acompte (on ne peut plus en émettre) : 30 % du devis validé, parts réparties sur ses dalles.</summary>
    private async Task<Facture> AncienAcompteAsync(Guid projetId, Guid clientId, IReadOnlyList<Guid> dalles, decimal surface, DateOnly date) =>
        await AvecAsync(async sp =>
        {
            var devis = (await sp.GetRequiredService<IDevisLookup>().ValidesAsync(projetId)).First();
            var ht = Math.Round(devis.NetHT * 0.3m, 2);
            var f = new Facture
            {
                Numero = $"FAC-AC{Preparation.Lettres(5).ToUpperInvariant()}", Entite = Entites.Bbr, Type = TypesFacture.Acompte, ProjetId = projetId, ProjetCode = "T", ProjetLibelle = "T",
                ClientId = clientId, ClientNom = "Client", DateFacture = date, Echeance = date.AddDays(30), Origine = "Acompte", DevisId = devis.Id, DevisNumero = devis.Numero,
                AcomptePct = 30, TotalHT = ht, NetHT = ht, TauxTva = 20, Tva = Math.Round(ht * 0.2m, 2), EmisPar = "test",
            };
            f.TotalTTC = f.NetHT + f.Tva;
            f.Parts = Imputation.Repartir(f.TotalTTC, dalles.Select(d => (d, devis.PrixNet[d] * surface)).ToList())
                .Select(p => new PartFacture { DalleId = p.Cle, MontantTTC = p.Montant, Reference = "D" }).ToList();
            var db = sp.GetRequiredService<FacturationDbContext>();
            db.Factures.Add(f);
            await db.SaveChangesAsync();
            return f;
        });

    [FactIntegration]
    public async Task Le_jeu_fixe_se_lit_en_net_HT_avoir_a_sa_date_et_restes_egaux_aux_factures()
    {
        // Projet BECOMAR à deux dalles, ancienne facture d'acompte de 30 % il y a 90 jours.
        var (p, client, dalles) = await Prep.ProjetLivrableAsync(Entites.Bbr, dalles: 2);
        var pid = p.Id();
        var acompte = await AncienAcompteAsync(pid, client, dalles, 300, J.AddDays(-90));

        // Dalle 1 livrée et facturée il y a 60 jours (acompte déduit), avoir partiel de 100 HT aujourd'hui.
        var bl1 = await Prep.BonLivraisonAsync(pid, [dalles[0]], J.AddDays(-60));
        var f1 = await FactureAsync(pid, bl1.Id(), J.AddDays(-60));
        Assert.True(f1.Nombre("acompteDeduit") > 0);
        Assert.Equal(f1.Nombre("totalHT") - f1.Nombre("acompteDeduit"), f1.Nombre("netHT"));
        await Dir.PostOk($"/api/factures/{f1.Id()}/avoirs", new { total = false, montantHT = 100m, dateAvoir = J, motif = "Remise commerciale" });

        // Dalle 2 livrée et facturée aujourd'hui, puis annulée par avoir total : son bon redevient non facturé.
        var bl2 = await Prep.BonLivraisonAsync(pid, [dalles[1]], J);
        var f2 = await FactureAsync(pid, bl2.Id(), J);
        await Dir.PostOk($"/api/factures/{f2.Id()}/avoirs", new { total = true, montantHT = (decimal?)null, dateAvoir = J, motif = "Erreur de facturation" });

        // Règlements sur la dalle 1 : un virement, et un effet non échu (encore dû, « dont effets en portefeuille »).
        await PaiementAsync(pid, dalles[0], 200, "virement", J.AddDays(-1));
        await PaiementAsync(pid, dalles[0], 300, "effet", J.AddDays(-1), J.AddDays(30));

        // ----- CA commercial : net HT, avoirs à leur date, acompte compté une fois.
        var ca = (await CaAsync(J.AddDays(-90), J, Entites.Bbr)).Where(l => l.ProjetId == pid).ToList();
        Assert.Equal(acompte.NetHT + f1.Nombre("netHT") - 100m, ca.Sum(l => l.MontantHT));
        Assert.Equal(f1.Nombre("netHT"), ca.Single(l => l.PieceId == f1.Id()).MontantHT);
        Assert.All(ca, l => Assert.Equal("post_tension", l.Activite));
        Assert.All(ca, l => Assert.Equal(client, l.ClientId));
        var ilYa60 = (await CaAsync(J.AddDays(-60), J.AddDays(-60), null)).Where(l => l.ProjetId == pid).ToList();
        Assert.Equal(f1.Id(), Assert.Single(ilYa60).PieceId);
        var duJour = (await CaAsync(J, J, null)).Where(l => l.ProjetId == pid).ToList();
        Assert.Equal(-100m, duJour.Single(l => l.Type == TypesPiece.Avoir && l.MontantHT == -100m).MontantHT);
        Assert.Equal(-100m, duJour.Sum(l => l.MontantHT)); // F2 et son avoir total se compensent le même jour
        Assert.DoesNotContain(await CaAsync(J.AddDays(-90), J, Entites.Apt), l => l.ProjetId == pid);

        // ----- Créances : restes égaux à la liste des factures et à l'encours du projet ; F2 annulée absente.
        var pieces = (await PiecesAsync(Entites.Bbr)).Where(x => x.ProjetId == pid).ToList();
        var factures = pieces.Where(x => x.Type == TypesPiece.Facture).ToList();
        Assert.DoesNotContain(factures, x => x.PieceId == f2.Id());
        Assert.Contains(factures, x => x.PieceId == acompte.Id);
        foreach (var x in factures)
            Assert.Equal((await Dir.GetOk($"/api/factures/{x.PieceId}")).Nombre("reste"), x.ResteTTC);
        var encours = await AvecAsync(sp => sp.GetRequiredService<IEncoursProjet>().EncoursAsync(pid));
        Assert.Equal(encours.Reste, factures.Sum(x => x.ResteTTC));
        Assert.Equal(300m, factures.Sum(x => x.EffetsEnPortefeuille));

        // Bon de la dalle 2 non facturé : valorisé comme sa future facture (acompte déduit, TVA 20 %).
        var bon = (await Dir.GetOk($"/api/factures/preparation?projetId={pid}"))["bons"]!.AsArray().Single(b => b!.Id() == bl2.Id())!;
        var net = bon.Nombre("totalHT") - bon.Nombre("acompte");
        var pieceBon = pieces.Single(x => x.Type == TypesPiece.BonNonFacture);
        Assert.Equal((bl2.Id(), net + Math.Round(net * 0.2m, 2), (DateOnly?)null), (pieceBon.PieceId, pieceBon.ResteTTC, pieceBon.Echeance));

        // ----- Carnet : livré au prix du devis, facturé net d'avoirs, bons non facturés.
        var carnet = Assert.Single(await CarnetAsync(pid));
        Assert.Equal(f1.Nombre("totalHT") + bon.Nombre("totalHT"), carnet.LivreHT);
        Assert.Equal(acompte.NetHT + f1.Nombre("netHT") - 100m, carnet.FactureHT);
        Assert.Equal(pieceBon.ResteTTC, carnet.NonFactureTTC);
        Assert.Equal(dalles.OrderBy(x => x), carnet.DallesLivrees.OrderBy(x => x));
        Assert.Equal(Entites.Bbr, carnet.Entite);

        // ----- Règlements de la période : le virement et l'effet.
        var reglements = (await ReglementsAsync(J.AddDays(-30), J, Entites.Bbr)).Where(r => r.ProjetId == pid).ToList();
        Assert.Equal(new[] { "effet", "virement" }, reglements.Select(r => r.Mode).OrderBy(m => m));
        Assert.Equal(500m, reglements.Sum(r => r.Montant));
    }

    [FactIntegration]
    public async Task Un_cheque_retourne_impaye_est_regularise_quand_un_nouveau_reglement_solde_la_facture()
    {
        var (p, client, dalles) = await Prep.ProjetLivrableAsync(Entites.Apt);
        var pid = p.Id();
        var bl = await Prep.BonLivraisonAsync(pid, dalles, J.AddDays(-30));
        var f = await FactureAsync(pid, bl.Id(), J.AddDays(-30));
        var montant = Math.Min(f.Nombre("totalTTC"), await ACouvrirAsync(pid, dalles[0]));
        var cheque = (await PaiementAsync(pid, dalles[0], montant, "cheque", J.AddDays(-10)))["recuId"]!.GetValue<Guid>();
        await Dir.PostOk($"/api/encaissements/{cheque}/retour-impaye", new { date = J.AddDays(-5), motif = "provision insuffisante" });

        // Le chèque retourné n'est plus un règlement, la facture redevient due, le retour n'est pas régularisé.
        var retour = Assert.Single(await RetoursAsync(Entites.Apt), r => r.EncaissementId == cheque);
        Assert.Equal((client, pid, "cheque", montant, J.AddDays(-10), J.AddDays(-5), "provision insuffisante", false),
            (retour.ClientId, retour.ProjetId, retour.Mode, retour.Montant, retour.DateReglement, retour.RetourneLe, retour.Motif, retour.Regularise));
        Assert.DoesNotContain(await RetoursAsync(Entites.Bbr), r => r.EncaissementId == cheque);
        Assert.DoesNotContain(await ReglementsAsync(J.AddDays(-30), J, null), r => r.Id == cheque);
        Assert.Contains(await PiecesAsync(Entites.Apt), x => x.PieceId == f.Id() && x.ResteTTC == f.Nombre("totalTTC"));

        // Un virement couvre la dalle : la facture est soldée, la régularisation est constatée.
        await PaiementAsync(pid, dalles[0], await ACouvrirAsync(pid, dalles[0]), "virement", J);
        Assert.True(Assert.Single(await RetoursAsync(Entites.Apt), r => r.EncaissementId == cheque).Regularise);
        Assert.DoesNotContain(await PiecesAsync(null), x => x.PieceId == f.Id());
    }

    [FactIntegration]
    public async Task Les_cessions_aux_societes_du_groupe_sont_exclues_des_trois_contrats()
    {
        var fiche = await AvecAsync(sp => sp.GetRequiredService<IPartenairesLookup>().FicheGroupeAsync(CessionGroupe.Acheteur));
        Assert.NotNull(fiche);
        var groupe = fiche!;

        // Projet de BECOMAR pour la fiche AFRICA PT, livré ; facture et règlements posés en base (la fiche du groupe n'a pas forcément ses identifiants).
        var (p, _, dalles) = await Prep.ProjetLivrableAsync(Entites.Bbr, groupe.Id);
        var pid = p.Id();
        await Prep.BonLivraisonAsync(pid, dalles, J.AddDays(-3));
        var factureId = await AvecAsync(async sp =>
        {
            var db = sp.GetRequiredService<FacturationDbContext>();
            var f = new Facture
            {
                Numero = $"FAC-CS{Preparation.Lettres(5).ToUpperInvariant()}", Entite = Entites.Bbr, ProjetId = pid, ProjetCode = "T", ProjetLibelle = "T", ClientId = groupe.Id, ClientNom = groupe.Nom,
                DateFacture = J.AddDays(-2), Echeance = J.AddDays(28), Origine = "BL", TotalHT = 1000, NetHT = 1000, TauxTva = 20, Tva = 200, TotalTTC = 1200, EmisPar = "test",
                Parts = [new PartFacture { DalleId = dalles[0], MontantTTC = 1200, Reference = "D" }],
            };
            db.Factures.Add(f);
            Encaissement Reglement(bool retourne) => new()
            {
                ProjetId = pid, Entite = Entites.Bbr, ClientId = groupe.Id, ClientNom = groupe.Nom, DatePaiement = J.AddDays(-1), Mode = ModesPaiement.Cheque, Montant = 100, Reference = "C1",
                Dalles = [new PaiementDalle { DalleId = dalles[0], Montant = 100 }], SaisiPar = "test", Annule = retourne, RetourneImpaye = retourne, RetourneLe = retourne ? J : null,
            };
            db.Encaissements.AddRange(Reglement(false), Reglement(true));
            await db.SaveChangesAsync();
            return f.Id;
        });

        Assert.DoesNotContain(await CaAsync(J.AddDays(-5), J, null), l => l.ClientId == groupe.Id || l.PieceId == factureId);
        Assert.DoesNotContain(await PiecesAsync(null), x => x.ClientId == groupe.Id || x.ProjetId == pid);
        Assert.DoesNotContain(await RetoursAsync(null), r => r.ClientId == groupe.Id);
        Assert.DoesNotContain(await ReglementsAsync(J.AddDays(-5), J, null), r => r.ClientId == groupe.Id);
        Assert.Empty(await CarnetAsync(pid));
    }
}
