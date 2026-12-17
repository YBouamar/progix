using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Projets et avancement de leurs dalles (11 étapes du suivi) pour les états de synthèse, décidés le 2026-12-17. Projets supprimés exclus.</summary>
public class SyntheseProjets(ProjetsDbContext db) : ISyntheseProjets
{
    public async Task<IReadOnlyList<ProjetSynthese>> ProjetsAsync(string? entite, CancellationToken ct = default)
    {
        var projets = await db.Projets.AsNoTracking().Where(p => !p.Supprime && (string.IsNullOrEmpty(entite) || p.Entite == entite))
            .OrderByDescending(p => p.DateCreation).ThenByDescending(p => p.Code).ToListAsync(ct);
        if (projets.Count == 0) return [];
        var ids = projets.Select(p => p.Id).ToList();
        var dalles = (await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).OrderBy(d => d.Numero).ToListAsync(ct))
            .GroupBy(d => d.ProjetId).ToDictionary(g => g.Key, g => g.ToList());
        return projets.Select(p => new ProjetSynthese(p.Id, p.Code, p.Libelle, p.Entite, p.ClientId, p.Statut, StatutsProjet.Labels.GetValueOrDefault(p.Statut, p.Statut),
            TypesConstruction.Libelle(p.TypeConstruction), p.Ville, p.CommercialId, p.CommercialNom, p.DateCreation, p.Bloque,
            (dalles.GetValueOrDefault(p.Id) ?? []).Select(d => new DalleSynthese(d.Id, $"{p.Code}-{d.Suffixe}",
                string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau) }.Where(s => !string.IsNullOrWhiteSpace(s))), d.Surface,
                d.EtapesFaites, Etapes.Total, d.EtapesFaites >= Etapes.Total ? null : Etapes.Get(Math.Max(1, d.EtapesFaites + 1)).Label)).ToList())).ToList();
    }
}
