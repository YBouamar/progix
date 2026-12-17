using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Projets et avancement de leurs zones pour les états de synthèse (décidés le 2026-12-17) : en post-tension, les 11 étapes du suivi de chaque dalle ;
/// pour une autre activité, les étapes actives de l'activité faites sur chaque zone. Projets supprimés exclus.
/// </summary>
public class SyntheseProjets(ProjetsDbContext db) : ISyntheseProjets
{
    public async Task<IReadOnlyList<ProjetSynthese>> ProjetsAsync(string? entite, CancellationToken ct = default)
    {
        var projets = await db.Projets.AsNoTracking().Where(p => !p.Supprime && (string.IsNullOrEmpty(entite) || p.Entite == entite))
            .OrderByDescending(p => p.DateCreation).ThenByDescending(p => p.Code).ToListAsync(ct);
        if (projets.Count == 0) return [];
        var ids = projets.Select(p => p.Id).ToList();
        var dalles = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).OrderBy(d => d.Numero).ToListAsync(ct);
        var activites = await db.Activites.AsNoTracking().Include(a => a.Etapes).ToListAsync(ct);
        var horsPt = projets.Where(p => p.Activite != Activites.PostTension).Select(p => p.Id).ToHashSet();
        var idsZones = dalles.Where(d => horsPt.Contains(d.ProjetId)).Select(d => d.Id).ToList();
        var faites = idsZones.Count == 0 ? []
            : await db.EtapesZone.AsNoTracking().Where(e => idsZones.Contains(e.DalleId) && e.FaitLe != null).Select(e => new { e.DalleId, e.EtapeActiviteId }).ToListAsync(ct);
        var faitesParZone = faites.GroupBy(e => e.DalleId).ToDictionary(g => g.Key, g => g.Select(e => e.EtapeActiviteId).ToHashSet());

        return projets.Select(p =>
        {
            var activite = activites.FirstOrDefault(a => a.Code == p.Activite);
            var etapes = activite?.Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList() ?? [];
            var zones = dalles.Where(d => d.ProjetId == p.Id).Select(d =>
            {
                var reference = $"{p.Code}-{d.Suffixe}";
                var emplacement = string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau) }.Where(s => !string.IsNullOrWhiteSpace(s)));
                if (p.Activite == Activites.PostTension)
                    return new ZoneSynthese(d.Id, reference, emplacement, d.Surface, d.EtapesFaites, Etapes.Total,
                        d.EtapesFaites >= Etapes.Total ? null : Etapes.Get(Math.Max(1, d.EtapesFaites + 1)).Label);
                var siennes = faitesParZone.GetValueOrDefault(d.Id) ?? [];
                return new ZoneSynthese(d.Id, reference, emplacement, d.Surface, etapes.Count(e => siennes.Contains(e.Id)), etapes.Count,
                    SuiviActivite.Prochaine(etapes, siennes)?.Libelle);
            }).ToList();
            return new ProjetSynthese(p.Id, p.Code, p.Libelle, p.Entite, p.ClientId, p.Statut, StatutsProjet.Labels.GetValueOrDefault(p.Statut, p.Statut),
                p.Activite, p.Activite == Activites.PostTension ? "Post-tension" : activite?.Libelle ?? p.Activite, activite?.Prestation == true,
                TypesConstruction.Libelle(p.TypeConstruction), p.Ville, p.CommercialId, p.CommercialNom, p.DateCreation, p.Bloque, zones);
        }).ToList();
    }
}
