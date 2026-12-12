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
/// ou un technicien limité à ses affectations ne voit que les projets de son équipe.
/// </summary>
public static class InterventionsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/interventions", async (bool? terminees, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var services = await db.Activites.AsNoTracking().Include(a => a.Etapes).Where(a => a.Prestation).ToDictionaryAsync(a => a.Code);
            var codes = services.Keys.ToList();
            var projets = db.Projets.AsNoTracking().Where(p => !p.Supprime && codes.Contains(p.Activite));
            if (user.SeulementAffectations())
            {
                var moi = user.UserId();
                var miens = db.Affectations.Where(a => a.UserId == moi && a.Fin == null).Select(a => a.ProjetId);
                projets = projets.Where(p => miens.Contains(p.Id));
            }
            var liste = await projets.ToListAsync();
            var ids = liste.Select(p => p.Id).ToList();
            var dalles = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).ToListAsync();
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
                    projetId = p.Id, projet = $"{p.Code} · {p.Libelle}", ville = p.Ville, bloque = p.Bloque, activite = services[p.Activite].Libelle,
                    dalleId = d.Id, reference = $"{p.Code}-{d.Suffixe}",
                    emplacement = string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau), d.Detail }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    datePrevue = d.DatePrevue, faites = etapes.Count(e => f.Contains(e.Id)), total = etapes.Count, courante = prochaine?.Libelle,
                    equipe = equipe[p.Id].ToList(),
                };
            }).Where(z => terminees == true || z.courante is not null)
              .OrderBy(z => z.datePrevue is null).ThenBy(z => z.datePrevue).ThenBy(z => z.reference).ToList();
            return Results.Ok(zones);
        }).WithTags("Projets - suivi par activité").RequireAuthorization().Exige(Droits.Projets);
    }
}
