using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Zones des projets hors post-tension vues par le bon de livraison (lot 4, étape 5) : livrables quand la livraison est leur étape courante.</summary>
public class SuiviZones(ProjetsDbContext db) : ISuiviZones
{
    public async Task<IReadOnlyList<ZoneALivrer>?> ZonesALivrerAsync(Guid projetId, CancellationToken ct = default)
    {
        var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == projetId, ct);
        if (p is null || p.Activite == Activites.PostTension) return null;
        var etapes = await EtapesAsync(p.Activite, ct);
        var liv = etapes.FirstOrDefault(e => e.Nature == NaturesEtape.Livraison);
        var dalles = await db.Dalles.AsNoTracking().Where(d => d.ProjetId == projetId).OrderBy(d => d.Numero).Select(d => d.Id).ToListAsync(ct);
        var faites = (await db.EtapesZone.AsNoTracking().Where(l => dalles.Contains(l.DalleId) && l.FaitLe != null).Select(l => new { l.DalleId, l.EtapeActiviteId }).ToListAsync(ct))
            .ToLookup(l => l.DalleId, l => l.EtapeActiviteId);
        var lots = (await db.LotsZone.AsNoTracking().Where(l => dalles.Contains(l.DalleId)).ToListAsync(ct)).ToLookup(l => l.DalleId);
        return dalles.Select(d =>
        {
            var f = faites[d].ToHashSet();
            var prochaine = SuiviActivite.Prochaine(etapes, f);
            var articles = lots[d].GroupBy(l => l.ArticleId).Select(g => new ArticleQuantite(g.Key, g.Sum(l => l.Quantite))).ToList();
            if (liv is null) return new ZoneALivrer(d, false, "Pas d'étape de livraison dans l'activité", articles);
            var livrable = prochaine?.Id == liv.Id;
            var etat = f.Contains(liv.Id) ? "Livrée" : livrable ? "Prête à livrer" : $"En attente : {prochaine?.Libelle}";
            return new ZoneALivrer(d, livrable, etat, articles);
        }).ToList();
    }

    public async Task MarquerLivreesAsync(Guid projetId, IReadOnlyCollection<Guid> dalles, string bonLivraison, string par, CancellationToken ct = default)
    {
        var p = await db.Projets.AsNoTracking().FirstAsync(x => x.Id == projetId, ct);
        var liv = (await EtapesAsync(p.Activite, ct)).FirstOrDefault(e => e.Nature == NaturesEtape.Livraison);
        if (liv is null) return;
        var lignes = await db.EtapesZone.Where(l => dalles.Contains(l.DalleId) && l.EtapeActiviteId == liv.Id).ToListAsync(ct);
        foreach (var d in dalles.Where(d => lignes.All(l => l.DalleId != d)))
        {
            var l = new EtapeZone { DalleId = d, EtapeActiviteId = liv.Id };
            db.EtapesZone.Add(l);
            lignes.Add(l);
        }
        foreach (var l in lignes.Where(l => !l.Fait))
        {
            l.FaitLe = DateTime.UtcNow; l.FaitPar = par; l.Remarque = bonLivraison.StartsWith("BI-") ? $"Bon d'intervention {bonLivraison}" : $"Bon de livraison {bonLivraison}"; l.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<List<EtapeActivite>> EtapesAsync(string activite, CancellationToken ct) =>
        (await db.Activites.AsNoTracking().Include(a => a.Etapes).FirstAsync(a => a.Code == activite, ct)).Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
}
