using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Endpoints;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>
/// Situation financière d'un projet (BUSINESS_RULES 9), sans base de données : la même pour le bloc « Situation financière » de la fiche projet
/// (<c>/api/factures/situation</c>) et pour les états de synthèse. Commandé = TTC des devis validés ; reste dû = commandé moins avoirs moins encaissé ;
/// l'encaissé déduit les remboursements et ne compte pas les effets non échus (montrés à part).
/// </summary>
public static class SituationFinanciere
{
    /// <param name="facturesImputees">Factures du projet, avoirs chargés, réglé imputé (<see cref="Imputation.Imputer"/>).</param>
    /// <param name="encaissements">Encaissements du projet (remboursements compris) ; les annulés sont ignorés.</param>
    public static SituationProjet Calculer(Guid projetId, decimal commande, IReadOnlyCollection<Facture> facturesImputees, IReadOnlyCollection<Encaissement> encaissements,
        DateOnly jour, decimal depenses = 0)
    {
        var valides = encaissements.Where(e => !e.Annule).ToList();
        return new SituationProjet(projetId, commande,
            facturesImputees.Sum(f => f.TotalTTC),
            facturesImputees.Sum(f => f.Avoirs_TTC),
            valides.Where(e => !e.EnAttente(jour)).Sum(e => e.Remboursement ? -e.Montant : e.Montant),
            valides.Where(e => e.EnAttente(jour)).Sum(e => e.Montant),
            facturesImputees.Where(f => !f.Annulee).Sum(f => Math.Max(0, f.Reste)),
            depenses);
    }
}

/// <summary>Lectures de la facturation pour les états de synthèse (décidés le 2026-12-17).</summary>
public class SyntheseFacturation(FacturationDbContext db, ISyntheseDevis devis, IPartenairesLookup partenaires, IProjetsLookup projetsLookup) : ISyntheseFacturation
{
    private static DateOnly Jour => HeureMaroc.Aujourdhui;

    public async Task<IReadOnlyList<SituationProjet>> SituationsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default)
    {
        var ids = projetIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var commandes = await devis.CommandesAsync(ids, ct);
        var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs).Where(f => ids.Contains(f.ProjetId)).ToListAsync(ct);
        var encaissements = await db.Encaissements.AsNoTracking().Where(e => ids.Contains(e.ProjetId) && !e.Annule).ToListAsync(ct);
        var depenses = await db.Depenses.AsNoTracking().Where(d => d.ProjetId != null && ids.Contains(d.ProjetId.Value) && !d.Annule)
            .GroupBy(d => d.ProjetId!.Value).Select(g => new { g.Key, Montant = g.Sum(d => d.Montant) }).ToDictionaryAsync(x => x.Key, x => x.Montant, ct);
        var parProjetF = factures.GroupBy(f => f.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        var parProjetE = encaissements.GroupBy(e => e.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        var jour = Jour;
        return ids.Select(id =>
        {
            var f = parProjetF.GetValueOrDefault(id) ?? [];
            var e = parProjetE.GetValueOrDefault(id) ?? [];
            Imputation.Imputer(f, e, jour);
            return SituationFinanciere.Calculer(id, commandes.GetValueOrDefault(id)?.TotalTTC ?? 0, f, e, jour, depenses.GetValueOrDefault(id));
        }).ToList();
    }

    public async Task<IReadOnlyList<FactureSynthese>> FacturesAsync(string? entite, CancellationToken ct = default)
    {
        var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs).Include(f => f.Lignes)
            .Where(f => string.IsNullOrEmpty(entite) || f.Entite == entite).ToListAsync(ct);
        if (factures.Count == 0) return [];
        // Le réglé s'impute par projet, sur toutes les factures du projet : les paiements des dalles suivent les dalles.
        var projets = factures.Select(f => f.ProjetId).Distinct().ToList();
        var autres = await db.Factures.AsNoTracking().Include(f => f.Avoirs)
            .Where(f => projets.Contains(f.ProjetId) && !(string.IsNullOrEmpty(entite) || f.Entite == entite)).ToListAsync(ct);
        var encaissements = await db.Encaissements.AsNoTracking().Where(e => projets.Contains(e.ProjetId) && !e.Annule).ToListAsync(ct);
        var jour = Jour;
        var parProjetE = encaissements.GroupBy(e => e.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var g in factures.Concat(autres).GroupBy(f => f.ProjetId))
            Imputation.Imputer(g.ToList(), parProjetE.GetValueOrDefault(g.Key) ?? [], jour);
        return factures.OrderBy(f => f.DateFacture).ThenBy(f => f.Numero).Select(f => new FactureSynthese(f.Id, f.Numero, f.Entite, f.ProjetId, f.ProjetCode, f.ClientId,
            f.ClientNom, f.DateFacture, f.Echeance, f.NetHT, f.TotalTTC, f.Regle, f.EffetsEnAttente,
            f.Avoirs.OrderBy(a => a.DateAvoir).Select(a => new AvoirSynthese(a.Numero, a.DateAvoir, a.MontantHT, a.TotalTTC, a.Total, a.Annule)).ToList(), f.TauxTva,
            f.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneFactureSynthese(l.DalleId, l.Libelle, l.Surface, l.PrixM2, l.MontantHT)).ToList())).ToList();
    }

    public async Task<IReadOnlyList<ReglementSynthese>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
        (await db.Encaissements.AsNoTracking()
            .Where(e => e.DatePaiement >= du && e.DatePaiement <= au && (string.IsNullOrEmpty(entite) || e.Entite == entite))
            .OrderBy(e => e.DatePaiement).ThenBy(e => e.CreatedAt).ToListAsync(ct))
            .Select(e => new ReglementSynthese(e.Id, e.Entite, e.ProjetId, e.ProjetCode, e.ClientId, e.ClientNom, e.DatePaiement, e.Mode, e.Montant, e.Reference, e.Banque,
                e.EcheanceEffet, e.NumeroRecu, e.Remboursement, e.Annule, e.RetourneImpaye, e.RetourneLe, e.MotifAnnulation, e.FactureId,
                e.Dalles.Select(d => d.DalleId).ToList()))
            .ToList();

    public async Task<IReadOnlyList<BonSynthese>> BonsAsync(string? entite, CancellationToken ct = default)
    {
        var bons = await db.BonsLivraison.AsNoTracking().Include(b => b.Lignes)
            .Where(b => string.IsNullOrEmpty(entite) || b.Entite == entite).OrderBy(b => b.DateLivraison).ThenBy(b => b.Numero).ToListAsync(ct);
        if (bons.Count == 0) return [];
        var projets = bons.Select(b => b.ProjetId).Distinct().ToList();
        var commandes = await devis.CommandesAsync(projets, ct);
        // Client du bon : celui du projet ; son exonération de TVA décide du TTC estimé, comme pour la future facture.
        var clientDe = (await projetsLookup.ProjetsAsync(projets, ct)).ToDictionary(x => x.Key, x => x.Value.ClientId);
        var fiches = await partenaires.FichesAsync(clientDe.Values.Distinct(), ct);
        return bons.Select(b =>
        {
            var commande = commandes.GetValueOrDefault(b.ProjetId);
            // Surface livrée : celle imprimée sur le bon et facturée par défaut (surface d'exécution figée à l'émission, celle de la dalle à défaut).
            var lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l =>
            {
                var p = commande is not null && commande.PrixNet.TryGetValue(l.DalleId, out var x) ? x : 0;
                var forfait = b.ParPoutres || commande?.Forfaitaire(l.DalleId) == true;
                return new LigneBonSynthese(l.DalleId, l.Reference, l.Emplacement, l.SurfaceAffichee, p, Math.Round(p * (forfait ? 1 : l.SurfaceAffichee), 2), forfait);
            }).ToList();
            var ht = lignes.Sum(l => l.MontantHT);
            var client = clientDe.GetValueOrDefault(b.ProjetId);
            var taux = fiches.GetValueOrDefault(client)?.ExonereTva == true ? 0 : FacturesEndpoints.TauxTva;
            return new BonSynthese(b.Id, b.Numero, b.Entite, b.ProjetId, client, b.DateLivraison, b.SurfaceAffichee, b.FactureId, b.Lignes.Select(l => l.DalleId).ToList(),
                ht, ht + Math.Round(ht * taux / 100m, 2), lignes);
        }).ToList();
    }

    public async Task<IReadOnlyList<DepenseSynthese>> DepensesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
        await db.Depenses.AsNoTracking()
            .Where(d => !d.Annule && d.DateDepense >= du && d.DateDepense <= au && (string.IsNullOrEmpty(entite) || d.Entite == entite))
            .OrderBy(d => d.DateDepense).ThenBy(d => d.CreatedAt)
            .Select(d => new DepenseSynthese(d.Id, d.Entite, d.DateDepense, d.Libelle, d.Categorie, d.Montant, d.Mode, d.ProjetId, d.ProjetCode, d.DalleReference))
            .ToListAsync(ct);
}

/// <summary>États de synthèse imprimés comme ceux de l'ancien logiciel (2026-12-20) : sans en-tête de société.</summary>
public class RenduPdfEtatFacturation : IRenduPdfEtat
{
    public Task<byte[]> RendreAsync(EtatPdf etat, CancellationToken ct = default) => Task.FromResult(Pdf.EtatsPdf.Generer(etat));
}
