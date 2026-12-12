using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Application;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record EtapeZoneInput(string? Remarque);

/// <summary>
/// Suivi des projets hors post-tension (lot 4 BECOMAR, étape 2) : chaque zone (dalle) avance dans les étapes actives de l'activité du projet,
/// dans l'ordre. Une étape simple se fait par un clic de qui la réalise, après dépôt du document exigé ; elle se défait à rebours.
/// </summary>
public static class SuiviActiviteEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projets/{id:guid}/suivi-activite").WithTags("Projets - suivi par activité").RequireAuthorization();

        g.MapGet("/", async (Guid id, ProjetsDbContext db, IFichiersLookup fichiers, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            if (p.Activite == Activites.PostTension) return ProjetsEndpoints.Conflit("Ce projet suit les 11 étapes de la post-tension.");
            var activite = await db.Activites.AsNoTracking().Include(a => a.Etapes).FirstAsync(a => a.Code == p.Activite);
            var etapes = activite.Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
            var dalles = await db.Dalles.AsNoTracking().Where(d => d.ProjetId == id).OrderBy(d => d.Numero).ToListAsync();
            var lignes = await LignesAsync(db, dalles.Select(d => d.Id).ToList(), etapes);
            var noms = (await users.FonctionsAsync()).ToDictionary(f => f.Code, f => f.Label);
            var fonction = user.FindFirstValue(ClaimTypes.Role);
            var zones = new List<object>();
            foreach (var d in dalles)
            {
                var faites = lignes.Where(l => l.DalleId == d.Id && l.Fait).Select(l => l.EtapeActiviteId).ToHashSet();
                var prochaine = SuiviActivite.Prochaine(etapes, faites);
                var detail = new List<object>();
                foreach (var e in etapes)
                {
                    var l = lignes.First(x => x.DalleId == d.Id && x.EtapeActiviteId == e.Id);
                    detail.Add(new
                    {
                        etapeZoneId = l.Id, etapeId = e.Id, fait = l.Fait, faitPar = l.FaitPar, faitLe = l.FaitLe, remarque = l.Remarque,
                        documents = e.DocumentExige is null ? 0 : await fichiers.NombreAsync(FichiersEtapeZone.Nom, l.Id),
                        courante = prochaine?.Id == e.Id, peutRealiser = prochaine?.Id == e.Id && !p.Supprime && SuiviActivite.PeutRealiser(e, fonction, user.AAccesComplet()),
                    });
                }
                zones.Add(new
                {
                    dalleId = d.Id, reference = $"{p.Code}-{d.Suffixe}", emplacement = string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau), d.Detail }.Where(s => !string.IsNullOrWhiteSpace(s))),
                    surface = d.Surface, faites = etapes.Count(e => faites.Contains(e.Id)), total = etapes.Count, courante = prochaine?.Libelle, etapes = detail,
                });
            }
            return Results.Ok(new
            {
                activite = new { code = activite.Code, libelle = activite.Libelle },
                etapes = etapes.Select(e => new { id = e.Id, libelle = e.Libelle, nature = e.Nature, documentExige = e.DocumentExige, fonctions = e.Fonctions.Select(f => noms.GetValueOrDefault(f, f)) }),
                zones, peutDefaire = !p.Supprime && user.Peut(Droits.EtapeDeverrouillage),
            });
        });

        g.MapPost("/{ezid:guid}/faire", async (Guid id, Guid ezid, EtapeZoneInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            var (p, ez, etapes, refusCtx) = await ContexteAsync(db, id, ezid);
            if (refusCtx is not null) return refusCtx;
            var etape = etapes.First(e => e.Id == ez!.EtapeActiviteId);
            var faites = await FaitesAsync(db, ez!.DalleId);
            var documents = etape.DocumentExige is null ? 0 : await fichiers.NombreAsync(FichiersEtapeZone.Nom, ez.Id);
            var peut = SuiviActivite.PeutRealiser(etape, user.FindFirstValue(ClaimTypes.Role), user.AAccesComplet());
            if (SuiviActivite.Refus(etape, SuiviActivite.Prochaine(etapes, faites), peut, documents) is { } refus) return ProjetsEndpoints.Conflit(refus);
            ez.FaitLe = DateTime.UtcNow; ez.FaitPar = user.UserName(); ez.Remarque = string.IsNullOrWhiteSpace(input.Remarque) ? null : input.Remarque.Trim();
            ez.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = ez.Id });
        });

        // Retour en arrière : la dernière étape faite de la zone se défait, avec un motif tracé dans la messagerie du projet.
        g.MapPost("/{ezid:guid}/defaire", async (Guid id, Guid ezid, MotifInput input, ProjetsDbContext db, ClaimsPrincipal user) =>
        {
            var (p, ez, etapes, refusCtx) = await ContexteAsync(db, id, ezid);
            if (refusCtx is not null) return refusCtx;
            if (string.IsNullOrWhiteSpace(input.Motif)) return ProjetsEndpoints.Conflit("Le motif du retour en arrière est obligatoire.");
            var etape = etapes.First(e => e.Id == ez!.EtapeActiviteId);
            if (SuiviActivite.Derniere(etapes, await FaitesAsync(db, ez!.DalleId)) is not { } derniere || derniere.Id != etape.Id)
                return ProjetsEndpoints.Conflit("Seule la dernière étape faite de la zone se défait.");
            if (etape.Nature != NaturesEtape.Simple) return ProjetsEndpoints.Conflit($"« {etape.Libelle} » ne se défait pas ici.");
            var dalle = await db.Dalles.AsNoTracking().FirstAsync(d => d.Id == ez.DalleId);
            db.Remarques.Add(new Remarque
            {
                ProjetId = p!.Id, AuteurId = user.UserId(), AuteurNom = user.UserName(), AuteurRole = user.RoleLabel(),
                Texte = $"Étape « {etape.Libelle} » défaite sur {p.Code}-{dalle.Suffixe} (faite le {ez.FaitLe:dd/MM/yyyy} par {ez.FaitPar}). Motif : {input.Motif.Trim()}",
            });
            ez.FaitLe = null; ez.FaitPar = null; ez.Remarque = null; ez.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = ez.Id });
        }).Exige(Droits.EtapeDeverrouillage);
    }

    /// <summary>Lignes d'avancement des zones pour les étapes actives, créées au besoin (zone ou étape nouvelle).</summary>
    private static async Task<List<EtapeZone>> LignesAsync(ProjetsDbContext db, List<Guid> dalles, List<EtapeActivite> etapes)
    {
        var lignes = await db.EtapesZone.Where(l => dalles.Contains(l.DalleId)).ToListAsync();
        var nouvelles = dalles.SelectMany(d => etapes.Where(e => !lignes.Any(l => l.DalleId == d && l.EtapeActiviteId == e.Id))
            .Select(e => new EtapeZone { DalleId = d, EtapeActiviteId = e.Id })).ToList();
        if (nouvelles.Count > 0)
        {
            db.EtapesZone.AddRange(nouvelles);
            await db.SaveChangesAsync();
            lignes.AddRange(nouvelles);
        }
        return lignes;
    }

    private static async Task<HashSet<Guid>> FaitesAsync(ProjetsDbContext db, Guid dalle) =>
        (await db.EtapesZone.AsNoTracking().Where(l => l.DalleId == dalle && l.FaitLe != null).Select(l => l.EtapeActiviteId).ToListAsync()).ToHashSet();

    private static async Task<(Projet? Projet, EtapeZone? Ligne, List<EtapeActivite> Etapes, IResult? Refus)> ContexteAsync(ProjetsDbContext db, Guid projet, Guid ligne)
    {
        var p = await db.Projets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == projet);
        if (p is null) return (null, null, [], Results.NotFound());
        if (p.Supprime) return (p, null, [], ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule."));
        if (p.Bloque) return (p, null, [], ProjetsEndpoints.Conflit("Le projet est bloqué : son suivi est suspendu."));
        var ez = await db.EtapesZone.FirstOrDefaultAsync(x => x.Id == ligne);
        if (ez is null || !await db.Dalles.AnyAsync(d => d.Id == ez.DalleId && d.ProjetId == projet)) return (p, null, [], Results.NotFound());
        var activite = await db.Activites.AsNoTracking().Include(a => a.Etapes).FirstAsync(a => a.Code == p.Activite);
        var etapes = activite.Etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ToList();
        if (etapes.All(e => e.Id != ez.EtapeActiviteId)) return (p, null, [], ProjetsEndpoints.Conflit("Cette étape n'est plus active dans l'activité du projet."));
        return (p, ez, etapes, null);
    }
}
