using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Infrastructure;

/// <summary>Les pièces de facturation remontent à leur projet. Une dépense de l'entité n'en a pas.</summary>
public class LiensDesPiecesFacturation(FacturationDbContext db) : ILienProjet
{
    private const string Contrat = "contrat", Courrier = "courrier", Facture = "facture", Avoir = "avoir", Encaissement = "encaissement", Livraison = "livraison", Depense = "depense";

    public IReadOnlyCollection<string> Genres { get; } = [Contrat, Courrier, Facture, Avoir, Encaissement, Livraison, Depense, FichiersContratSigne.Nom, FichiersJustificatifPaiement.Nom];

    public async Task<(string Genre, Guid Id)?> RemonterAsync(string genre, Guid id, CancellationToken ct = default)
    {
        if (genre == FichiersContratSigne.Nom) return (Contrat, id);
        if (genre == FichiersJustificatifPaiement.Nom) return (Encaissement, id);
        var projet = await (genre switch
        {
            Contrat => db.Contrats.Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId),
            Courrier => db.Courriers.Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId),
            Facture => db.Factures.Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId),
            Avoir => db.Avoirs.Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId),
            Encaissement => db.Encaissements.Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId),
            Livraison => db.BonsLivraison.Where(x => x.Id == id).Select(x => (Guid?)x.ProjetId),
            _ => db.Depenses.Where(x => x.Id == id).Select(x => x.ProjetId),
        }).FirstOrDefaultAsync(ct);
        return projet is Guid p ? (PerimetreIngenieur.Projet, p) : null;
    }
}
