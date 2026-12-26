using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>État des devis et des pré-exécutions pour la page Étude (2026-12-26), toujours en lot, et ingénieur d'étude repris sur les brouillons.</summary>
public class EtudesDevis(DevisDbContext db) : IEtudesDevis
{
    public async Task<IReadOnlyDictionary<Guid, EtudeDevis>> EtatsAsync(IReadOnlyDictionary<Guid, IReadOnlyList<DalleResume>> projets, CancellationToken ct = default)
    {
        var ids = projets.Keys.ToList();
        var devis = await db.Devis.AsNoTracking().Include(d => d.Lignes)
            .Where(d => ids.Contains(d.ProjetId) && d.Etat != EtatsDevis.Annule && d.Etat != EtatsDevis.Remplace).ToListAsync(ct);
        var pres = await db.PreExecutions.AsNoTracking().Include(x => x.Lignes).Where(x => ids.Contains(x.ProjetId)).ToDictionaryAsync(x => x.ProjetId, ct);
        var accords = (await db.AccordsDepassement.AsNoTracking().Where(a => ids.Contains(a.ProjetId)).OrderBy(a => a.CreatedAt).ToListAsync(ct)).ToLookup(a => a.ProjetId);
        var jour = HeureMaroc.Aujourdhui;
        return devis.GroupBy(d => d.ProjetId).ToDictionary(g => g.Key, g =>
        {
            var valide = g.Where(d => d.Etat == EtatsDevis.Valide).MaxBy(d => d.ValideLe);
            var pre = pres.GetValueOrDefault(g.Key);
            return new EtudeDevis(Dalles(g, jour), valide?.ValideLe, valide?.ValidePar, valide is not null && pre?.Etat == EtatsPreExecution.Validee,
                valide is null || pre is null ? new HashSet<Guid>() : Depassements.AValider(ControleEcarts.Comparer(projets[g.Key], valide, pre), accords[g.Key].ToList()));
        });
    }

    /// <summary>État de chaque dalle : celui du plus avancé de ses devis. Un devis envoyé dont l'échéance est passée est expiré, même si personne n'a encore ouvert la liste.</summary>
    internal static IReadOnlyDictionary<Guid, DevisDeDalle> Dalles(IEnumerable<DevisEntete> devis, DateOnly jour) =>
        devis.SelectMany(d => d.Lignes.Select(l => (l.DalleId, Etat: d.Etat switch
        {
            EtatsDevis.Valide => DevisDeDalle.Valide,
            EtatsDevis.Envoye => d.Echeance < jour ? DevisDeDalle.Expire : DevisDeDalle.Envoye,
            EtatsDevis.Expire => DevisDeDalle.Expire,
            EtatsDevis.Brouillon => DevisDeDalle.EnCours,
            _ => DevisDeDalle.Aucun,
        }))).GroupBy(x => x.DalleId).ToDictionary(g => g.Key, g => g.Max(x => x.Etat));

    public async Task SuivreIngenieurAsync(Guid projetId, Guid? userId, string? nom, string par, CancellationToken ct = default)
    {
        foreach (var d in await db.Devis.Where(d => d.ProjetId == projetId && d.Etat == EtatsDevis.Brouillon && d.IngenieurId != userId).ToListAsync(ct)) Reprendre(db, d, userId, nom, par);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>L'ingénieur ne change rien à l'offre : la relecture déjà faite reste valable (décidé le 2026-12-22).</summary>
    internal static void Reprendre(DevisDbContext db, DevisEntete d, Guid? userId, string? nom, string par)
    {
        if (d.IngenieurId == userId) return;
        d.IngenieurId = userId;
        d.IngenieurNom = nom;
        d.UpdatedAt = DateTime.UtcNow;
        db.Evenements.Add(new EvenementDevis { DevisId = d.Id, Quoi = $"Ingénieur d'étude : {nom ?? "aucun"}", Qui = par });
    }
}
