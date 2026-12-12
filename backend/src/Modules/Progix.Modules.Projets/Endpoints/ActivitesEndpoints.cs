using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public record EtapeActiviteInput(Guid? Id, string? Libelle, string? Nature, List<string>? Fonctions, string? DocumentExige, bool Actif = true);
public record ActiviteInput(string? Code, string? Libelle, bool Actif, List<EtapeActiviteInput>? Etapes, List<Guid>? ArticleIds = null, bool Prestation = false);
public record ActivitesInput(List<ActiviteInput>? Activites);

/// <summary>
/// Activités des projets et leurs étapes (lot 4 BECOMAR) : liste lisible par tous (création de projet), réglée par la fonctionnalité
/// « Activités et étapes ». La post-tension figure dans la liste mais garde son suivi en 11 étapes : ni son nom ni ses étapes ne changent.
/// </summary>
public static class ActivitesEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/parametres/activites").WithTags("Paramétrage").RequireAuthorization();

        g.MapGet("/", async (ProjetsDbContext db, IUtilisateursLookup users, ILotsProductionLookup production, ClaimsPrincipal user) =>
            Results.Ok(await Vue(db, users, production, user.Peut(Droits.Activites, Droits.Modification))));

        // Toute la liste est renvoyée et enregistrée d'un coup : ordre des activités, et de leurs étapes.
        g.MapPut("/", async (ActivitesInput input, ProjetsDbContext db, IUtilisateursLookup users, ILotsProductionLookup production, ClaimsPrincipal user) =>
        {
            var liste = input.Activites ?? [];
            var existantes = await db.Activites.Include(a => a.Etapes).ToListAsync();
            if (liste.Any(a => a.Code is { } c && existantes.All(e => e.Code != c))) return ProjetsEndpoints.Conflit("Une activité de la liste n'existe plus : rechargez la page.");
            if (liste.All(a => a.Code != Activites.PostTension)) return ProjetsEndpoints.Conflit("La post-tension ne se retire pas.");
            if (liste.Any(a => string.IsNullOrWhiteSpace(a.Libelle))) return ProjetsEndpoints.Conflit("Chaque activité a un nom.");
            if (liste.GroupBy(a => a.Libelle!.Trim().ToUpperInvariant()).FirstOrDefault(x => x.Count() > 1) is { } doublon)
                return ProjetsEndpoints.Conflit($"L'activité « {doublon.First().Libelle!.Trim()} » figure deux fois.");
            var fonctions = (await users.FonctionsAsync()).Select(f => f.Code).ToHashSet();
            var produits = (await production.ArticlesProduitsAsync()).Select(a => a.Id).ToHashSet();
            if (liste.SelectMany(a => a.ArticleIds ?? []).Any(a => !produits.Contains(a))) return ProjetsEndpoints.Conflit("Un article choisi n'est plus un article produit : rechargez la page.");
            foreach (var a in liste.Where(a => a.Code != Activites.PostTension))
            {
                var etapes = (a.Etapes ?? []).Select(e => (e.Libelle ?? "", e.Nature ?? "", e.Actif)).ToList();
                if (a.Actif && Activites.RefusEtapes(a.Libelle!.Trim(), etapes) is { } refus) return ProjetsEndpoints.Conflit(refus);
                if ((a.Etapes ?? []).SelectMany(e => e.Fonctions ?? []).FirstOrDefault(f => !fonctions.Contains(f)) is { } inconnue)
                    return ProjetsEndpoints.Conflit($"La fonction « {inconnue} » n'existe plus : rechargez la page.");
            }
            // Une activité portée par un projet ne se supprime pas : elle se désactive.
            var retirees = existantes.Where(e => liste.All(a => a.Code != e.Code)).ToList();
            var codesRetires = retirees.Select(r => r.Code).ToList();
            if (await db.Projets.Where(p => codesRetires.Contains(p.Activite)).GroupBy(p => p.Activite).Select(x => new { x.Key, Nb = x.Count() }).FirstOrDefaultAsync() is { } u)
                return ProjetsEndpoints.Conflit($"L'activité « {retirees.First(r => r.Code == u.Key).Libelle} » est portée par {u.Nb} projet(s) : désactivez-la au lieu de la supprimer.");
            db.Activites.RemoveRange(retirees);
            var pris = existantes.Select(e => e.Code).ToHashSet();
            for (var i = 0; i < liste.Count; i++)
            {
                var entree = liste[i];
                var a = existantes.FirstOrDefault(e => e.Code == entree.Code);
                if (a is null) db.Activites.Add(a = new Activite { Code = Activites.Code(entree.Libelle!, pris) });
                a.Ordre = i; a.UpdatedAt = DateTime.UtcNow;
                if (a.Code == Activites.PostTension) { a.Actif = true; continue; }
                a.Libelle = entree.Libelle!.Trim(); a.Actif = entree.Actif;
                a.ArticleIds = (entree.ArticleIds ?? []).Distinct().ToList();
                a.Prestation = entree.Prestation;
                var gardees = (entree.Etapes ?? []).Where(e => e.Id is not null).Select(e => e.Id!.Value).ToHashSet();
                db.EtapesActivite.RemoveRange(a.Etapes.Where(e => !gardees.Contains(e.Id)));
                var etapes = entree.Etapes ?? [];
                for (var j = 0; j < etapes.Count; j++)
                {
                    var e = etapes[j];
                    var etape = a.Etapes.FirstOrDefault(x => x.Id == e.Id);
                    if (etape is null) { etape = new EtapeActivite { ActiviteId = a.Id }; a.Etapes.Add(etape); if (existantes.Contains(a)) db.EtapesActivite.Add(etape); }
                    etape.Ordre = j; etape.Libelle = e.Libelle!.Trim(); etape.Nature = e.Nature!; etape.Actif = e.Actif;
                    etape.Fonctions = (e.Fonctions ?? []).Distinct().ToList();
                    etape.DocumentExige = string.IsNullOrWhiteSpace(e.DocumentExige) ? null : e.DocumentExige.Trim();
                    etape.UpdatedAt = DateTime.UtcNow;
                }
            }
            await db.SaveChangesAsync();
            return Results.Ok(await Vue(db, users, production, true));
        }).Exige(Droits.Activites, Droits.Modification);
    }

    private static async Task<object> Vue(ProjetsDbContext db, IUtilisateursLookup users, ILotsProductionLookup production, bool modifiable)
    {
        var activites = await db.Activites.AsNoTracking().Include(a => a.Etapes).OrderBy(a => a.Ordre).ToListAsync();
        var projets = await db.Projets.Where(p => !p.Supprime).GroupBy(p => p.Activite).Select(x => new { x.Key, Nb = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Nb);
        var fonctions = await users.FonctionsAsync();
        return new
        {
            modifiable,
            activites = activites.Select(a => new
            {
                code = a.Code, libelle = a.Libelle, actif = a.Actif, articleIds = a.ArticleIds, prestation = a.Prestation, postTension = a.Code == Activites.PostTension, projets = projets.GetValueOrDefault(a.Code),
                etapes = a.Etapes.OrderBy(e => e.Ordre).Select(e => new { id = e.Id, libelle = e.Libelle, nature = e.Nature, fonctions = e.Fonctions, documentExige = e.DocumentExige, actif = e.Actif }),
            }),
            fonctions = fonctions.Select(f => new { code = f.Code, label = f.Label }),
            natures = NaturesEtape.Labels.Select(n => new { code = n.Key, label = n.Value }),
            // Articles produits à l'usine, à lier aux activités pour l'étape de fabrication.
            articles = (await production.ArticlesProduitsAsync()).Select(a => new { id = a.Id, code = a.Code, designation = a.Designation, unite = a.Unite, actif = a.Actif }),
        };
    }
}
