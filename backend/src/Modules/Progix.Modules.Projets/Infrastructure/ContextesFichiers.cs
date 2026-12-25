using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>Documents généraux du projet : dépôt ouvert à tous les rôles.</summary>
public class FichiersProjet(ProjetsDbContext db, IFichiersContenu contenu) : IContexteFichiers
{
    public const string Nom = "projet";
    public string Contexte => Nom;
    public string? FamillePiece => IContexteFichiers.FamilleProjet;
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) => true;

    public Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) => Task.FromResult<Guid?>(cibleId);

    /// <summary>Projet né d'une demande du planning : ses fichiers restés sur la demande le rejoignent.</summary>
    public async Task AvantLectureAsync(Guid cibleId, CancellationToken ct = default)
    {
        var demande = await db.DemandesPlanning.Where(d => d.ProjetId == cibleId).Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct);
        if (demande is Guid id) await contenu.DeplacerAsync(DemandePlanning.Contexte, id, Nom, cibleId, ct);
    }

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        return p is null ? "Projet introuvable." : p.Supprime ? "Un projet supprimé est en lecture seule." : null;
    }
}

/// <summary>Fichiers propres à une dalle (plans, notes, pièces diverses) : dépôt ouvert à tous les rôles, tant que le projet n'est pas supprimé et que les fichiers ne sont pas validés pour les plans d'exécution.</summary>
public class FichiersDalle(ProjetsDbContext db) : IContexteFichiers
{
    public const string Nom = "dalle";
    public string Contexte => Nom;
    public string? FamillePiece => "dalles";
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) => true;

    public async Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) => await ProjetsFichiers.DeLaDalleAsync(db, cibleId, ct);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var d = await db.Dalles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (d is null) return "Dalle introuvable.";
        var p = await db.Projets.AsNoTracking().FirstAsync(x => x.Id == d.ProjetId, ct);
        return p.Supprime ? "Un projet supprimé est en lecture seule." : FichiersDalles.Fige(d) ? FichiersDalles.Figes : null;
    }
}

/// <summary>
/// Document exigé par une étape d'activité (projets hors post-tension), déposé sur la zone avant de faire l'étape : ouvert à tous,
/// figé une fois l'étape faite.
/// </summary>
public class FichiersEtapeZone(ProjetsDbContext db) : IContexteFichiers
{
    public const string Nom = "etape_zone";
    public string Contexte => Nom;
    public string? FamillePiece => EntitesPiecesProjets.EtapeZone;
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) => true;

    public async Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) =>
        await ProjetsFichiers.DeLaDalleAsync(db, await db.EtapesZone.AsNoTracking().Where(x => x.Id == cibleId).Select(x => (Guid?)x.DalleId).FirstOrDefaultAsync(ct), ct);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var ez = await db.EtapesZone.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (ez is null) return "Étape de zone introuvable.";
        if (ez.FaitLe is not null) return "L'étape est faite : défaites-la pour changer ses documents.";
        var dalle = await db.Dalles.AsNoTracking().FirstAsync(d => d.Id == ez.DalleId, ct);
        return await db.Projets.AnyAsync(p => p.Id == dalle.ProjetId && p.Supprime, ct) ? "Un projet supprimé est en lecture seule." : null;
    }

    /// <summary>
    /// Sans accès aux projets, seul le procès-verbal de fin de pose se dépose, par qui suit le chantier du projet (ou le responsable des chantiers) :
    /// le chef de chantier ne touche qu'à ce qui le concerne.
    /// </summary>
    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        if (await RefusAsync(cibleId, categorie, ct) is { } refus) return refus;
        if (user.Peut(Droits.Projets, Droits.Modification) || user.AAccesComplet()) return null;
        var ez = await db.EtapesZone.AsNoTracking().FirstAsync(x => x.Id == cibleId, ct);
        var pose = await db.EtapesActivite.AsNoTracking().AnyAsync(e => e.Id == ez.EtapeActiviteId && e.Nature == NaturesEtape.Pose, ct);
        var projet = await db.Dalles.AsNoTracking().Where(d => d.Id == ez.DalleId).Select(d => d.ProjetId).FirstAsync(ct);
        var suit = user.Peut(Droits.ChantierAffectation) || await PerimetreChantier.Projets(db, user.UserId()).AnyAsync(p => p == projet, ct);
        return pose && suit ? null : "Vous ne suivez pas ce chantier : ce document ne vous est pas ouvert.";
    }
}

/// <summary>Plans d'exécution : réservés aux dessinateurs et à leur chef, sur la dernière version de la dalle.</summary>
public class FichiersPlans(ProjetsDbContext db) : IContexteFichiers
{
    /// <summary>Dépôt des plans : ceux qui modifient l'exécution des dalles.</summary>
    public static bool PeutDeposerPlans(ClaimsPrincipal user) => user.Peut(Droits.Execution, Droits.Modification);

    public string Contexte => VersionPlan.Contexte;
    public string? FamillePiece => "execution/dossiers";
    public IReadOnlyList<string> Categories => [VersionPlan.Plan, VersionPlan.Modele, VersionPlan.Autre, VersionPlan.CablageX, VersionPlan.CablageY];
    public bool PeutDeposer(ClaimsPrincipal user) => PeutDeposerPlans(user);

    public async Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) =>
        await ProjetsFichiers.DeLaDalleAsync(db, await db.VersionsPlans.AsNoTracking().Where(x => x.Id == cibleId).Select(x => (Guid?)x.DalleId).FirstOrDefaultAsync(ct), ct);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var v = await db.VersionsPlans.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (v is null) return "Version de plans introuvable.";
        var dalle = await db.Dalles.AsNoTracking().FirstAsync(d => d.Id == v.DalleId, ct);
        var projet = await db.Projets.AsNoTracking().FirstAsync(p => p.Id == dalle.ProjetId, ct);
        if (projet.Supprime) return "Un projet supprimé est en lecture seule.";
        if (dalle.EtapesFaites >= Etapes.ValidationBct) return VersionPlan.Fige;
        if (v.Etat == ExecutionDalle.Termine) return "Ce dossier est terminé : rouvrez-le pour modifier ses fichiers.";
        if (await db.VersionsPlans.AnyAsync(x => x.DalleId == v.DalleId && x.Lettre > v.Lettre, ct))
            return "Seule la dernière version des plans est modifiable.";
        return null;
    }
}

/// <summary>Pièces d'une étape du suivi, rattachées à la dalle : déposées pendant que l'étape est en cours, figées ensuite.</summary>
public abstract class FichiersEtape(ProjetsDbContext db) : IContexteFichiers
{
    public abstract string Contexte { get; }
    public string? FamillePiece => "dalles";

    public async Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) => await ProjetsFichiers.DeLaDalleAsync(db, cibleId, ct);
    public abstract IReadOnlyList<string> Categories { get; }
    public virtual bool ImagesSeulement => false;
    protected abstract int Etape(string? categorie);

    public bool PeutDeposer(ClaimsPrincipal user) =>
        EtapesConcernees.Any(n => user.Peut(Droits.Etape(n)));

    protected abstract int[] EtapesConcernees { get; }

    /// <summary>Chaque étape a ses fonctions (2026-12-25) : le responsable logistique dépose la photo du coffrage, pas celles des étapes suivantes.</summary>
    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default) =>
        await RefusAsync(cibleId, categorie, ct)
        ?? (user.Peut(Droits.Etape(Etape(categorie))) ? null : "Votre fonction ne réalise pas cette étape : ses photos ne se modifient pas.");

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        if (categorie is null || !Categories.Contains(categorie)) return "Catégorie de fichier inconnue.";
        var dalle = await db.Dalles.AsNoTracking().FirstOrDefaultAsync(d => d.Id == cibleId, ct);
        if (dalle is null) return "Dalle introuvable.";
        var projet = await db.Projets.AsNoTracking().FirstAsync(p => p.Id == dalle.ProjetId, ct);
        if (projet.Supprime) return "Un projet supprimé est en lecture seule.";
        var n = Etape(categorie);
        if (dalle.EtapesFaites >= n) return "Cette étape est validée : ses pièces sont figées.";
        if (dalle.EtapesFaites < n - 1) return "Cette étape n'est pas encore en cours.";
        return null;
    }
}

/// <summary>Photos des étapes 3, 5, 6 et 7. La catégorie est le numéro de l'étape.</summary>
public class FichiersPhotos(ProjetsDbContext db) : FichiersEtape(db)
{
    public const string Nom = "photo_etape";
    public static readonly int[] EtapesAvecPhoto = [3, 5, 6, 7];

    public override string Contexte => Nom;
    public override IReadOnlyList<string> Categories => ["3", "5", "6", "7"];
    public override bool ImagesSeulement => true;
    protected override int[] EtapesConcernees => EtapesAvecPhoto;
    protected override int Etape(string? categorie) => int.Parse(categorie!);
}

/// <summary>Fichier d'un rapport d'écrasement (étape 8). La cible est le rapport ; seul le dernier rapport reçoit des fichiers, tant que l'étape est en cours.</summary>
public class FichiersRapport(ProjetsDbContext db) : IContexteFichiers
{
    public const string Nom = "rapport_ecrasement";
    public const int NumeroEtape = 8;

    public string Contexte => Nom;
    public string? FamillePiece => EntitesPiecesProjets.RapportEcrasement;
    public IReadOnlyList<string> Categories => [];

    public async Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) =>
        await ProjetsFichiers.DeLaDalleAsync(db, await db.RapportsEcrasement.AsNoTracking().Where(x => x.Id == cibleId).Select(x => (Guid?)x.DalleId).FirstOrDefaultAsync(ct), ct);
    public bool PeutDeposer(ClaimsPrincipal user) =>
        user.Peut(Droits.Etape(NumeroEtape));

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var r = await db.RapportsEcrasement.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cibleId, ct);
        if (r is null) return "Saisissez d'abord la valeur du rapport d'écrasement.";
        var dalle = await db.Dalles.AsNoTracking().FirstAsync(d => d.Id == r.DalleId, ct);
        var projet = await db.Projets.AsNoTracking().FirstAsync(p => p.Id == dalle.ProjetId, ct);
        if (projet.Supprime) return "Un projet supprimé est en lecture seule.";
        if (dalle.EtapesFaites >= NumeroEtape) return "Cette étape est validée : ses pièces sont figées.";
        if (dalle.EtapesFaites < NumeroEtape - 1) return "Cette étape n'est pas encore en cours.";
        if (await db.RapportsEcrasement.AnyAsync(x => x.DalleId == r.DalleId && x.Numero > r.Numero, ct)) return "Ce rapport a été remplacé : il est gardé tel quel dans l'historique.";
        return null;
    }
}

/// <summary>Pièces de l'étude d'une dalle : déposées par les ingénieurs affectés et par les responsables, figées une fois l'étude terminée.</summary>
public class FichiersEtude(ProjetsDbContext db) : IContexteFichiers
{
    public string Contexte => EtudeDalle.Contexte;
    public string? FamillePiece => "dalles";

    public async Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) => await ProjetsFichiers.DeLaDalleAsync(db, cibleId, ct);
    public IReadOnlyList<string> Categories => EtudeDalle.Pieces.Select(p => p.Code).ToArray();
    public bool PeutDeposer(ClaimsPrincipal user) => user.Peut(Droits.Etudes);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        var dalle = await db.Dalles.AsNoTracking().FirstOrDefaultAsync(d => d.Id == cibleId, ct);
        if (dalle is null) return "Dalle introuvable.";
        var projet = await db.Projets.AsNoTracking().FirstAsync(p => p.Id == dalle.ProjetId, ct);
        if (projet.Supprime) return "Un projet supprimé est en lecture seule.";
        if (dalle.EtudeTermineeLe is not null) return "Cette étude est terminée : ses pièces sont figées.";
        return null;
    }

    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default)
    {
        if (await RefusAsync(cibleId, categorie, ct) is { } refus) return refus;
        var id = user.UserId();
        var affecte = await db.AffectationsEtude.AsNoTracking().AnyAsync(a => a.DalleId == cibleId && a.UserId == id && a.Fin == null, ct);
        return EtudeDalle.RefusDeposer(user.Peut(Droits.EtudesAffectation), affecte);
    }
}

/// <summary>
/// Exports ADAPT d'origine (PTTotal, RebarTotal), gardés avec la dalle pour être rouverts.
/// Ils entrent seulement par l'import, qui les lit : ni dépôt direct ni suppression.
/// </summary>
public class FichiersAdapt(ProjetsDbContext db) : IContexteFichiers
{
    public string Contexte => AdaptDalle.Contexte;
    public string? FamillePiece => "dalles";

    public async Task<Guid?> ProjetAsync(Guid cibleId, CancellationToken ct = default) => await ProjetsFichiers.DeLaDalleAsync(db, cibleId, ct);
    public IReadOnlyList<string> Categories => [AdaptDalle.CategoriePt, AdaptDalle.CategorieRebar, AdaptDalle.CategoriePtPreExecution, AdaptDalle.CategorieRebarPreExecution];
    public bool PeutDeposer(ClaimsPrincipal user) => false;
    public Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default) =>
        Task.FromResult<string?>("Les exports ADAPT se déposent par l'import, depuis le devis ou la fiche de la dalle.");
}

/// <summary>Projet d'une cible de fichier rattachée à une dalle (décidé le 2026-12-14 : fichiers des projets d'un commercial limité).</summary>
internal static class ProjetsFichiers
{
    public static async Task<Guid?> DeLaDalleAsync(ProjetsDbContext db, Guid? dalleId, CancellationToken ct) =>
        dalleId is not { } id ? null : await db.Dalles.AsNoTracking().Where(d => d.Id == id).Select(d => (Guid?)d.ProjetId).FirstOrDefaultAsync(ct);
}
