using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Dernière version des plans de plusieurs dalles et les avis donnés avant le bureau de contrôle, chargés d'un coup.</summary>
public sealed class DossierPlans
{
    private readonly Dictionary<Guid, VersionPlan> versions = [];
    private readonly Dictionary<Guid, SituationPlans.Situation> situations = [];
    private ILookup<Guid, ControlePlans> controles = null!;
    private IReadOnlyDictionary<Guid, EmpreinteFichiers> fichiers = null!;

    public static async Task<DossierPlans> ChargerAsync(ProjetsDbContext db, IFichiersLookup source, IReadOnlyCollection<Dalle> dalles, CancellationToken ct = default)
    {
        var ids = dalles.Select(d => d.Id).ToList();
        var r = new DossierPlans { controles = (await db.ControlesPlans.AsNoTracking().Where(c => ids.Contains(c.DalleId)).ToListAsync(ct)).ToLookup(c => c.DalleId) };
        foreach (var v in await db.VersionsPlans.AsNoTracking().Where(v => ids.Contains(v.DalleId)).OrderBy(v => v.Lettre).ToListAsync(ct)) r.versions[v.DalleId] = v;
        r.fichiers = await source.EmpreintesAsync(VersionPlan.Contexte, r.versions.Values.Select(v => v.Id).ToList(), ct);
        var envois = (await db.EnvoisBct.AsNoTracking().Where(e => ids.Contains(e.DalleId)).ToListAsync(ct)).ToLookup(e => e.DalleId);
        var dessinateurs = await db.AffectationsExecution.AsNoTracking().Where(a => ids.Contains(a.DalleId) && a.Fin == null).GroupBy(a => a.DalleId).Select(g => new { g.Key, Nb = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Nb, ct);
        foreach (var d in dalles)
            r.situations[d.Id] = SituationPlans.Pour(d.EtapesFaites, r.Version(d.Id), r.Fichiers(d.Id), dessinateurs.GetValueOrDefault(d.Id), d.Surface, r.controles[d.Id], envois[d.Id].ToList());
        return r;
    }

    public VersionPlan? Version(Guid dalleId) => versions.GetValueOrDefault(dalleId);
    public EmpreinteFichiers? Fichiers(Guid dalleId) => Version(dalleId) is { } v ? fichiers.GetValueOrDefault(v.Id) : null;
    public SituationPlans.Situation Situation(Guid dalleId) => situations[dalleId];
    public IReadOnlyList<ControlePlans> Controles(Guid dalleId) => controles[dalleId].OrderByDescending(c => c.CreatedAt).ToList();

    /// <summary>Approuver les plans avant l'ingénieur (2026-12-31) : le dessinateur en chef, ou en son absence l'ingénieur en chef, le chef de projet et le directeur.</summary>
    public static bool PeutApprouver(ClaimsPrincipal user) => user.AUnRole(Policies.RolesApprobationPlans);

    /// <summary>Déclarer les plans bons ou les renvoyer : l'ingénieur d'exécution du projet, le chef de projet et le directeur.</summary>
    public static async Task<bool> PeutValiderAsync(ProjetsDbContext db, ClaimsPrincipal user, Guid projetId, CancellationToken ct = default)
    {
        if (user.AUnRole(Policies.RolesDirection)) return true;
        var moi = user.UserId();
        return await db.Affectations.AnyAsync(a => a.ProjetId == projetId && a.UserId == moi && a.Fonction == Fonctions.Ingenieur && a.Fin == null, ct);
    }
}
