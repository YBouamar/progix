using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Application;

/// <summary>
/// Reflet chez l'acheteur des pièces de cession émises par le vendeur (lot 2 BECOMAR) : commande d'achat, réception et entrée en stock au prix de cession.
/// Ajoute au contexte sans enregistrer : la pièce du vendeur et son reflet s'enregistrent ensemble ou pas du tout.
/// </summary>
public class CessionsGroupe(NegoceDbContext db, GestionStock stock, Numeros numeros, IPartenairesLookup partenaires)
{
    public async Task<bool> EstCessionAsync(DocumentVente vente, CancellationToken ct = default) =>
        vente.Entite == CessionGroupe.Vendeur && Cession.Est(vente.Entite, (await partenaires.FichesAsync([vente.ClientId], ct)).GetValueOrDefault(vente.ClientId)?.EntiteGroupe);

    /// <summary>Contrôle avant numérotation du bon de livraison, pour ne pas consommer de numéro sur un refus : la fiche fournisseur du vendeur doit exister.</summary>
    public async Task<string?> VerifierAsync(DocumentVente commande, CancellationToken ct = default) =>
        await EstCessionAsync(commande, ct) && !await db.Fournisseurs.AnyAsync(f => f.EntiteGroupe == CessionGroupe.Vendeur, ct)
            ? $"La fiche fournisseur {Entites.Labels[CessionGroupe.Vendeur]} est introuvable : relancez l'application pour la recréer."
            : null;

    /// <summary>Bon de livraison du vendeur : crée au besoin la commande d'achat de l'acheteur, puis la réception qui fait entrer les articles dans son stock.</summary>
    public async Task<string?> RecevoirAsync(DocumentVente commande, DocumentVente livraison, string par, CancellationToken ct = default)
    {
        if (!await EstCessionAsync(commande, ct)) return null;
        var achat = await db.CommandesAchat.Include(c => c.Lignes).FirstOrDefaultAsync(c => c.CessionCommandeId == commande.Id && !c.Annule, ct);
        if (achat is null)
        {
            var vendeur = await db.Fournisseurs.AsNoTracking().FirstOrDefaultAsync(f => f.EntiteGroupe == CessionGroupe.Vendeur, ct);
            if (vendeur is null) return $"La fiche fournisseur {Entites.Labels[CessionGroupe.Vendeur]} est introuvable : relancez l'application pour la recréer.";
            achat = new CommandeAchat
            {
                Entite = CessionGroupe.Acheteur, FournisseurId = vendeur.Id, FournisseurNom = vendeur.Nom, DateCommande = commande.DateDocument, CreePar = par,
                CessionCommandeId = commande.Id, CessionCommandeNumero = commande.Numero, Lignes = Cession.LignesAchat(commande),
            };
            achat.Numero = await numeros.CommandeAchatAsync(achat.Entite, achat.DateCommande.Year, ct);
            db.CommandesAchat.Add(achat);
        }
        var (recues, refus) = Cession.Recues(achat, livraison);
        if (recues is null) return refus;
        var reception = new ReceptionAchat
        {
            CommandeId = achat.Id, DateReception = livraison.DateDocument, Par = par, CessionLivraisonId = livraison.Id, CessionLivraisonNumero = livraison.Numero,
        };
        foreach (var (ligne, quantite) in recues)
        {
            var article = await db.Articles.FirstAsync(a => a.Id == ligne.ArticleId, ct);
            var (m, motif) = await stock.EnregistrerAsync(article, achat.Entite, TypesMouvement.Entree, quantite, ligne.PrixUnitaire, livraison.DateDocument,
                $"Réception {achat.Numero} (cession, BL {livraison.Numero})", par, "reception", reception.Id, achat.Numero, ct);
            if (m is null) return $"« {ligne.Designation} », stock {Entites.Labels[achat.Entite]} : {motif}";
            ligne.QuantiteRecue += quantite;
            reception.Lignes.Add(new LigneReception { ReceptionId = reception.Id, LigneAchatId = ligne.Id, ArticleId = ligne.ArticleId, Quantite = quantite });
        }
        db.Receptions.Add(reception);
        return null;
    }

    /// <summary>Annulation du bon de livraison du vendeur : la réception s'annule et les articles ressortent du stock de l'acheteur, s'ils y sont encore.</summary>
    public async Task<string?> AnnulerLivraisonAsync(DocumentVente livraison, string motif, string par, CancellationToken ct = default)
    {
        var reception = await db.Receptions.Include(r => r.Lignes).FirstOrDefaultAsync(r => r.CessionLivraisonId == livraison.Id && !r.Annule, ct);
        if (reception is null) return null;
        var achat = await db.CommandesAchat.Include(c => c.Lignes).FirstAsync(c => c.Id == reception.CommandeId, ct);
        foreach (var l in reception.Lignes)
        {
            var ligne = achat.Lignes.First(a => a.Id == l.LigneAchatId);
            var article = await db.Articles.FirstAsync(a => a.Id == l.ArticleId, ct);
            var enStock = await stock.StockAsync(article.Id, achat.Entite, ct);
            var (m, _) = await stock.EnregistrerAsync(article, achat.Entite, TypesMouvement.Correction, -l.Quantite, null, DateOnly.FromDateTime(DateTime.Today),
                $"Annulation de la cession, BL {livraison.Numero}", par, "reception", reception.Id, achat.Numero, ct);
            if (m is null)
                return $"« {ligne.Designation} » : {l.Quantite:0.####} {ligne.Unite} à reprendre du stock de {Entites.Labels[achat.Entite]}, qui n'en a plus que {enStock:0.####}. La livraison ne peut pas être annulée.";
            ligne.QuantiteRecue -= l.Quantite;
        }
        reception.Annule = true; reception.MotifAnnulation = motif; reception.AnnulePar = par; reception.AnnuleLe = DateTime.UtcNow;
        return null;
    }

    /// <summary>Commande d'achat de cession où porter la facture du vendeur ; contrôlé avant la numérotation de la facture. Null si ce n'est pas une cession.</summary>
    public async Task<(CommandeAchat? Achat, string? Refus)> AchatAFacturerAsync(DocumentVente commande, CancellationToken ct = default)
    {
        if (!await EstCessionAsync(commande, ct)) return (null, null);
        var achat = await db.CommandesAchat.FirstOrDefaultAsync(c => c.CessionCommandeId == commande.Id && !c.Annule, ct);
        return achat is null ? (null, $"La commande d'achat de cession de {Entites.Labels[CessionGroupe.Acheteur]} est introuvable : livrez avant de facturer.") : (achat, null);
    }

    /// <summary>Facture du vendeur : la facture fournisseur de l'acheteur reprend son numéro, sa date et son montant TTC, et reste à payer.</summary>
    public void Facturer(CommandeAchat achat, DocumentVente facture, string par) =>
        db.FacturesFournisseur.Add(new FactureFournisseur
        {
            CommandeId = achat.Id, NumeroFournisseur = facture.Numero, DateFacture = facture.DateDocument, MontantTTC = facture.TotalTTC, Par = par, CessionFactureId = facture.Id,
        });

    /// <summary>Annulation de la facture du vendeur : sa facture fournisseur est supprimée chez l'acheteur, sauf si un paiement la couvre déjà.</summary>
    public async Task<string?> AnnulerFactureAsync(DocumentVente facture, CancellationToken ct = default)
    {
        var reflet = await db.FacturesFournisseur.FirstOrDefaultAsync(f => f.CessionFactureId == facture.Id, ct);
        if (reflet is null) return null;
        var achat = await db.CommandesAchat.Include(c => c.Factures).Include(c => c.Paiements).FirstAsync(c => c.Id == reflet.CommandeId, ct);
        if (Cession.RefusAnnulationFacture(achat, reflet) is { } refus) return refus;
        db.FacturesFournisseur.Remove(reflet);
        return null;
    }

    /// <summary>Annulation de la commande du vendeur : sa commande d'achat de cession s'annule aussi (aucune réception active, aucun paiement).</summary>
    public async Task<string?> AnnulerCommandeAsync(DocumentVente commande, string motif, string par, CancellationToken ct = default)
    {
        var achat = await db.CommandesAchat.Include(c => c.Receptions).Include(c => c.Paiements).FirstOrDefaultAsync(c => c.CessionCommandeId == commande.Id && !c.Annule, ct);
        if (achat is null) return null;
        if (achat.Paiements.Any(p => !p.Annule)) return $"La commande d'achat {achat.Numero} de {Entites.Labels[achat.Entite]} a des paiements : annulez-les d'abord.";
        if (achat.Receptions.Any(r => !r.Annule)) return $"La commande d'achat {achat.Numero} a encore des réceptions : annulez d'abord les bons de livraison.";
        achat.Annule = true; achat.MotifAnnulation = motif; achat.AnnulePar = par; achat.AnnuleLe = DateTime.UtcNow;
        return null;
    }
}
