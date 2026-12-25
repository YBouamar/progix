using Microsoft.EntityFrameworkCore;
using Progix.Modules.Identity.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Identity.Infrastructure;

/// <summary>Lecture, enregistrement et reprise des droits des fonctions dynamiques.</summary>
public static class DroitsFonctions
{
    /// <summary>Droits d'une fonction d'après la table des droits et ses réglages.</summary>
    public static Droits.Profil Profil(AppRole r, IEnumerable<DroitFonction> droits) =>
        new(r.AccesComplet, droits.Where(d => d.Niveau > Droits.Aucun && Droits.Trouver(d.Fonctionnalite) is not null)
                .ToDictionary(d => d.Fonctionnalite, d => Math.Min(d.Niveau, Droits.Trouver(d.Fonctionnalite)!.Maximum)),
            r.Qualites, r.SeulementAffectations, r.PageArrivee);

    /// <summary>Remplace les droits d'une fonction par ceux du profil.</summary>
    public static async Task AppliquerAsync(IdentityModuleDbContext db, AppRole r, Droits.Profil p, CancellationToken ct = default)
    {
        db.Droits.RemoveRange(await db.Droits.Where(d => d.RoleId == r.Id).ToListAsync(ct));
        foreach (var (code, niveau) in p.Niveaux.Where(x => x.Value > Droits.Aucun && Droits.Trouver(x.Key) is not null))
            db.Droits.Add(new DroitFonction { RoleId = r.Id, Fonctionnalite = code, Niveau = Math.Min(niveau, Droits.Trouver(code)!.Maximum) });
        r.AccesComplet = p.AccesComplet;
        r.Qualites = [.. p.Qualites];
        r.SeulementAffectations = p.SeulementAffectations;
        r.PageArrivee = p.PageArrivee;
        r.DroitsInitialises = true;
        r.VersionDroits = Droits.VersionCatalogue;
    }

    /// <summary>
    /// Reprise unique des fonctions existantes : une fonction d'origine reçoit exactement ses droits codés d'avant,
    /// une fonction créée ceux de sa fonction de référence ajustés par ses habilitations par module.
    /// </summary>
    public static async Task InitialiserAsync(IdentityModuleDbContext db, CancellationToken ct = default)
    {
        var aReprendre = await db.Roles.Where(r => (!r.DroitsInitialises || r.VersionDroits < Droits.VersionCatalogue) && r.Name != null).ToListAsync(ct);
        if (aReprendre.Count == 0) return;
        // Une fonction réglée à la main garde ses réglages : seule sa version avance. Une fonction d'origine reçoit en plus,
        // à leur niveau d'origine, les fonctionnalités des groupes apportés depuis sa version (activité commerciale en version 9, demandes de devis en 10).
        var existants = await db.Droits.AsNoTracking().Select(d => new { d.RoleId, d.Fonctionnalite }).ToListAsync(ct);
        foreach (var r in aReprendre.Where(r => r.ReglageManuel && r.DroitsInitialises))
        {
            if (Roles.Find(r.Name!) is not null && r.Base is null)
                foreach (var (code, niveau) in Completements(r.Name!, r.VersionDroits))
                    if (!existants.Any(e => e.RoleId == r.Id && e.Fonctionnalite == code))
                        db.Droits.Add(new DroitFonction { RoleId = r.Id, Fonctionnalite = code, Niveau = niveau });
            r.VersionDroits = Droits.VersionCatalogue;
        }
        aReprendre = aReprendre.Where(r => !(r.ReglageManuel && r.DroitsInitialises)).ToList();
        var regles = await db.Habilitations.AsNoTracking().ToListAsync(ct);
        foreach (var r in aReprendre)
        {
            var profil = r.Base is null
                ? Droits.Origine(r.Name!)
                : Droits.Reprise(r.Base, m => regles.FirstOrDefault(h => h.RoleId == r.Id && h.Module == m)?.Niveau);
            await AppliquerAsync(db, r, profil, ct);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Fonctionnalités des groupes apportés après la version <paramref name="depuis"/>, au niveau d'origine de la fonction.</summary>
    public static IEnumerable<(string Code, int Niveau)> Completements(string fonction, int depuis) =>
        Droits.GroupesCompletes.Where(g => g.Key > depuis)
            .SelectMany(g => Droits.Catalogue.Where(f => f.Groupe == g.Value))
            // Fonctionnalités isolées d'une version (demandes de devis en version 10), hors des groupes déjà complétés.
            .Concat(Droits.FonctionnalitesCompletees.Where(v => v.Key > depuis && (!Droits.FonctionsCompletees.TryGetValue(v.Key, out var seules) || seules.Contains(fonction))).SelectMany(v => v.Value).Select(Droits.Trouver).OfType<Droits.Fonctionnalite>())
            .DistinctBy(f => f.Code)
            .Select(f => (f.Code, f.NiveauOrigine(fonction)))
            .Where(x => x.Item2 > Droits.Aucun);
}
