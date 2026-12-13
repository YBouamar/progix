using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>
/// Pièces du recouvrement de la post-tension et des autres activités (activité commerciale, lot 2), dans leur état du jour (décision D14).
/// Le reste d'une facture est celui de <see cref="Imputation.Imputer"/> : le même que <see cref="IEncoursProjet"/> et que la liste des factures.
/// Cessions entre sociétés du groupe exclues (décision D18).
/// </summary>
public class CreancesFacturation(FacturationDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, IDevisLookup devis) : ICreancesClients
{
    public string Source => SourcesPieces.Projets;

    private static DateOnly Jour => DateOnly.FromDateTime(DateTime.UtcNow);

    public async Task<IReadOnlyList<PieceOuverte>> PiecesOuvertesAsync(string? entite, CancellationToken ct = default)
    {
        var exclus = await ClientsGroupe.IdsAsync(partenaires, ct);
        var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs)
            .Where(f => string.IsNullOrEmpty(entite) || f.Entite == entite).ToListAsync(ct);
        // Imputation par projet, toutes factures du projet chargées (ordre d'imputation respecté).
        await db.ImputerAsync(factures, ct);
        var pieces = CalculCreances.FacturesOuvertes(factures, exclus);

        // Bons non facturés : valorisés comme la facture qui les reprendra.
        var bons = await db.BonsLivraison.AsNoTracking().Include(b => b.Lignes)
            .Where(b => b.FactureId == null && (string.IsNullOrEmpty(entite) || b.Entite == entite)).ToListAsync(ct);
        if (bons.Count == 0) return pieces;
        var idsProjets = bons.Select(b => b.ProjetId).Distinct().ToList();
        var infos = await projets.ProjetsAsync(idsProjets, ct);
        var fiches = await partenaires.FichesAsync(infos.Values.Select(p => p.ClientId).Distinct(), ct);
        var acomptes = await db.Factures.AsNoTracking().Include(f => f.Avoirs)
            .Where(f => idsProjets.Contains(f.ProjetId) && f.Type == TypesFacture.Acompte).ToListAsync(ct);
        foreach (var groupe in bons.GroupBy(b => b.ProjetId))
        {
            if (infos.GetValueOrDefault(groupe.Key) is not { } p || exclus.Contains(p.ClientId)) continue;
            var valides = await devis.ValidesAsync(p.Id, ct);
            var pct = ValorisationBons.Acomptes(acomptes.Where(f => f.ProjetId == p.Id));
            var exonere = fiches.GetValueOrDefault(p.ClientId)?.ExonereTva ?? false;
            foreach (var b in groupe)
            {
                var ttc = ValorisationBons.NonFactureTtc(b, valides, pct, exonere);
                if (ttc > 0)
                    pieces.Add(new PieceOuverte(SourcesPieces.Projets, TypesPiece.BonNonFacture, b.Id, b.Numero, b.Entite, p.ClientId, p.Id, b.DateLivraison, null, ttc, 0));
            }
        }
        return pieces;
    }

    public async Task<IReadOnlyList<RetourImpaye>> RetoursImpayesAsync(string? entite, CancellationToken ct = default)
    {
        var exclus = await ClientsGroupe.IdsAsync(partenaires, ct);
        var retours = (await db.Encaissements.AsNoTracking()
            .Where(e => e.RetourneImpaye && (string.IsNullOrEmpty(entite) || e.Entite == entite)).ToListAsync(ct))
            .Where(e => !exclus.Contains(e.ClientId)).ToList();
        if (retours.Count == 0) return [];
        var idsProjets = retours.Select(e => e.ProjetId).Distinct().ToList();
        var factures = await db.Factures.AsNoTracking().Include(f => f.Avoirs).Where(f => idsProjets.Contains(f.ProjetId)).ToListAsync(ct);
        var encaissements = await db.Encaissements.AsNoTracking().Where(e => idsProjets.Contains(e.ProjetId)).ToListAsync(ct);
        Imputation.Imputer(factures, encaissements, Jour);
        return retours.Select(e => new RetourImpaye(SourcesPieces.Projets, e.Id, e.Entite, e.ClientId, e.ProjetId, e.Mode, e.Reference, e.Montant, e.DatePaiement,
                e.RetourneLe ?? DateOnly.FromDateTime(e.AnnuleLe ?? e.CreatedAt), CalculCreances.Motif(e.MotifAnnulation),
                CalculCreances.Regularise(e, factures.Where(f => f.ProjetId == e.ProjetId).ToList(), encaissements.Where(x => x.ProjetId == e.ProjetId).ToList(), Jour)))
            .OrderByDescending(r => r.RetourneLe).ToList();
    }

    public async Task<IReadOnlyList<ReglementClient>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var exclus = await ClientsGroupe.IdsAsync(partenaires, ct);
        var reglements = await db.Encaissements.AsNoTracking()
            .Where(e => !e.Annule && !e.Remboursement && e.DatePaiement >= du && e.DatePaiement <= au && (string.IsNullOrEmpty(entite) || e.Entite == entite))
            .OrderBy(e => e.DatePaiement).ThenBy(e => e.CreatedAt).ToListAsync(ct);
        return reglements.Where(e => !exclus.Contains(e.ClientId))
            .Select(e => new ReglementClient(SourcesPieces.Projets, e.Id, e.Entite, e.ClientId, e.ProjetId, e.DatePaiement, e.Mode, e.Montant, e.EcheanceEffet)).ToList();
    }
}

/// <summary>Règles du recouvrement lu dans la facturation, sans base de données (testables).</summary>
internal static class CalculCreances
{
    /// <summary>
    /// Factures au reste dû positif, après imputation (<see cref="Imputation.Imputer"/>) : reste = facturé moins avoirs moins réglé ; les effets non échus
    /// restent dus et sont montrés à part (« dont effets en portefeuille »). Un trop-perçu (reste négatif) et une facture annulée n'apparaissent pas.
    /// </summary>
    public static List<PieceOuverte> FacturesOuvertes(IEnumerable<Facture> facturesImputees, IReadOnlySet<Guid> clientsExclus) =>
        facturesImputees.Where(f => !f.Annulee && f.Reste > 0 && !clientsExclus.Contains(f.ClientId))
            .OrderBy(f => f.DateFacture).ThenBy(f => f.Numero)
            .Select(f => new PieceOuverte(SourcesPieces.Projets, TypesPiece.Facture, f.Id, f.Numero, f.Entite, f.ClientId, f.ProjetId, f.DateFacture, f.Echeance,
                f.Reste, Math.Min(f.EffetsEnAttente, f.Reste)))
            .ToList();

    /// <summary>
    /// Régularisation constatée d'un chèque ou d'un effet retourné impayé (décision D15), dalle par dalle de sa ventilation :
    /// une dalle facturée est régularisée quand toutes ses factures non annulées sont soldées (reste nul ou négatif, un effet non échu ne solde pas) ;
    /// une dalle pas encore facturée (paiement d'avance) l'est quand des règlements reçus depuis le retour, encaissés, couvrent la part retournée.
    /// Un ancien règlement non ventilé suit sa facture (soldée ou annulée).
    /// </summary>
    public static bool Regularise(Encaissement retour, IReadOnlyCollection<Facture> facturesImputeesProjet, IReadOnlyCollection<Encaissement> encaissementsProjet, DateOnly jour)
    {
        if (retour.Dalles.Count == 0)
            return facturesImputeesProjet.FirstOrDefault(f => f.Id == retour.FactureId) is { } ancienne && (ancienne.Annulee || ancienne.Reste <= 0);
        var depuis = retour.RetourneLe ?? retour.DatePaiement;
        var nouveaux = encaissementsProjet.Where(e => e.Id != retour.Id && !e.Annule && !e.Remboursement && !e.EnAttente(jour) && e.DatePaiement >= depuis).ToList();
        foreach (var part in retour.Dalles.GroupBy(d => d.DalleId))
        {
            var facturesDalle = facturesImputeesProjet.Where(f => !f.Annulee && f.Parts.Any(p => p.DalleId == part.Key)).ToList();
            if (facturesDalle.Count > 0)
            {
                if (facturesDalle.Any(f => f.Reste > 0)) return false;
                continue;
            }
            var remplace = nouveaux.SelectMany(e => e.Dalles).Where(d => d.DalleId == part.Key).Sum(d => d.Montant);
            if (remplace < part.Sum(d => d.Montant)) return false;
        }
        return true;
    }

    /// <summary>Motif saisi au retour, sans le préfixe « Chèque retourné impayé le jj/mm/aaaa : » posé par l'enregistrement.</summary>
    public static string? Motif(string? motifAnnulation)
    {
        if (string.IsNullOrWhiteSpace(motifAnnulation)) return null;
        var i = motifAnnulation.IndexOf(" : ", StringComparison.Ordinal);
        return i >= 0 && motifAnnulation.Contains("retourné impayé", StringComparison.Ordinal) ? motifAnnulation[(i + 3)..].Trim() : motifAnnulation.Trim();
    }
}
