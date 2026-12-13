using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Application;

// Ventes directes vues par l'activité commerciale (lot 3, docs/PROPOSITION_COMMERCIAL.md, section 2.4) : chiffre d'affaires, créances,
// carnet des commandes de vente et pièces des affaires. Lecture seule, cessions entre sociétés du groupe exclues (décision D18).

/// <summary>Calculs commerciaux sur les documents de vente : purs, testables sans base.</summary>
public static class CalculsVentes
{
    /// <summary>Activité des lignes de chiffre d'affaires du négoce.</summary>
    public const string ActiviteVenteDirecte = "vente_directe";

    /// <summary>Livré d'une commande en HT : quantités des bons non annulés, au prix de la ligne de commande.</summary>
    public static decimal LivreHT(DocumentVente commande, IEnumerable<DocumentVente> enfants)
    {
        var liste = enfants.ToList();
        return commande.Lignes.Sum(l => Montants.LigneHT(Avancement.Reprise(liste, TypesVente.Livraison, l.Id), l.PrixUnitaire));
    }

    /// <summary>Facturé d'une commande en HT : factures non annulées moins leurs avoirs non annulés.</summary>
    public static decimal FactureHT(IEnumerable<DocumentVente> factures, IEnumerable<DocumentVente> avoirs) =>
        factures.Where(f => f.Type == TypesVente.Facture && !f.Annule).Sum(f => f.TotalHT) - avoirs.Where(a => !a.Annule).Sum(a => a.TotalHT);

    /// <summary>Toutes les lignes de la commande sont livrées par des bons non annulés (critère « concrétisée », décision D16).</summary>
    public static bool EntierementLivree(DocumentVente commande, IEnumerable<DocumentVente> enfants)
    {
        var liste = enfants.ToList();
        return !commande.Annule && commande.Lignes.Count > 0 && commande.Lignes.All(l => Avancement.ResteALivrer(l, liste) <= 0);
    }

    /// <summary>
    /// Bons de livraison non entièrement facturés d'une commande, avec leur part non facturée. Les quantités facturées d'une ligne de commande
    /// s'imputent aux bons les plus anciens d'abord ; le reste est valorisé au prix de la ligne, TVA de la commande comprise.
    /// </summary>
    public static List<(DocumentVente Bon, decimal HT, decimal TTC)> BonsNonFactures(DocumentVente commande, IEnumerable<DocumentVente> enfants)
    {
        var liste = enfants.Where(e => !e.Annule).ToList();
        var bons = liste.Where(e => e.Type == TypesVente.Livraison).OrderBy(e => e.DateDocument).ThenBy(e => e.Numero).ToList();
        var ht = bons.ToDictionary(b => b.Id, _ => 0m);
        foreach (var ligne in commande.Lignes)
        {
            var facture = Avancement.Reprise(liste, TypesVente.Facture, ligne.Id);
            foreach (var bon in bons)
                foreach (var l in bon.Lignes.Where(x => x.SourceLigneId == ligne.Id))
                {
                    var couvert = Math.Min(facture, l.Quantite);
                    facture -= couvert;
                    var reste = l.Quantite - couvert;
                    if (reste > 0) ht[bon.Id] += Montants.LigneHT(reste, ligne.PrixUnitaire);
                }
        }
        return bons.Where(b => ht[b.Id] > 0).Select(b => (b, ht[b.Id], ht[b.Id] + Montants.TvaDe(ht[b.Id], commande.TauxTva))).ToList();
    }

    /// <summary>
    /// Retour impayé régularisé, constaté (décision D15) : la facture que couvrait le paiement retourné est soldée depuis (reste à payer nul,
    /// avoirs et nouveaux paiements compris). Une facture annulée n'est pas « soldée » : le retour reste non régularisé.
    /// </summary>
    public static bool Regularise(DocumentVente facture, IEnumerable<DocumentVente> avoirs) =>
        !facture.Annule && VentesSupport.ResteAPayer(facture, avoirs) <= 0.005m;
}

/// <summary>Clients « société du groupe » (cession entre sociétés) parmi des clients : exclus de toutes les vues commerciales (décision D18).</summary>
public static class ExclusionCessions
{
    public static async Task<HashSet<Guid>> ClientsGroupeAsync(IPartenairesLookup partenaires, IEnumerable<Guid> clients, CancellationToken ct)
    {
        var ids = clients.Distinct().ToList();
        if (ids.Count == 0) return [];
        var fiches = await partenaires.FichesAsync(ids, ct);
        return fiches.Values.Where(f => f.EntiteGroupe is not null).Select(f => f.Id).ToHashSet();
    }
}

/// <summary>Chiffre d'affaires des ventes directes : factures et avoirs non annulés, chacun à sa date, en net HT (pas d'acompte en vente directe).</summary>
public class ChiffreAffairesNegoce(NegoceDbContext db, IPartenairesLookup partenaires) : IChiffreAffairesClients
{
    public string Source => SourcesPieces.Negoce;

    public async Task<IReadOnlyList<LigneChiffreAffaires>> LignesAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var docs = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => (d.Type == TypesVente.Facture || d.Type == TypesVente.Avoir) && d.Etat != EtatsVente.Annule && d.DateDocument >= du && d.DateDocument <= au
                && (entite == null || d.Entite == entite))
            .ToListAsync(ct);
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, docs.Select(d => d.ClientId), ct);
        docs = docs.Where(d => !groupe.Contains(d.ClientId)).ToList();
        // Commande d'origine d'un avoir : celle de sa facture.
        var facturesDesAvoirs = docs.Where(d => d.Type == TypesVente.Avoir && d.ParentId != null).Select(d => d.ParentId!.Value).Distinct().ToList();
        var commandes = await db.Documents.AsNoTracking().Where(d => facturesDesAvoirs.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.ParentId, ct);
        return docs.OrderBy(d => d.DateDocument).ThenBy(d => d.Numero).Select(d =>
        {
            var avoir = d.Type == TypesVente.Avoir;
            var signe = avoir ? -1 : 1;
            var commande = avoir ? (d.ParentId is { } f ? commandes.GetValueOrDefault(f) : null) : d.ParentId;
            return new LigneChiffreAffaires(Source, avoir ? TypesPiece.Avoir : TypesPiece.Facture, d.Id, d.Numero, d.Entite, d.ClientId, d.ProjetId, commande,
                CalculsVentes.ActiviteVenteDirecte, d.DateDocument, signe * d.TotalHT, signe * d.TotalTTC);
        }).ToList();
    }
}

/// <summary>
/// Créances des ventes directes dans leur état du jour : factures au reste dû positif, bons non facturés, chèques et effets retournés impayés,
/// paiements. Les effets du négoce n'ont pas d'échéance : ils comptent comme encaissés dès leur réception (aucun effet en portefeuille).
/// </summary>
public class CreancesNegoce(NegoceDbContext db, IPartenairesLookup partenaires) : ICreancesClients
{
    public string Source => SourcesPieces.Negoce;

    public async Task<IReadOnlyList<PieceOuverte>> PiecesOuvertesAsync(string? entite, CancellationToken ct = default)
    {
        var factures = await db.Documents.AsNoTracking().Include(d => d.Lignes).Include(d => d.Paiements)
            .Where(d => d.Type == TypesVente.Facture && d.Etat != EtatsVente.Annule && (entite == null || d.Entite == entite)).AsSplitQuery().ToListAsync(ct);
        var commandes = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.Type == TypesVente.Commande && d.Etat != EtatsVente.Annule && (entite == null || d.Entite == entite)).ToListAsync(ct);
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, factures.Select(f => f.ClientId).Concat(commandes.Select(c => c.ClientId)), ct);
        factures = factures.Where(f => !groupe.Contains(f.ClientId)).ToList();
        commandes = commandes.Where(c => !groupe.Contains(c.ClientId)).ToList();

        var ids = factures.Select(f => f.Id).ToList();
        var avoirs = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.Type == TypesVente.Avoir && d.Etat != EtatsVente.Annule && d.ParentId != null && ids.Contains(d.ParentId.Value)).ToListAsync(ct);
        var pieces = new List<PieceOuverte>();
        foreach (var f in factures)
        {
            var reste = Montants.Arrondir(VentesSupport.ResteAPayer(f, avoirs.Where(a => a.ParentId == f.Id)));
            if (reste > 0) pieces.Add(new PieceOuverte(Source, TypesPiece.Facture, f.Id, f.Numero, f.Entite, f.ClientId, f.ProjetId, f.DateDocument, f.Echeance, reste, 0));
        }
        var commandeIds = commandes.Select(c => c.Id).ToList();
        var enfants = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.ParentId != null && commandeIds.Contains(d.ParentId.Value) && d.Etat != EtatsVente.Annule && (d.Type == TypesVente.Livraison || d.Type == TypesVente.Facture))
            .ToListAsync(ct);
        foreach (var c in commandes)
            foreach (var (bon, _, ttc) in CalculsVentes.BonsNonFactures(c, enfants.Where(e => e.ParentId == c.Id)))
                pieces.Add(new PieceOuverte(Source, TypesPiece.BonNonFacture, bon.Id, bon.Numero, bon.Entite, bon.ClientId, bon.ProjetId, bon.DateDocument, null, ttc, 0));
        return pieces;
    }

    public async Task<IReadOnlyList<RetourImpaye>> RetoursImpayesAsync(string? entite, CancellationToken ct = default)
    {
        var retours = await db.PaiementsClient.AsNoTracking().Where(p => p.RetourneImpaye && (entite == null || p.Entite == entite)).ToListAsync(ct);
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, retours.Select(r => r.ClientId), ct);
        retours = retours.Where(r => !groupe.Contains(r.ClientId)).ToList();
        var ids = retours.Select(r => r.FactureId).Distinct().ToList();
        var factures = await db.Documents.AsNoTracking().Include(d => d.Lignes).Include(d => d.Paiements).Where(d => ids.Contains(d.Id)).AsSplitQuery().ToDictionaryAsync(d => d.Id, ct);
        var avoirs = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.Type == TypesVente.Avoir && d.ParentId != null && ids.Contains(d.ParentId.Value)).ToListAsync(ct);
        return retours.OrderBy(r => r.RetourneLe).Select(r =>
        {
            var f = factures.GetValueOrDefault(r.FactureId);
            var regularise = f is not null && CalculsVentes.Regularise(f, avoirs.Where(a => a.ParentId == f.Id));
            return new RetourImpaye(Source, r.Id, r.Entite, r.ClientId, f?.ProjetId, r.Mode, r.Reference, r.Montant, r.DatePaiement, r.RetourneLe ?? r.DatePaiement,
                r.MotifAnnulation, regularise);
        }).ToList();
    }

    public async Task<IReadOnlyList<ReglementClient>> ReglementsAsync(DateOnly du, DateOnly au, string? entite, CancellationToken ct = default)
    {
        var liste = await (from p in db.PaiementsClient.AsNoTracking()
                           join d in db.Documents.AsNoTracking() on p.FactureId equals d.Id
                           where !p.Annule && p.DatePaiement >= du && p.DatePaiement <= au && (entite == null || p.Entite == entite)
                           select new { p, d.ProjetId }).ToListAsync(ct);
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, liste.Select(x => x.p.ClientId), ct);
        return liste.Where(x => !groupe.Contains(x.p.ClientId)).OrderBy(x => x.p.DatePaiement)
            .Select(x => new ReglementClient(Source, x.p.Id, x.p.Entite, x.p.ClientId, x.ProjetId, x.p.DatePaiement, x.p.Mode, x.p.Montant)).ToList();
    }
}

/// <summary>Commandes de vente avec leur avancement en HT, pour le carnet des affaires (commande créée avec ou sans devis).</summary>
public class CarnetVentesNegoce(NegoceDbContext db, IPartenairesLookup partenaires) : ICarnetVentes
{
    public async Task<IReadOnlyList<CommandeVenteResume>> CommandesAsync(IReadOnlyCollection<Guid>? commandeIds, Guid? clientId, string? entite, CancellationToken ct = default)
    {
        var q = db.Documents.AsNoTracking().Include(d => d.Lignes).Where(d => d.Type == TypesVente.Commande);
        if (commandeIds is not null) { var ids = commandeIds.ToList(); q = q.Where(d => ids.Contains(d.Id)); }
        else
        {
            if (clientId is { } c) q = q.Where(d => d.ClientId == c);
            if (!string.IsNullOrEmpty(entite)) q = q.Where(d => d.Entite == entite);
        }
        var commandes = await q.ToListAsync(ct);
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, commandes.Select(d => d.ClientId), ct);
        commandes = commandes.Where(d => !groupe.Contains(d.ClientId)).ToList();
        var cids = commandes.Select(d => d.Id).ToList();
        var enfants = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.ParentId != null && cids.Contains(d.ParentId.Value) && d.Etat != EtatsVente.Annule && (d.Type == TypesVente.Livraison || d.Type == TypesVente.Facture))
            .ToListAsync(ct);
        var fids = enfants.Where(e => e.Type == TypesVente.Facture).Select(e => e.Id).ToList();
        var avoirs = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => d.Type == TypesVente.Avoir && d.Etat != EtatsVente.Annule && d.ParentId != null && fids.Contains(d.ParentId.Value)).ToListAsync(ct);
        return commandes.OrderBy(d => d.DateDocument).ThenBy(d => d.Numero).Select(d =>
        {
            var siens = enfants.Where(e => e.ParentId == d.Id).ToList();
            var sesFactures = siens.Where(e => e.Type == TypesVente.Facture).Select(e => e.Id).ToHashSet();
            return new CommandeVenteResume(d.Id, d.Numero, d.Entite, d.ClientId, d.ProjetId, d.ParentId, d.DateDocument, d.Etat, d.TotalHT,
                CalculsVentes.LivreHT(d, siens), CalculsVentes.FactureHT(siens, avoirs.Where(a => sesFactures.Contains(a.ParentId!.Value))), CalculsVentes.EntierementLivree(d, siens));
        }).ToList();
    }
}

/// <summary>
/// Devis et commandes de vente liés aux affaires. Un devis de vente n'a pas d'état « envoyé » : sa signature en tient lieu (réserve L5) ;
/// il est « validé » quand il devient commande. Une commande est validée à sa création.
/// </summary>
public class PiecesAffaireNegoce(NegoceDbContext db, IPartenairesLookup partenaires) : IPiecesAffaire
{
    public string Source => SourcesPieces.Negoce;

    public async Task<IReadOnlyList<PieceAffaire>> PiecesAsync(IReadOnlyCollection<Guid> cibles, CancellationToken ct = default)
    {
        var ids = cibles.Distinct().ToList();
        if (ids.Count == 0) return [];
        // Les pièces demandées, puis les commandes issues des devis demandés.
        var docs = await db.Documents.AsNoTracking().Include(d => d.Lignes)
            .Where(d => (d.Type == TypesVente.Devis || d.Type == TypesVente.Commande) && (ids.Contains(d.Id) || (d.Type == TypesVente.Commande && d.ParentId != null && ids.Contains(d.ParentId.Value))))
            .ToListAsync(ct);
        var groupe = await ExclusionCessions.ClientsGroupeAsync(partenaires, docs.Select(d => d.ClientId), ct);
        docs = docs.Where(d => !groupe.Contains(d.ClientId)).ToList();
        // Validation d'un devis : création de sa commande (la plus récente non annulée, sinon la plus récente).
        var devisIds = docs.Where(d => d.Type == TypesVente.Devis).Select(d => d.Id).ToList();
        var commandesDesDevis = await db.Documents.AsNoTracking().Where(d => d.Type == TypesVente.Commande && d.ParentId != null && devisIds.Contains(d.ParentId.Value))
            .Select(d => new { DevisId = d.ParentId!.Value, d.CreatedAt, d.Etat }).ToListAsync(ct);
        return docs.OrderBy(d => d.CreatedAt).Select(d =>
        {
            if (d.Type == TypesVente.Devis)
            {
                var validation = d.Etat == EtatsVente.Accepte
                    ? commandesDesDevis.Where(c => c.DevisId == d.Id).OrderBy(c => c.Etat == EtatsVente.Annule).ThenByDescending(c => c.CreatedAt).Select(c => (DateTime?)c.CreatedAt).FirstOrDefault()
                    : null;
                return new PieceAffaire(Source, TypesPiece.DevisVente, d.Id, d.Id, d.Numero, 1, d.Etat, d.Entite, d.ClientId, d.TotalHT, d.TotalTTC, d.SigneLe, validation);
            }
            return new PieceAffaire(Source, TypesPiece.CommandeVente, d.Id, d.ParentId ?? d.Id, d.Numero, 1, d.Etat, d.Entite, d.ClientId, d.TotalHT, d.TotalTTC, null, d.CreatedAt);
        }).ToList();
    }

    /// <summary>Devis de vente du client chez la société, ni refusés ni annulés, lus comme <see cref="PiecesAsync"/> (candidats au lien d'une affaire).</summary>
    public async Task<IReadOnlyList<PieceAffaire>> DevisDuClientAsync(Guid clientId, string entite, CancellationToken ct = default)
    {
        var ids = await db.Documents.AsNoTracking()
            .Where(d => d.Type == TypesVente.Devis && d.ClientId == clientId && d.Entite == entite && d.Etat != EtatsVente.Refuse && d.Etat != EtatsVente.Annule)
            .Select(d => d.Id).ToListAsync(ct);
        return (await PiecesAsync(ids, ct)).Where(p => p.Type == TypesPiece.DevisVente).ToList();
    }
}

/// <summary>
/// Signale à l'activité commerciale un changement d'une pièce de vente (devis signé, commande créée, annulée ou supprimée, livraison).
/// Appelé après l'enregistrement ; une panne est journalisée et n'interrompt jamais l'action de l'utilisateur (réserve L10).
/// </summary>
public class SuiviVentes(IEnumerable<ISuiviAffaires> suivis, ILogger<SuiviVentes> journal)
{
    public async Task SignalerAsync(string type, Guid? cibleId, Guid pieceId, string evenement)
    {
        var e = new EvenementPiece(SourcesPieces.Negoce, type, cibleId, pieceId, evenement);
        foreach (var s in suivis)
        {
            try { await s.PieceChangeeAsync(e, CancellationToken.None); }
            catch (Exception ex) { journal.LogError(ex, "Suivi des affaires en échec pour {Type} {Piece} ({Evenement}).", type, pieceId, evenement); }
        }
    }

    /// <summary>Événement d'un devis de vente (la cible est le devis lui-même).</summary>
    public Task DevisAsync(DocumentVente devis, string evenement) => SignalerAsync(TypesPiece.DevisVente, devis.Id, devis.Id, evenement);

    /// <summary>Événement d'une commande de vente (la cible est son devis d'origine, nulle pour une commande sans devis).</summary>
    public Task CommandeAsync(DocumentVente commande, string evenement) => SignalerAsync(TypesPiece.CommandeVente, commande.ParentId, commande.Id, evenement);
}
