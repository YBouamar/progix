using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Interventions des services (lot 5) : zones des projets de service, triées par date prévue (les zones sans date à la fin). Un ingénieur
/// ou un technicien limité à ses affectations ne voit que les projets de son équipe. Filtres (décidé le 2026-12-13) : période sur la date
/// prévue (du, au, bornes comprises ; une zone sans date en sort), technicien affecté au projet, projet. Page ouverte à qui consulte les
/// projets, et au responsable des chantiers par le droit « Interventions ». Filtre par activité (décidé le 2026-12-14) : chaque activité
/// de service a sa page (inspection sous Technique, renforcement et réparation sous Chantier).
/// </summary>
public static class InterventionsEndpoints
{
    internal const string RefusAcces = "Votre fonction n'a pas accès à la page Interventions.";

    /// <summary>Accès à la page : le droit propre, ou la consultation des projets (accès d'avant la décision du 2026-12-13).</summary>
    internal static bool PeutVoir(ClaimsPrincipal u) => u.Peut(Droits.Interventions) || u.Peut(Droits.Projets);

    /// <summary>
    /// Projets de service visibles par la personne : sa société, et ses affectations si elle y est limitée ; pour un commercial limité,
    /// les projets qui le concernent (décidé le 2026-12-14).
    /// </summary>
    private static async Task<IQueryable<Projet>> ProjetsServicesAsync(ProjetsDbContext db, ClaimsPrincipal user, List<string> codes, IDevisLookup devis, IPortefeuilleCommercial portefeuille)
    {
        var projets = db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime && codes.Contains(p.Activite));
        if (user.CommercialLimite()) return await PerimetreCommercial.FiltrerAsync(projets, user, db, devis, portefeuille);
        if (user.SeulementAffectations())
        {
            var moi = user.UserId();
            var miens = db.Affectations.Where(a => a.UserId == moi && a.Fin == null).Select(a => a.ProjetId);
            projets = projets.Where(p => miens.Contains(p.Id));
        }
        return projets;
    }

    /// <summary>
    /// Activités de service retenues : toutes, ou la seule demandée (décidé le 2026-12-14 : une page par activité, l'inspection sous Technique,
    /// le renforcement et la réparation sous Chantier). Une activité inconnue ou qui n'est pas une prestation ne retient rien.
    /// </summary>
    internal static List<string> CodesRetenus(IEnumerable<string> services, string? activite) =>
        string.IsNullOrWhiteSpace(activite) ? services.ToList() : services.Where(c => c == activite.Trim()).ToList();

    /// <summary>Vrai si la zone entre dans la période : sans borne, toujours ; avec une borne, la date prévue doit exister et la respecter.</summary>
    internal static bool DansPeriode(DateOnly? datePrevue, DateOnly? du, DateOnly? au) =>
        (du is null && au is null) || (datePrevue is { } d && (du is null || d >= du) && (au is null || d <= au));

    public static void Map(IEndpointRouteBuilder app)
    {
        // Valeurs proposées par les filtres : projets de service visibles et techniciens qui y sont affectés.
        app.MapGet("/api/interventions/filtres", async (string? activite, ProjetsDbContext db, IDevisLookup devis, IPortefeuilleCommercial portefeuille, ClaimsPrincipal user) =>
        {
            var codes = CodesRetenus(await db.Activites.AsNoTracking().Where(a => a.Prestation).Select(a => a.Code).ToListAsync(), activite);
            var liste = await (await ProjetsServicesAsync(db, user, codes, devis, portefeuille)).OrderBy(p => p.Code).Select(p => new { id = p.Id, code = p.Code, libelle = p.Libelle }).ToListAsync();
            var ids = liste.Select(p => p.id).ToList();
            var techniciens = await db.Affectations.AsNoTracking().Where(a => ids.Contains(a.ProjetId) && a.Fin == null && a.Fonction == Fonctions.Technicien)
                .Select(a => new { id = a.UserId, nom = a.UserNom }).Distinct().ToListAsync();
            return Results.Ok(new
            {
                projets = liste.Select(p => new { p.id, nom = $"{p.code} · {p.libelle}" }),
                techniciens = techniciens.GroupBy(t => t.id).Select(g => new { id = g.Key, nom = g.First().nom }).OrderBy(t => t.nom),
            });
        }).WithTags("Projets - suivi par activité").RequireAuthorization().Exige(PeutVoir, RefusAcces);

        app.MapGet("/api/interventions", async (bool? terminees, DateOnly? du, DateOnly? au, Guid? technicienId, Guid? projetId, string? activite, ProjetsDbContext db,
            IDevisLookup devis, IPortefeuilleCommercial portefeuille, ClaimsPrincipal user) =>
        {
            var services = await db.Activites.AsNoTracking().Include(a => a.Etapes).Where(a => a.Prestation).ToDictionaryAsync(a => a.Code);
            var codes = CodesRetenus(services.Keys, activite);
            var projets = await ProjetsServicesAsync(db, user, codes, devis, portefeuille);
            if (projetId is { } pid) projets = projets.Where(p => p.Id == pid);
            if (technicienId is { } tid)
            {
                var siens = db.Affectations.Where(a => a.UserId == tid && a.Fin == null && a.Fonction == Fonctions.Technicien).Select(a => a.ProjetId);
                projets = projets.Where(p => siens.Contains(p.Id));
            }
            var liste = await projets.ToListAsync();
            var ids = liste.Select(p => p.Id).ToList();
            var dalles = (await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).ToListAsync()).Where(d => DansPeriode(d.DatePrevue, du, au)).ToList();
            var dalleIds = dalles.Select(d => d.Id).ToList();
            var faites = (await db.EtapesZone.AsNoTracking().Where(l => dalleIds.Contains(l.DalleId) && l.FaitLe != null).Select(l => new { l.DalleId, l.EtapeActiviteId }).ToListAsync())
                .ToLookup(l => l.DalleId, l => l.EtapeActiviteId);
            var equipe = (await db.Affectations.AsNoTracking().Where(a => ids.Contains(a.ProjetId) && a.Fin == null && (a.Fonction == Fonctions.Ingenieur || a.Fonction == Fonctions.Technicien))
                .OrderBy(a => a.UserNom).ToListAsync()).ToLookup(a => a.ProjetId, a => a.UserNom);
            var zones = dalles.Select(d =>
            {
                var p = liste.First(x => x.Id == d.ProjetId);
                var etapes = services[p.Activite].Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
                var f = faites[d.Id].ToHashSet();
                var prochaine = SuiviActivite.Prochaine(etapes, f);
                return new
                {
                    projetId = p.Id, projet = $"{p.Code} · {p.Libelle}", ville = p.Ville, bloque = p.Bloque, activite = services[p.Activite].Libelle, activiteCode = p.Activite,
                    dalleId = d.Id, reference = $"{p.Code}-{d.Suffixe}",
                    emplacement = string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau), d.Detail }.Where(s => !string.IsNullOrWhiteSpace(s))), lieu = d.Emplacement, detail = d.Detail,
                    datePrevue = d.DatePrevue, faites = etapes.Count(e => f.Contains(e.Id)), total = etapes.Count, courante = prochaine?.Libelle,
                    equipe = equipe[p.Id].ToList(),
                };
            }).Where(z => terminees == true || z.courante is not null)
              .OrderBy(z => z.datePrevue is null).ThenBy(z => z.datePrevue).ThenBy(z => z.reference).ToList();
            return Results.Ok(zones);
        }).WithTags("Projets - suivi par activité").RequireAuthorization().Exige(PeutVoir, RefusAcces);
    }
}
