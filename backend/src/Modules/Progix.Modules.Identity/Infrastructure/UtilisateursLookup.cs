using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Identity.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Identity.Infrastructure;

public class UtilisateursLookup(UserManager<AppUser> users, HabilitationsService droits, IdentityModuleDbContext db) : IUtilisateursLookup
{
    /// <summary>Fonctions qui remplissent la condition sur leurs droits.</summary>
    private async Task<IEnumerable<string>> FonctionsAsync(Func<Droits.Profil, bool> condition, CancellationToken ct) =>
        (await droits.FonctionsAsync(ct)).Values.Where(f => condition(f.Profil)).Select(f => f.Code);

    // Le rôle renvoyé est le code de la fonction de la personne.
    public async Task<IReadOnlyList<UtilisateurFiche>> ParQualiteAsync(string qualite, CancellationToken ct = default)
    {
        var liste = new List<UtilisateurFiche>();
        foreach (var code in await FonctionsAsync(p => p.Qualites.Contains(qualite), ct))
            liste.AddRange((await users.GetUsersInRoleAsync(code)).Where(u => u.IsActive).Select(u => new UtilisateurFiche(u.Id, u.FullName, code)));
        return liste.DistinctBy(u => u.Id).OrderBy(u => u.Nom).ToList();
    }

    public async Task<IReadOnlyList<Presence>> PresencesParQualiteAsync(string qualite, CancellationToken ct = default)
    {
        var liste = new List<Presence>();
        foreach (var code in await FonctionsAsync(p => p.Qualites.Contains(qualite), ct))
            liste.AddRange((await users.GetUsersInRoleAsync(code)).Select(u => new Presence(u.Id, u.FullName, code, u.IsActive, u.DateArrivee, u.DateDepart)));
        return liste.DistinctBy(u => u.Id).OrderBy(u => u.Nom).ToList();
    }

    public async Task<IReadOnlyList<UtilisateurFiche>> AvecDroitAsync(string fonctionnalite, int niveau = Droits.Consultation, CancellationToken ct = default)
    {
        var liste = new List<UtilisateurFiche>();
        foreach (var code in await FonctionsAsync(p => p.NiveauEffectif(fonctionnalite) >= niveau, ct))
            liste.AddRange((await users.GetUsersInRoleAsync(code)).Where(u => u.IsActive).Select(u => new UtilisateurFiche(u.Id, u.FullName, code)));
        return liste.DistinctBy(u => u.Id).OrderBy(u => u.Nom).ToList();
    }

    public async Task<IReadOnlyList<FonctionResume>> FonctionsAsync(CancellationToken ct = default) =>
        (await droits.FonctionsAsync(ct)).Values.OrderBy(f => f.Label).Select(f => new FonctionResume(f.Code, f.Label)).ToList();

    public async Task<IReadOnlyList<UtilisateurFiche>> ParFonctionsAsync(IEnumerable<string> fonctions, CancellationToken ct = default)
    {
        var liste = new List<UtilisateurFiche>();
        foreach (var code in fonctions.Distinct())
            liste.AddRange((await users.GetUsersInRoleAsync(code)).Where(u => u.IsActive).Select(u => new UtilisateurFiche(u.Id, u.FullName, code)));
        return liste.DistinctBy(u => u.Id).OrderBy(u => u.Nom).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, string?>> EntitesImposeesAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var liste = ids.Distinct().ToList();
        return await users.Users.Where(u => liste.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Entite, ct);
    }

    public async Task<bool> VerifierMotDePasseAsync(Guid userId, string motDePasse)
    {
        var u = await users.FindByIdAsync(userId.ToString());
        return u is { IsActive: true } && await users.CheckPasswordAsync(u, motDePasse);
    }

    public async Task<IReadOnlyList<UtilisateurActif>> ActifsAsync(CancellationToken ct = default) =>
        (await (from u in db.Users.AsNoTracking()
                join ur in db.UserRoles on u.Id equals ur.UserId
                join r in db.Roles on ur.RoleId equals r.Id
                where u.IsActive
                select new UtilisateurActif(u.Id, u.FullName, r.Label)).ToListAsync(ct)).DistinctBy(u => u.Id).OrderBy(u => u.Nom).ToList();
}
