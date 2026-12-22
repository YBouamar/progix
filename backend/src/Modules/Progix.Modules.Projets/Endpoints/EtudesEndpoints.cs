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
/// Menu Étude : une étude par dalle de projet. L'ingénieur en chef, le chef de projet et le directeur y affectent les ingénieurs ;
/// un ingénieur affecté dépose les pièces et déclare l'étude terminée.
/// </summary>
public static class EtudesEndpoints
{
    public const int TaillePage = 20;

    /// <param name="Lancement">Date de lancement de l'étude (planification, décidée le 2026-12-14) ; aujourd'hui si elle n'est pas donnée.</param>
    public record AffecterInput(Guid UserId, DateOnly? Lancement = null);

    private static bool Voit(ClaimsPrincipal u) => u.Peut(Droits.Etudes);
    private static bool Affecte(ClaimsPrincipal u) => u.Peut(Droits.EtudesAffectation);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/etudes").WithTags("Étude").RequireAuthorization();

        // Liste des études : toutes les dalles des projets non supprimés, filtrées par état, texte ou ingénieur.
        g.MapGet("/", async (string? etat, string? q, Guid? ingenieur, string? role, int? page, [AsParameters] FiltresDalles filtres, ProjetsDbContext db, IUtilisateursLookup users, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            if (!Voit(user)) return Results.Forbid();
            var actives = db.AffectationsEtude.AsNoTracking().Where(a => a.Fin == null);
            // Ingénieurs du projet (devis, pré-exécution et exécution), affectés au niveau du projet (décidé le 2026-12-14).
            var duProjet = db.Affectations.AsNoTracking().Where(a => a.Fin == null && Fonctions.Ingenieurs.Contains(a.Fonction));
            var query = from d in filtres.Dalles(db.Dalles.AsNoTracking())
                        join p in filtres.Projets(db.Projets.AsNoTracking().DeLaSociete(user)) on d.ProjetId equals p.Id
                        where !p.Supprime
                        select new { d, p };
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                query = query.Where(x => EF.Functions.ILike(x.p.Code, like) || EF.Functions.ILike(x.p.Libelle, like) || EF.Functions.ILike(x.p.Ville ?? "", like));
            }
            // Filtre par ingénieur, dans le rôle choisi (décidé le 2026-12-14) : étude de la dalle, ingénieur du devis, ingénieur de pré-exécution
            // et d'exécution ; sans rôle, l'un des trois.
            if (ingenieur is { } u)
                query = role switch
                {
                    "etude" => query.Where(x => actives.Any(a => a.DalleId == x.d.Id && a.UserId == u)),
                    Fonctions.IngenieurDevis or Fonctions.Ingenieur => query.Where(x => duProjet.Any(a => a.ProjetId == x.p.Id && a.UserId == u && a.Fonction == role)),
                    _ => query.Where(x => actives.Any(a => a.DalleId == x.d.Id && a.UserId == u) || duProjet.Any(a => a.ProjetId == x.p.Id && a.UserId == u)),
                };

            var terminees = await query.CountAsync(x => x.d.EtudeTermineeLe != null);
            var enCours = await query.CountAsync(x => x.d.EtudeTermineeLe == null && actives.Any(a => a.DalleId == x.d.Id));
            var total = await query.CountAsync();

            var filtre = etat switch
            {
                EtudeDalle.Terminee => query.Where(x => x.d.EtudeTermineeLe != null),
                EtudeDalle.EnCours => query.Where(x => x.d.EtudeTermineeLe == null && actives.Any(a => a.DalleId == x.d.Id)),
                EtudeDalle.AAffecter => query.Where(x => x.d.EtudeTermineeLe == null && !actives.Any(a => a.DalleId == x.d.Id)),
                _ => query,
            };
            var n = Math.Max(1, page ?? 1);
            var nb = await filtre.CountAsync();
            var rows = await filtre.OrderByDescending(x => x.p.DateCreation).ThenBy(x => x.p.Code).ThenBy(x => x.d.Numero)
                .Skip((n - 1) * TaillePage).Take(TaillePage).ToListAsync();
            var ids = rows.Select(r => r.d.Id).ToList();
            var affectations = await actives.Where(a => ids.Contains(a.DalleId)).OrderBy(a => a.UserNom).ToListAsync();
            var projetsPage = rows.Select(r => r.p.Id).Distinct().ToList();
            var roles = await duProjet.Where(a => projetsPage.Contains(a.ProjetId)).ToListAsync();
            var moi = user.UserId();

            var items = new List<object>();
            foreach (var r in rows)
            {
                var pieces = await fichiers.CategoriesAsync(EtudeDalle.Contexte, r.d.Id);
                items.Add(Vue(r.d, r.p, affectations.Where(a => a.DalleId == r.d.Id).ToList(), pieces, moi, user, roles.Where(a => a.ProjetId == r.p.Id).ToList()));
            }

            return Results.Ok(new
            {
                items, total = nb, page = n, pageSize = TaillePage,
                compteurs = new[]
                {
                    new { etat = EtudeDalle.AAffecter, label = EtudeDalle.Labels[EtudeDalle.AAffecter], nb = total - terminees - enCours },
                    new { etat = EtudeDalle.EnCours, label = EtudeDalle.Labels[EtudeDalle.EnCours], nb = enCours },
                    new { etat = EtudeDalle.Terminee, label = EtudeDalle.Labels[EtudeDalle.Terminee], nb = terminees },
                },
                pieces = EtudeDalle.Pieces.Select(p => new { code = p.Code, label = p.Label }),
                ingenieurs = (await users.ParQualiteAsync(Droits.QualiteIngenieur)).OrderBy(x => x.Nom).Select(x => new { id = x.Id, nom = x.Nom }),
                peutAffecter = Affecte(user),
            });
        });

        // Dossier d'étude d'un projet (décidé le 2026-12-14) : l'en-tête du projet, ses deux ingénieurs et l'étude de chacune de ses dalles.
        g.MapGet("/projet/{projetId:guid}", async (Guid projetId, ProjetsDbContext db, IPartenairesLookup partenaires, IUtilisateursLookup users, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            if (!Voit(user)) return Results.Forbid();
            var p = await db.Projets.AsNoTracking().DeLaSociete(user).FirstOrDefaultAsync(x => x.Id == projetId);
            if (p is null) return Results.NotFound();
            var dalles = await db.Dalles.AsNoTracking().Where(d => d.ProjetId == projetId).OrderBy(d => d.Numero).ToListAsync();
            var ids = dalles.Select(d => d.Id).ToList();
            var affectations = await db.AffectationsEtude.AsNoTracking().Where(a => a.Fin == null && ids.Contains(a.DalleId)).OrderBy(a => a.UserNom).ToListAsync();
            var roles = await db.Affectations.AsNoTracking().Where(a => a.ProjetId == projetId && a.Fin == null && Fonctions.Ingenieurs.Contains(a.Fonction)).ToListAsync();
            var moi = user.UserId();
            var etudes = new List<object>();
            foreach (var d in dalles)
                etudes.Add(Vue(d, p, affectations.Where(a => a.DalleId == d.Id).ToList(), await fichiers.CategoriesAsync(EtudeDalle.Contexte, d.Id), moi, user, roles));
            var client = (await partenaires.NomsAsync([p.ClientId])).GetValueOrDefault(p.ClientId, "");
            return Results.Ok(new
            {
                projet = new
                {
                    id = p.Id, code = p.Code, libelle = p.Libelle, client, ville = p.Ville, entite = p.Entite, activite = p.Activite,
                    statut = p.Statut, statutLabel = StatutsProjet.Labels.GetValueOrDefault(p.Statut, p.Statut), bloque = p.Bloque, supprime = p.Supprime,
                },
                etudes,
                pieces = EtudeDalle.Pieces.Select(x => new { code = x.Code, label = x.Label }),
                ingenieurs = (await users.ParQualiteAsync(Droits.QualiteIngenieur)).OrderBy(x => x.Nom).Select(x => new { id = x.Id, nom = x.Nom }),
            });
        });

        // Les deux ingénieurs du projet depuis le dossier d'étude : mêmes règles que l'équipe du projet, limitées aux rôles d'ingénieur.
        g.MapGet("/projet/{projetId:guid}/equipe", async (Guid projetId, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
        {
            if (!Voit(user)) return Results.Forbid();
            if (!await db.Projets.AsNoTracking().DeLaSociete(user).AnyAsync(x => x.Id == projetId)) return Results.NotFound();
            return Results.Ok(await EquipeEndpoints.Equipe(projetId, db, users, user));
        });
        g.MapPost("/projet/{projetId:guid}/equipe", (Guid projetId, AffectationInput input, ProjetsDbContext db, IUtilisateursLookup users, ISynchroIngenieurDevis devis, ClaimsPrincipal user) =>
            EquipeEndpoints.AffecterAsync(projetId, input, db, users, devis, user, Fonctions.Ingenieurs));
        g.MapPost("/projet/{projetId:guid}/equipe/{aid:guid}/retirer", (Guid projetId, Guid aid, ProjetsDbContext db, IUtilisateursLookup users, ISynchroIngenieurDevis devis, ClaimsPrincipal user) =>
            EquipeEndpoints.RetirerAsync(projetId, aid, db, users, devis, user, Fonctions.Ingenieurs));
        g.MapPut("/projet/{projetId:guid}/equipe/{aid:guid}/lancement", (Guid projetId, Guid aid, LancementInput input, ProjetsDbContext db, IUtilisateursLookup users, ClaimsPrincipal user) =>
            EquipeEndpoints.LancementAsync(projetId, aid, input, db, users, user, Fonctions.Ingenieurs));

        // Étude d'une dalle, avec l'historique de ses affectations.
        g.MapGet("/{dalleId:guid}", async (Guid dalleId, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
            !Voit(user) ? Results.Forbid() : await DetailAsync(db, fichiers, dalleId, user));

        // Affecter un ingénieur à l'étude. Plusieurs ingénieurs peuvent porter la même étude.
        g.MapPost("/{dalleId:guid}/ingenieurs", async (Guid dalleId, AffecterInput input, ProjetsDbContext db, IUtilisateursLookup users, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            if (!Affecte(user)) return Results.Forbid();
            var (dalle, refus) = await OuvrirAsync(db, dalleId);
            if (dalle is null) return refus!;
            if (EtudeDalle.RefusAffecter(dalle.EtudeTermineeLe is not null) is { } motif) return ProjetsEndpoints.Conflit(motif);
            var personne = (await users.ParQualiteAsync(Droits.QualiteIngenieur)).FirstOrDefault(x => x.Id == input.UserId);
            if (personne is null) return ProjetsEndpoints.Conflit("Cette personne n'est pas un ingénieur actif.");
            if (!await db.AffectationsEtude.AnyAsync(a => a.DalleId == dalleId && a.UserId == input.UserId && a.Fin == null))
            {
                db.AffectationsEtude.Add(new AffectationEtude
                {
                    DalleId = dalleId, UserId = personne.Id, UserNom = personne.Nom, AffectePar = user.UserName(), Debut = DateOnly.FromDateTime(DateTime.UtcNow),
                    Lancement = input.Lancement ?? DateOnly.FromDateTime(DateTime.UtcNow),
                });
                await db.SaveChangesAsync();
            }
            return await DetailAsync(db, fichiers, dalleId, user);
        });

        // Date de lancement de l'étude pour un ingénieur affecté, modifiable après l'affectation (décidé le 2026-12-14).
        g.MapPut("/{dalleId:guid}/ingenieurs/{userId:guid}/lancement", async (Guid dalleId, Guid userId, LancementInput input, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            if (!Affecte(user)) return Results.Forbid();
            var (dalle, refus) = await OuvrirAsync(db, dalleId);
            if (dalle is null) return refus!;
            var a = await db.AffectationsEtude.FirstOrDefaultAsync(x => x.DalleId == dalleId && x.UserId == userId && x.Fin == null);
            if (a is null) return Results.NotFound();
            a.Lancement = input.Date; a.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return await DetailAsync(db, fichiers, dalleId, user);
        });

        // Retirer un ingénieur de l'étude : l'affectation est close, elle reste dans l'historique.
        g.MapPost("/{dalleId:guid}/ingenieurs/{userId:guid}/retirer", async (Guid dalleId, Guid userId, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            if (!Affecte(user)) return Results.Forbid();
            var (dalle, refus) = await OuvrirAsync(db, dalleId);
            if (dalle is null) return refus!;
            if (EtudeDalle.RefusAffecter(dalle.EtudeTermineeLe is not null) is { } motif) return ProjetsEndpoints.Conflit(motif);
            var a = await db.AffectationsEtude.FirstOrDefaultAsync(x => x.DalleId == dalleId && x.UserId == userId && x.Fin == null);
            if (a is not null)
            {
                a.Fin = DateOnly.FromDateTime(DateTime.UtcNow); a.RetirePar = user.UserName(); a.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            return await DetailAsync(db, fichiers, dalleId, user);
        });

        // Clôture de l'étude par un ingénieur qui y est affecté. Les pièces sont figées ensuite.
        g.MapPost("/{dalleId:guid}/terminer", async (Guid dalleId, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            if (!Voit(user)) return Results.Forbid();
            var (dalle, refus) = await OuvrirAsync(db, dalleId);
            if (dalle is null) return refus!;
            var moi = user.UserId();
            // Le directeur (accès complet) fait ce que font les autres fonctions (décidé le 2026-12-22).
            var affecte = user.AAccesComplet() || await db.AffectationsEtude.AnyAsync(a => a.DalleId == dalleId && a.UserId == moi && a.Fin == null);
            if (EtudeDalle.RefusTerminer(dalle.EtudeTermineeLe is not null, affecte) is { } motif) return ProjetsEndpoints.Conflit(motif);
            dalle.EtudeTermineeLe = DateTime.UtcNow; dalle.EtudeTermineePar = user.UserName(); dalle.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return await DetailAsync(db, fichiers, dalleId, user);
        });

        // Réouverture d'une étude terminée, par ceux qui affectent les ingénieurs.
        g.MapPost("/{dalleId:guid}/rouvrir", async (Guid dalleId, ProjetsDbContext db, IFichiersLookup fichiers, ClaimsPrincipal user) =>
        {
            if (!Affecte(user)) return Results.Forbid();
            var (dalle, refus) = await OuvrirAsync(db, dalleId);
            if (dalle is null) return refus!;
            if (dalle.EtudeTermineeLe is null) return ProjetsEndpoints.Conflit("Cette étude n'est pas terminée.");
            dalle.EtudeTermineeLe = null; dalle.EtudeTermineePar = null; dalle.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return await DetailAsync(db, fichiers, dalleId, user);
        });
    }

    /// <summary>Dalle à modifier, ou le refus à renvoyer : introuvable, ou projet supprimé.</summary>
    private static async Task<(Dalle? Dalle, IResult? Refus)> OuvrirAsync(ProjetsDbContext db, Guid dalleId)
    {
        var dalle = await db.Dalles.FirstOrDefaultAsync(d => d.Id == dalleId);
        if (dalle is null) return (null, Results.NotFound());
        var projet = await db.Projets.AsNoTracking().FirstAsync(p => p.Id == dalle.ProjetId);
        return projet.Supprime ? (null, ProjetsEndpoints.Conflit("Un projet supprimé est en lecture seule.")) : (dalle, null);
    }

    private static async Task<IResult> DetailAsync(ProjetsDbContext db, IFichiersLookup fichiers, Guid dalleId, ClaimsPrincipal user)
    {
        var d = await db.Dalles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dalleId);
        if (d is null) return Results.NotFound();
        var p = await db.Projets.AsNoTracking().FirstAsync(x => x.Id == d.ProjetId);
        var toutes = await db.AffectationsEtude.AsNoTracking().Where(a => a.DalleId == dalleId).OrderByDescending(a => a.CreatedAt).ToListAsync();
        var pieces = await fichiers.CategoriesAsync(EtudeDalle.Contexte, dalleId);
        var roles = await db.Affectations.AsNoTracking().Where(a => a.ProjetId == p.Id && a.Fin == null && Fonctions.Ingenieurs.Contains(a.Fonction)).ToListAsync();
        return Results.Ok(new
        {
            etude = Vue(d, p, toutes.Where(a => a.Fin == null).OrderBy(a => a.UserNom).ToList(), pieces, user.UserId(), user, roles),
            historique = toutes.Select(a => new { nom = a.UserNom, par = a.AffectePar, debut = a.Debut, fin = a.Fin, retirePar = a.RetirePar, lancement = a.Lancement }),
        });
    }

    private static object Vue(Dalle d, Projet p, List<AffectationEtude> actives, IReadOnlyList<string> pieces, Guid moi, ClaimsPrincipal user, List<Affectation>? roles = null)
    {
        var responsable = Affecte(user);
        string? Role(string fonction) => roles?.Where(a => a.ProjetId == p.Id && a.Fonction == fonction).Select(a => a.UserNom).FirstOrDefault();
        var terminee = d.EtudeTermineeLe is not null;
        var affecte = actives.Any(a => a.UserId == moi);
        var etat = EtudeDalle.Etat(terminee, actives.Count);
        return new
        {
            dalleId = d.Id, projetId = p.Id, projetCode = p.Code, projetLibelle = p.Libelle, ville = p.Ville, supprime = p.Supprime,
            reference = $"{p.Code}-{d.Suffixe}", niveauLabel = Dalle.NiveauLabel(d.Niveau), surface = d.Surface,
            etat, etatLabel = EtudeDalle.Labels[etat],
            ingenieurs = actives.Select(a => new { userId = a.UserId, nom = a.UserNom, depuis = a.Debut, lancement = a.Lancement }),
            ingenieurDevis = Role(Fonctions.IngenieurDevis), ingenieurExecution = Role(Fonctions.Ingenieur),
            pieces = pieces.Where(c => EtudeDalle.Pieces.Any(x => x.Code == c)),
            termineeLe = d.EtudeTermineeLe, termineePar = d.EtudeTermineePar,
            peutTerminer = !p.Supprime && EtudeDalle.RefusTerminer(terminee, affecte || user.AAccesComplet()) is null,
            peutRouvrir = !p.Supprime && responsable && terminee,
            peutModifierIngenieurs = !p.Supprime && responsable && !terminee,
            peutDeposer = !p.Supprime && !terminee && EtudeDalle.RefusDeposer(responsable, affecte) is null,
        };
    }
}
