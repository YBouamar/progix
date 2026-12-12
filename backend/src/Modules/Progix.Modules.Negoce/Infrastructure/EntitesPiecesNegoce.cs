using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Infrastructure;

/// <summary>Société des pièces des ventes directes et des achats ouvertes par leur identifiant (contrôle des comptes limités à une société).</summary>
public class EntitesPiecesNegoce(NegoceDbContext db) : IEntitesPieces
{
    /// <summary>Cibles de fichiers déposés sans chemin propre : facture et paiement d'un fournisseur, de la société de leur commande d'achat.</summary>
    public const string FactureFournisseur = "cible:facture-fournisseur", PaiementFournisseur = "cible:paiement-fournisseur";

    public Task<string?> EntiteAsync(string famille, Guid id, CancellationToken ct = default) => famille switch
    {
        // Devis, commandes de vente, bons de livraison, factures et avoirs : une seule table de documents de vente.
        "negoce/devis" or "negoce/commandes" or "negoce/livraisons" or "negoce/factures" or "negoce/avoirs" =>
            db.Documents.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        "negoce/encaissements" => db.PaiementsClient.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        // Commande d'achat, avec ses réceptions, factures et paiements fournisseur.
        "negoce/achats" => db.CommandesAchat.AsNoTracking().Where(x => x.Id == id).Select(x => (string?)x.Entite).FirstOrDefaultAsync(ct),
        FactureFournisseur => (
            from f in db.FacturesFournisseur.AsNoTracking() join c in db.CommandesAchat.AsNoTracking() on f.CommandeId equals c.Id
            where f.Id == id select (string?)c.Entite).FirstOrDefaultAsync(ct),
        PaiementFournisseur => (
            from x in db.PaiementsFournisseur.AsNoTracking() join c in db.CommandesAchat.AsNoTracking() on x.CommandeId equals c.Id
            where x.Id == id select (string?)c.Entite).FirstOrDefaultAsync(ct),
        _ => Task.FromResult<string?>(null),
    };
}
