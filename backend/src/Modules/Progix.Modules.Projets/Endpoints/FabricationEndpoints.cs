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
/// Zones à fabriquer de tous les projets hors post-tension (lot 4, étape 4), pour l'écran de la production : zones dont la fabrication est
/// l'étape courante, et zones fabriquées dont aucune étape suivante n'est encore faite (les zones livrées n'y figurent plus).
/// </summary>
public static class FabricationEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/fabrication/zones", async (ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var projets = await db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime && p.Activite != Activites.PostTension).OrderBy(p => p.Code).ToListAsync();
            var codes = projets.Select(p => p.Activite).Distinct().ToList();
            var activites = await db.Activites.AsNoTracking().Include(a => a.Etapes).Where(a => codes.Contains(a.Code)).ToDictionaryAsync(a => a.Code);
            var ids = projets.Select(p => p.Id).ToList();
            var dalles = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).OrderBy(d => d.Numero).ToListAsync();
            var dalleIds = dalles.Select(d => d.Id).ToList();
            var faites = (await db.EtapesZone.AsNoTracking().Where(l => dalleIds.Contains(l.DalleId) && l.FaitLe != null).Select(l => new { l.DalleId, l.EtapeActiviteId }).ToListAsync())
                .ToLookup(l => l.DalleId, l => l.EtapeActiviteId);
            var besoins = (await db.BesoinsZone.AsNoTracking().Where(b => dalleIds.Contains(b.DalleId)).ToListAsync()).ToLookup(b => b.DalleId);
            var lots = (await db.LotsZone.AsNoTracking().Where(l => dalleIds.Contains(l.DalleId)).ToListAsync()).ToLookup(l => l.DalleId);
            var zones = new List<object>();
            foreach (var p in projets)
            {
                if (!activites.TryGetValue(p.Activite, out var a)) continue;
                var etapes = a.Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
                if (etapes.FirstOrDefault(e => e.Nature == NaturesEtape.Fabrication) is not { } fab) continue;
                foreach (var d in dalles.Where(x => x.ProjetId == p.Id))
                {
                    var f = faites[d.Id].ToHashSet();
                    var prochaine = SuiviActivite.Prochaine(etapes, f);
                    var fabriquee = f.Contains(fab.Id);
                    // Fabriquée : affichée tant qu'aucune étape après la fabrication n'est faite. Une zone livrée (étape de livraison faite,
                    // bon de livraison émis) n'est plus à fabriquer, même si sa pose reste à faire (AN-12).
                    var apresFaite = etapes.Any(e => e.Ordre > fab.Ordre && f.Contains(e.Id));
                    if (prochaine?.Id != fab.Id && !(fabriquee && prochaine is not null && !apresFaite)) continue;
                    var bz = besoins[d.Id].ToList();
                    var lz = lots[d.Id].ToList();
                    zones.Add(new
                    {
                        projetId = p.Id, projet = $"{p.Code} · {p.Libelle}", bloque = p.Bloque, activite = a.Libelle, dalleId = d.Id, reference = $"{p.Code}-{d.Suffixe}",
                        emplacement = string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau), d.Detail }.Where(s => !string.IsNullOrWhiteSpace(s))), lieu = d.Emplacement, detail = d.Detail, surface = d.Surface,
                        etat = fabriquee ? "fabriquee" : bz.Count == 0 ? "a_prevoir" : "en_cours",
                        besoins = bz.Select(b => new { designation = b.Designation, unite = b.Unite, quantite = b.Quantite, rattache = lz.Where(l => l.ArticleId == b.ArticleId).Sum(l => l.Quantite) }),
                    });
                }
            }
            return Results.Ok(zones);
        }).WithTags("Projets - suivi par activité").RequireAuthorization()
          .Exige(u => u.Peut(Droits.ProductionDeclarations) || u.Peut(Droits.Projets), "Votre fonction n'a pas accès à la fabrication des zones.");
    }
}
