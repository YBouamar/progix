using Progix.Modules.Devis.Endpoints;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>Devis brouillon ouvert par la validation d'une demande de devis (décidé le 2026-12-14) : mêmes règles qu'une création à l'écran.</summary>
public class DevisCreation(DevisDbContext db, IProjetsLookup projets, IPartenairesLookup partenaires, SynchroIngenieurDevis synchro) : IDevisCreation
{
    public async Task<DevisCree> CreerBrouillonAsync(Guid projetId, string par, CancellationToken ct = default)
    {
        var projet = await projets.ProjetAsync(projetId, avecDalles: true, ct);
        if (projet is null || projet.Supprime) return new(null, null, "Projet introuvable.");
        if (projet.Dalles.Count == 0) return new(null, null, "Le projet n'a aucune dalle : le devis ne peut pas s'ouvrir.");
        var d = await DevisEndpoints.NouveauAsync(db, projet, partenaires, synchro, par, null);
        return new(d.Id, d.Numero, null);
    }
}
