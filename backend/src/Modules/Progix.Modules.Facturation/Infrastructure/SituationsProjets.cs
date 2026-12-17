using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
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
    /// <param name="encaissements">Encaissements non annulés du projet (remboursements compris).</param>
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

/// <summary>Situations financières de plusieurs projets et dépenses d'une période, pour les états de synthèse (décidés le 2026-12-17).</summary>
public class SituationsProjetsFacturation(FacturationDbContext db, IDevisLookup devis) : ISituationsProjets
{
    public async Task<IReadOnlyList<SituationProjet>> SituationsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default)
    {
        var ids = projetIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var jour = DateOnly.FromDateTime(DateTime.UtcNow);
        var commandes = await devis.ValidesParProjetsAsync(ids, ct);
        var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs).Where(f => ids.Contains(f.ProjetId)).ToListAsync(ct);
        var encaissements = await db.Encaissements.AsNoTracking().Where(e => ids.Contains(e.ProjetId) && !e.Annule).ToListAsync(ct);
        var depenses = await db.Depenses.AsNoTracking().Where(d => d.ProjetId != null && ids.Contains(d.ProjetId.Value) && !d.Annule)
            .GroupBy(d => d.ProjetId!.Value).Select(g => new { g.Key, Montant = g.Sum(d => d.Montant) }).ToDictionaryAsync(x => x.Key, x => x.Montant, ct);
        var parProjetF = factures.GroupBy(f => f.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        var parProjetE = encaissements.GroupBy(e => e.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        return ids.Select(id =>
        {
            var f = parProjetF.GetValueOrDefault(id) ?? [];
            var e = parProjetE.GetValueOrDefault(id) ?? [];
            Imputation.Imputer(f, e, jour);
            return SituationFinanciere.Calculer(id, commandes.GetValueOrDefault(id)?.TotalTTC ?? 0, f, e, jour, depenses.GetValueOrDefault(id));
        }).ToList();
    }

    public async Task<IReadOnlyList<DepenseSynthese>> DepensesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default) =>
        await db.Depenses.AsNoTracking()
            .Where(d => !d.Annule && d.DateDepense >= du && d.DateDepense <= au && (string.IsNullOrEmpty(entite) || d.Entite == entite))
            .OrderBy(d => d.DateDepense).ThenBy(d => d.CreatedAt)
            .Select(d => new DepenseSynthese(d.Id, d.Entite, d.DateDepense, d.Libelle, d.Categorie, d.Montant, d.Mode, d.ProjetId, d.ProjetCode, d.DalleReference))
            .ToListAsync(ct);
}

/// <summary>États de synthèse imprimés dans la charte des PDF : en-tête de la société filtrée, sinon en-tête PROGIX.</summary>
public class RenduPdfEtatFacturation(FacturationDbContext db) : IRenduPdfEtat
{
    public async Task<byte[]> RendreAsync(EtatPdf etat, CancellationToken ct = default)
    {
        var e = etat.Entite is null ? null : await db.Entites.AsNoTracking().FirstOrDefaultAsync(x => x.Code == etat.Entite, ct);
        return Pdf.EtatsPdf.Generer(etat, e);
    }
}
