using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets;

public class ProjetsLookup(ProjetsDbContext db, IDevisLookup devis, IContratsProjet contrats) : IProjetsLookup, IProjetsStatut
{
    public async Task<string?> ModifierSurfaceDalleAsync(Guid projetId, Guid dalleId, decimal surface, CancellationToken ct = default)
    {
        var projet = await db.Projets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projetId, ct);
        var d = await db.Dalles.FirstOrDefaultAsync(x => x.Id == dalleId && x.ProjetId == projetId, ct);
        if (projet is null || d is null) return "Dalle introuvable dans ce projet.";
        if (projet.Supprime) return "Un projet supprimé est en lecture seule.";
        surface = Math.Round(surface, 2);
        if (surface <= 0) return $"Dalle {d.Citer(projet.Code)} : la surface doit être supérieure à 0.";
        if (surface == d.Surface) return null;
        // Même règle que sur la fiche des dalles : une surface chiffrée dans un devis envoyé, expiré ou validé impose d'abord une nouvelle version de ce devis.
        if (await devis.DevisSurAutreSurfaceAsync(d.Id, surface, ct) is { } engage)
            return $"Dalle {d.Citer(projet.Code)} : sa surface est chiffrée dans le devis {engage}. Créez d'abord une nouvelle version de ce devis.";
        d.Surface = surface;
        d.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return null;
    }

    public Task PasserEnEtudeAsync(Guid projetId, CancellationToken ct = default) => Changer(projetId, StatutsProjet.Cree, StatutsProjet.EnEtude, ct);

    /// <summary>Un projet dont le démarrage a été forcé (2026-12-17) reste en étude : le forçage ne dépend pas du devis.</summary>
    public Task RevenirCreeAsync(Guid projetId, CancellationToken ct = default) =>
        db.Projets.Where(p => p.Id == projetId && p.Statut == StatutsProjet.EnEtude && p.DemarrageForceLe == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Statut, StatutsProjet.Cree).SetProperty(p => p.UpdatedAt, DateTime.UtcNow), ct);

    public async Task ContratsModifiesAsync(Guid projetId, CancellationToken ct = default)
    {
        var p = await db.Projets.FirstOrDefaultAsync(x => x.Id == projetId, ct);
        if (p is null || p.Statut == StatutsProjet.Termine) return;
        var faites = await db.Dalles.Where(d => d.ProjetId == projetId).Select(d => d.EtapesFaites).ToListAsync(ct);
        var demarre = p.DemarrageForceLe != null || faites.Any(f => f > 0) || (await devis.ValidesAsync(projetId, ct)).Count > 0;
        var statut = StatutsProjet.Calculer(demarre, await contrats.ActifAsync(projetId, ct), faites);
        if (statut == p.Statut) return;
        p.Statut = statut;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public Task ReprendreContratsAsync(IReadOnlyCollection<Guid> projetIds, CancellationToken ct = default) =>
        db.Projets.Where(p => projetIds.Contains(p.Id) && (p.Statut == StatutsProjet.Cree || p.Statut == StatutsProjet.EnEtude))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Statut, StatutsProjet.EnRealisation).SetProperty(p => p.UpdatedAt, DateTime.UtcNow), ct);

    private Task Changer(Guid id, string de, string vers, CancellationToken ct) =>
        db.Projets.Where(p => p.Id == id && p.Statut == de)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Statut, vers).SetProperty(p => p.UpdatedAt, DateTime.UtcNow), ct);

    public async Task<ProjetResume?> ProjetAsync(Guid id, bool avecDalles = false, CancellationToken ct = default)
    {
        var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        // Commandes usine non annulées : surface saisie, portée par le bon de livraison.
        var cmds = avecDalles
            ? await (from c in db.CommandesUsine.AsNoTracking() join d in db.Dalles.AsNoTracking() on c.DalleId equals d.Id
                     where d.ProjetId == id && c.AnnuleeLe == null select c).ToListAsync(ct)
            : [];
        var commandes = cmds.Where(c => c.Surface != null).GroupBy(c => c.DalleId).ToDictionary(g => g.Key, g => (decimal?)g.Sum(c => c.Surface));
        var dalles = avecDalles
            ? (await db.Dalles.AsNoTracking().Where(d => d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync(ct))
                .Select(d => ResumeDalle(d, p.Code) with { SurfaceCommande = commandes.GetValueOrDefault(d.Id) }).ToList()
            : [];
        return Resume(p, dalles, await db.Dalles.AnyAsync(d => d.ProjetId == id && d.EtapesFaites >= Etapes.ReceptionCoffrage, ct));
    }

    /// <summary>Dalle vue des autres modules, sans la surface de sa commande usine.</summary>
    internal static DalleResume ResumeDalle(Dalle d, string codeProjet) => new(d.Id, $"{codeProjet}-{d.Suffixe}", d.Emplacement, d.Surface, d.EtapesFaites, d.Conforme,
        ResumeAdapt(d.Adapt, d.AncragesParTendon), null, d.DoublerAncrages, ResumeAdapt(d.AdaptPreExecution, d.AncragesParTendon));

    /// <summary>Données ADAPT reprises par les devis et la pré-exécution : ancrages = tendons × ancrages par tendon de la dalle (1, ou 2 si elle les double).</summary>
    private static AdaptResume? ResumeAdapt(AdaptDalle? a, int parTendon) => a is null ? null
        : new AdaptResume(a.RatioActif, a.RatioPassif, a.Systemes.Select(s => new SystemeAdaptResume(s.Torons, s.Ancrages * parTendon, s.LongueurGaines)).ToList(), a.AvecPt, a.AvecRebar, a.AvecPt ? a.SurfacePlancher : null);

    public async Task<IReadOnlyList<Intervenant>> IntervenantsAsync(Guid projetId, CancellationToken ct = default)
    {
        var rows = await db.ProjetPartenaires.AsNoTracking().Where(x => x.ProjetId == projetId).OrderBy(x => x.CreatedAt).ToListAsync(ct);
        return RolesPartenaire.All.SelectMany(r => rows.Where(x => x.Role == r.Code).Select(x => new Intervenant(r.Code, r.Label, x.PartenaireId))).ToList();
    }

    public Task<bool> AccesChantierAsync(Guid projetId, Guid userId, CancellationToken ct = default) =>
        PerimetreChantier.Projets(db, userId).AnyAsync(p => p == projetId, ct);

    public async Task<(IReadOnlySet<Guid> Projets, IReadOnlySet<Guid> Dalles)> SuivisAsync(Guid userId, CancellationToken ct = default) =>
        ((await db.Affectations.AsNoTracking().Where(a => a.UserId == userId && a.Fin == null).Select(a => a.ProjetId).ToListAsync(ct)).ToHashSet(),
         (await db.AffectationsEtude.AsNoTracking().Where(a => a.UserId == userId && a.Fin == null).Select(a => a.DalleId).ToListAsync(ct)).ToHashSet());

    public async Task<IReadOnlyList<ProjetResume>> ParClientAsync(Guid clientId, CancellationToken ct = default)
    {
        var ids = await db.Projets.AsNoTracking().Where(p => p.ClientId == clientId && !p.Supprime).OrderByDescending(p => p.DateCreation).ThenByDescending(p => p.Code).Select(p => p.Id).ToListAsync(ct);
        var liste = new List<ProjetResume>();
        foreach (var id in ids)
            if (await ProjetAsync(id, avecDalles: true, ct) is { } p) liste.Add(p);
        return liste;
    }

    public async Task<IReadOnlyDictionary<Guid, ProjetResume>> ProjetsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var liste = ids.Distinct().ToList();
        if (liste.Count == 0) return new Dictionary<Guid, ProjetResume>();
        var rows = await db.Projets.AsNoTracking().Where(p => liste.Contains(p.Id)).ToListAsync(ct);
        var commences = (await db.Dalles.AsNoTracking().Where(d => liste.Contains(d.ProjetId) && d.EtapesFaites >= Etapes.ReceptionCoffrage).Select(d => d.ProjetId).Distinct().ToListAsync(ct)).ToHashSet();
        return rows.ToDictionary(p => p.Id, p => Resume(p, [], commences.Contains(p.Id)));
    }

    public async Task<IReadOnlyList<ProjetSansDevis>> SansDevisAsync(IReadOnlyCollection<Guid> avecDevis, CancellationToken ct = default) =>
        (await db.Projets.AsNoTracking().Where(p => !p.Supprime && !avecDevis.Contains(p.Id)).OrderByDescending(p => p.DateCreation).ThenByDescending(p => p.Code)
            .Select(p => new { p, Dalles = db.Dalles.Count(d => d.ProjetId == p.Id), Surface = db.Dalles.Where(d => d.ProjetId == p.Id).Sum(d => (decimal?)d.Surface) ?? 0 }).ToListAsync(ct))
        .Select(x => new ProjetSansDevis(x.p.Id, x.p.Code, x.p.Libelle, x.p.Entite, x.p.ClientId, x.p.CommercialId, x.p.CommercialNom, x.Dalles, x.Surface, x.p.CreatedAt)).ToList();

    public async Task<IReadOnlyList<Guid>> RechercherAsync(string texte, CancellationToken ct = default)
    {
        var like = $"%{texte.Trim()}%";
        return await db.Projets.AsNoTracking()
            .Where(p => EF.Functions.ILike(p.Code, like) || EF.Functions.ILike(p.Libelle, like))
            .Select(p => p.Id).Take(200).ToListAsync(ct);
    }

    public Task DefinirCommercialSiAbsentAsync(Guid projetId, Guid commercialId, string commercialNom, CancellationToken ct = default) =>
        db.Projets.Where(p => p.Id == projetId && !p.CommercialRepris && p.CommercialId == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CommercialId, commercialId).SetProperty(p => p.CommercialNom, commercialNom).SetProperty(p => p.CommercialRepris, true), ct);

    private static ProjetResume Resume(Projet p, IReadOnlyList<DalleResume> dalles, bool chantierCommence) =>
        new(p.Id, p.Code, p.Libelle, p.Entite, p.ClientId, p.TypeConstruction, p.Supprime, dalles, p.Bloque, p.Ville,
            p.CommercialId, p.CommercialNom, TypesConstruction.Libelle(p.TypeConstruction), p.ForfaitPropre, TypesConstruction.Forfait(p.TypeConstruction), p.Statut, chantierCommence);
}
