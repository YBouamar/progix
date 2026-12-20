using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>Devis des projets (post-tension et autres activités) pour la liste des devis du Centre d'infos (2026-12-20).</summary>
public class SyntheseDevis(DevisDbContext db) : ISyntheseDevis
{
    public string Source => SourcesPieces.Projets;

    public async Task<IReadOnlyList<DevisSynthese>> DevisAsync(string? entite, CancellationToken ct = default) =>
        (await db.Devis.AsNoTracking().Where(d => string.IsNullOrEmpty(entite) || d.Entite == entite)
            .OrderBy(d => d.Numero).ThenBy(d => d.Version).ToListAsync(ct))
            .Select(d => new DevisSynthese(Source, d.Id, d.Numero, d.Version, d.Variante, d.Entite, d.ProjetId, null, d.Etat,
                EtatsDevis.Labels.GetValueOrDefault(d.Etat, d.Etat), d.Etat == EtatsDevis.Valide, d.Etat == EtatsDevis.Remplace, d.DateDevis, d.EnvoyeLe, d.ValideLe,
                d.NetHT, d.TotalTTC, d.CommercialNom, d.SurfaceTotale))
            .ToList();
}
