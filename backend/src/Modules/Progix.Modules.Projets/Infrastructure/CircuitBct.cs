using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Droits d'une personne sur les envois au bureau de contrôle (décidé le 2026-12-22). Envoyer : directeur, chef de projet, responsable administratif,
/// dessinateur en chef, et le dessinateur affecté à la dalle. Répondre : les mêmes, plus les fonctions qui validaient l'étape 2.
/// </summary>
/// <param name="Affectees">Dalles où la personne est dessinateur affecté, parmi celles demandées.</param>
public sealed record DroitsBct(bool ToutEnvoyer, bool ToutRepondre, IReadOnlySet<Guid> Affectees)
{
    public const string RefusEnvoi = "Seuls le dessinateur affecté à la dalle, le dessinateur en chef, le chef de projet, le responsable administratif et le directeur établissent et envoient le bordereau au bureau de contrôle.";
    public const string RefusReponse = "Votre fonction ne permet pas d'enregistrer la réponse du bureau de contrôle pour cette dalle.";

    public bool Envoyer(Guid dalleId) => ToutEnvoyer || Affectees.Contains(dalleId);
    public bool Repondre(Guid dalleId) => ToutRepondre || Envoyer(dalleId);
}

public class CircuitBct(ProjetsDbContext db, IHabilitations habilitations) : ICircuitBct
{
    public async Task<DroitsBct> DroitsAsync(ClaimsPrincipal user, IReadOnlyCollection<Guid> dalleIds, CancellationToken ct = default)
    {
        async Task<bool> Ecrit(string module) => await habilitations.NiveauAsync(user, module, ct) >= Habilitations.Ecriture;
        var tout = user.AUnRole(Policies.RolesBordereauBct) && await Ecrit(user.IsInRole(Roles.DessinateurChef) ? Habilitations.Execution : Habilitations.Courriers);
        var repondre = tout || (user.AUnRole(Etapes.Get(Etapes.ValidationBct).Roles) && await Ecrit(Habilitations.Projets));
        var affectees = new HashSet<Guid>();
        if (!tout && user.IsInRole(Roles.Dessinateur) && dalleIds.Count > 0 && await Ecrit(Habilitations.Execution))
        {
            var moi = user.UserId();
            affectees = (await db.AffectationsExecution.AsNoTracking().Where(a => dalleIds.Contains(a.DalleId) && a.UserId == moi && a.Fin == null).Select(a => a.DalleId).ToListAsync(ct)).ToHashSet();
        }
        return new(tout, repondre, affectees);
    }

    public async Task<IReadOnlySet<Guid>> DallesPermisesAsync(ClaimsPrincipal user, Guid projetId, CancellationToken ct = default)
    {
        var ids = await db.Dalles.AsNoTracking().Where(d => d.ProjetId == projetId && d.EtapesFaites < Etapes.ValidationBct
            && !db.EnvoisBct.Any(e => e.DalleId == d.Id && e.Reponse == null && e.AnnuleLe == null)).Select(d => d.Id).ToListAsync(ct);
        var droits = await DroitsAsync(user, ids, ct);
        return ids.Where(droits.Envoyer).ToHashSet();
    }

    public async Task<string?> RefusDroitAsync(ClaimsPrincipal user, IReadOnlyCollection<Guid> dalleIds, CancellationToken ct = default)
    {
        var droits = await DroitsAsync(user, dalleIds, ct);
        return droits.ToutEnvoyer || (dalleIds.Count > 0 && dalleIds.All(droits.Envoyer)) ? null : DroitsBct.RefusEnvoi;
    }

    public async Task<string?> RefusNouveauAsync(IReadOnlyCollection<Guid> dalleIds, CancellationToken ct = default)
    {
        var rows = await (from d in db.Dalles.AsNoTracking() join p in db.Projets.AsNoTracking() on d.ProjetId equals p.Id where dalleIds.Contains(d.Id) orderby d.Numero select new { d, p.Code }).ToListAsync(ct);
        var attentes = await db.EnvoisBct.AsNoTracking().Where(e => dalleIds.Contains(e.DalleId) && e.Reponse == null && e.AnnuleLe == null).ToListAsync(ct);
        foreach (var r in rows)
            if (CircuitPlansBct.RefusBordereau(r.d.EtapesFaites, attentes.FirstOrDefault(e => e.DalleId == r.d.Id)) is { } motif)
                return $"Dalle {r.d.Citer(r.Code)} : {motif}.";
        return null;
    }

    public async Task<string?> AnnulerBordereauAsync(Guid bordereauId, string motif, string par, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var ids = await db.EnvoisBct.Where(e => e.BordereauId == bordereauId).Select(e => e.DalleId).ToListAsync(ct);
        await db.VerrouillerDallesAsync(ids, ct);
        var envois = await db.EnvoisBct.Where(e => e.BordereauId == bordereauId).ToListAsync(ct);
        if (envois.Any(e => e.Reponse is not null)) return "Ce bordereau a reçu la réponse du bureau de contrôle : il ne s'annule plus.";
        foreach (var e in envois.Where(e => e.EnAttente)) Annuler(e, $"Bordereau annulé : {motif}", par);
        foreach (var d in await db.Dalles.Where(d => ids.Contains(d.Id)).ToListAsync(ct)) d.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return null;
    }

    internal static void Annuler(EnvoiBct e, string motif, string par)
    {
        e.AnnuleLe = e.UpdatedAt = DateTime.UtcNow;
        e.AnnulePar = par;
        e.AnnuleMotif = motif.Length > 500 ? motif[..500] : motif;
    }
}

/// <summary>Envois et bordereaux de plusieurs dalles, chargés d'un coup pour les listes et la fiche du projet.</summary>
public sealed class DossierBct
{
    private readonly ILookup<Guid, EnvoiBct> envois;
    private readonly ILookup<Guid, CircuitPlansBct.BordereauDalle> parDalle;
    private readonly Dictionary<Guid, BordereauBct> bordereaux;

    private DossierBct(IEnumerable<EnvoiBct> envois, IEnumerable<BordereauBct> bordereaux)
    {
        this.envois = envois.ToLookup(e => e.DalleId);
        this.bordereaux = bordereaux.DistinctBy(b => b.Id).ToDictionary(b => b.Id);
        parDalle = this.bordereaux.Values.OrderBy(b => b.Date).SelectMany(b => b.Plans.Select(p => (p.DalleId, B: new CircuitPlansBct.BordereauDalle(b.Id, b.Signe, b.Annule, p.Lettre))))
            .ToLookup(x => x.DalleId, x => x.B);
    }

    public static async Task<DossierBct> ChargerAsync(ProjetsDbContext db, IBordereauxBct source, IReadOnlyCollection<Dalle> dalles, CancellationToken ct = default)
    {
        var ids = dalles.Select(d => d.Id).ToList();
        var envois = await db.EnvoisBct.AsNoTracking().Where(e => ids.Contains(e.DalleId)).OrderBy(e => e.Numero).ToListAsync(ct);
        var bordereaux = (await source.ParProjetsAsync(dalles.Select(d => d.ProjetId).Distinct().ToList(), ct)).ToList();
        // Dalle extraite vers un autre projet : ses bordereaux sont restés dans les courriers de l'ancien.
        foreach (var id in envois.Select(e => e.BordereauId).OfType<Guid>().Distinct().Except(bordereaux.Select(b => b.Id)).ToList())
            if (await source.TrouverAsync(id, ct) is { } b) bordereaux.Add(b);
        return new(envois, bordereaux);
    }

    public IReadOnlyList<EnvoiBct> Envois(Guid dalleId) => envois[dalleId].ToList();
    public EnvoiBct? EnAttente(Guid dalleId) => envois[dalleId].FirstOrDefault(e => e.EnAttente);
    public BordereauBct? Bordereau(Guid? id) => id is { } b ? bordereaux.GetValueOrDefault(b) : null;
    public CircuitPlansBct.Situation Etat(Dalle d) => CircuitPlansBct.Etat(d.EtapesFaites, d.Version, Envois(d.Id), parDalle[d.Id]);
    public CircuitPlansBct.Situation? EtatVersion(Guid dalleId, char lettre) => CircuitPlansBct.EtatVersion(lettre, envois[dalleId]);

    /// <summary>Bordereaux signés dont l'envoi peut se déclarer pour la dalle.</summary>
    public IReadOnlyList<Guid> Prets(Dalle d) => d.EtapesFaites >= Etapes.ValidationBct || EnAttente(d.Id) is not null ? []
        : CircuitPlansBct.Utilisables(d.Version, envois[d.Id], parDalle[d.Id]).Where(b => b.Signe).Select(b => b.Id).ToList();

    /// <summary>Autres dalles du même bordereau qui attendent aussi la réponse : le même rapport peut leur être appliqué.</summary>
    public IReadOnlyList<EnvoiBct> Freres(EnvoiBct e) =>
        e.BordereauId is null ? [] : envois.SelectMany(g => g).Where(x => x.Id != e.Id && x.BordereauId == e.BordereauId && x.EnAttente).ToList();
}

/// <summary>Rapport du bureau de contrôle, rattaché à l'envoi : un PDF ou une image, déposé avant d'enregistrer la réponse puis figé avec elle.</summary>
public class FichiersRapportBct(ProjetsDbContext db, CircuitBct circuit) : IContexteFichiers
{
    private static readonly string[] Extensions = [".pdf", ".jpg", ".jpeg", ".png", ".webp", ".heic", ".heif"];

    public string Contexte => EnvoiBct.ContexteRapport;
    public IReadOnlyList<string> Categories => [];

    public bool PeutDeposer(ClaimsPrincipal user) => user.AUnRole([.. Policies.RolesBordereauBct, Roles.Dessinateur, .. Etapes.Get(Etapes.ValidationBct).Roles]);

    public string? RefusFichier(string nom, string? contentType) => RefusRapport(nom, contentType);

    internal static string? RefusRapport(string nom, string? contentType) =>
        Extensions.Contains(Path.GetExtension(nom).ToLowerInvariant()) && (string.IsNullOrEmpty(contentType) || contentType == "application/octet-stream" || contentType == "application/pdf" || contentType.StartsWith("image/"))
            ? null : "Le rapport du bureau de contrôle est un PDF ou une image.";

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var e = await db.EnvoisBct.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (e is null) return "Envoi au bureau de contrôle introuvable.";
        var supprime = await db.Dalles.Where(d => d.Id == e.DalleId).Join(db.Projets, d => d.ProjetId, p => p.Id, (d, p) => p.Supprime).FirstAsync(ct);
        return supprime ? "Un projet supprimé est en lecture seule." : e.EnAttente ? null : "La réponse du bureau de contrôle est enregistrée : son rapport ne change plus.";
    }

    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        if (await RefusAsync(cibleId, categorie, ct) is { } refus) return refus;
        var dalle = await db.EnvoisBct.Where(x => x.Id == cibleId).Select(x => x.DalleId).FirstAsync(ct);
        return (await circuit.DroitsAsync(user, [dalle], ct)).Repondre(dalle) ? null : DroitsBct.RefusReponse;
    }
}

/// <summary>Rapport du bureau de contrôle joint au forçage de l'étape 2 (2026-12-31), rattaché à la dalle : déposé juste avant, figé une fois l'étape faite.</summary>
public class FichiersRapportForcage(ProjetsDbContext db) : IContexteFichiers
{
    public string Contexte => ForcageEtape.ContexteRapport;
    public IReadOnlyList<string> Categories => [];

    public bool PeutDeposer(ClaimsPrincipal user) => user.AUnRole(Policies.RolesForcageEtape);
    public string? RefusFichier(string nom, string? contentType) => FichiersRapportBct.RefusRapport(nom, contentType);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var x = await db.Dalles.AsNoTracking().Where(d => d.Id == cibleId).Join(db.Projets, d => d.ProjetId, p => p.Id, (d, p) => new { d.EtapesFaites, p.Supprime }).FirstOrDefaultAsync(ct);
        return x is null ? "Dalle introuvable." : x.Supprime ? "Un projet supprimé est en lecture seule."
            : x.EtapesFaites == Etapes.ValidationBct - 1 ? null : "Ce rapport ne se dépose que pour forcer la validation du bureau de contrôle, quand elle est l'étape en cours.";
    }
}
