using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Endpoints;

/// <param name="MontantHT">Montant hors taxes d'un avoir partiel. Ignoré pour un avoir total.</param>
public record AvoirInput(bool Total, decimal? MontantHT, DateOnly DateAvoir, string? Motif);

public static class AvoirsEndpoints
{
    /// <summary>Annulation d'un avoir : directeur et responsable administratif.</summary>

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").WithTags("Avoirs").RequireAuthorization().Exige(Droits.Factures);

        g.MapGet("/avoirs", async (FacturationDbContext db, ClaimsPrincipal user, int? annee, string? q, string? entite) =>
        {
            var query = from a in db.Avoirs.AsNoTracking() join f in db.Factures.AsNoTracking() on a.FactureId equals f.Id select new { a, f };
            // Société : imposée à une personne d'une seule société, sinon celle demandée.
            if (user.FiltreEntite(entite) is { Length: > 0 } societe) query = query.Where(x => x.a.Entite == societe);
            if (annee is int an) query = query.Where(x => x.a.DateAvoir >= new DateOnly(an, 1, 1) && x.a.DateAvoir <= new DateOnly(an, 12, 31));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                query = query.Where(x => EF.Functions.ILike(x.a.Numero, like) || (x.a.ReferenceInterne != null && EF.Functions.ILike(x.a.ReferenceInterne, like)) || EF.Functions.ILike(x.f.Numero, like) || EF.Functions.ILike(x.f.ProjetLibelle, like)
                    || EF.Functions.ILike(x.f.ProjetCode, like) || EF.Functions.ILike(x.f.ClientNom, like));
            }
            var items = await query.OrderByDescending(x => x.a.DateAvoir).ThenByDescending(x => x.a.Numero).Take(500).ToListAsync();
            var manuelles = await FacturesEndpoints.SocietesManuellesAsync(db);
            return Results.Ok(items.Select(x => new
            {
                id = x.a.Id, numero = x.a.Numero, sansNumero = x.a.SansNumero, referenceInterne = x.a.ReferenceInterne, numerotationManuelle = manuelles.Contains(x.a.Entite),
                factureSansNumero = x.f.SansNumero, entite = x.a.Entite, dateAvoir = x.a.DateAvoir, motif = x.a.Motif, total = x.a.Total, totalTTC = x.a.TotalTTC, annule = x.a.Annule,
                factureId = x.f.Id, factureNumero = x.f.Numero, projet = x.f.ProjetLibelle, client = x.f.ClientNom,
            }));
        });

        g.MapPost("/factures/{id:guid}/avoirs", async (Guid id, AvoirInput input, FacturationDbContext db, ClaimsPrincipal user) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var f = await db.Factures.Include(x => x.Lignes).Include(x => x.Avoirs).FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(input.Motif)) return Conflit("Le motif de l'avoir est obligatoire.");
            if (f.Annulee) return Conflit("Cette facture est déjà annulée par un avoir total.");
            if (input.DateAvoir < f.DateFacture) return Conflit("La date de l'avoir ne peut pas précéder celle de la facture.");

            var dejaHT = f.Avoirs.Where(x => !x.Annule).Sum(x => x.MontantHT);
            var restantHT = f.NetHT - dejaHT;
            var a = new Avoir
            {
                Entite = f.Entite, FactureId = f.Id, ProjetId = f.ProjetId, DateAvoir = input.DateAvoir, Motif = input.Motif.Trim(),
                Total = input.Total, TauxTva = f.TauxTva, EmisPar = user.UserName(),
            };
            if (input.Total)
            {
                // Le solde exact de la facture, sans écart d'arrondi.
                a.MontantHT = restantHT;
                a.TotalTTC = f.Du;
                a.Tva = a.TotalTTC - a.MontantHT;
            }
            else
            {
                var ht = Math.Round(input.MontantHT ?? 0, 2);
                if (ht <= 0) return Conflit("Le montant hors taxes de l'avoir doit être supérieur à zéro.");
                if (ht >= restantHT) return Conflit($"Un avoir partiel reste inférieur au montant hors taxes non encore couvert ({FormatFr.DH(restantHT)}). Pour tout annuler, émettez un avoir total.");
                a.MontantHT = ht;
                a.Tva = Math.Round(ht * f.TauxTva / 100m, 2);
                a.TotalTTC = a.MontantHT + a.Tva;
            }

            var annee = a.DateAvoir.Year;
            // Société à numérotation manuelle (BECOMAR, 2026-12-17) : l'avoir sort sans numéro, avec une référence interne ; le numéro se saisit ensuite.
            if (NumerotationManuelle.Applicable(await db.Entites.AsNoTracking().FirstOrDefaultAsync(e => e.Code == a.Entite)))
            {
                a.SansNumero = true;
                a.ReferenceInterne = a.Numero = NumerotationManuelle.ReferenceAvoir(annee, await db.NumeroSuivantAsync(NumerotationManuelle.CleAvoir(a.Entite, annee)));
            }
            else a.Numero = $"AV-{await db.NumeroSuivantAsync($"avoir:{a.Entite}:{annee}"):00000}-{annee}";
            db.Avoirs.Add(a);
            if (a.Total)
            {
                // La facture est annulée : ses bons de livraison redeviennent facturables.
                var bons = await db.BonsLivraison.Where(b => b.FactureId == f.Id).ToListAsync();
                foreach (var b in bons) b.FactureId = null;
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await db.ImputerAsync([f]);
            return await FacturesEndpoints.ReponseAsync(db, f);
        });

        g.MapPost("/avoirs/{id:guid}/annuler", async (Guid id, AnnulationInput input, FacturationDbContext db, ClaimsPrincipal user) =>
        {
            if (!user.Peut(Droits.AvoirsAnnulation)) return Results.Forbid();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var a = await db.Avoirs.FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            if (a.Annule) return Conflit("Cet avoir est déjà annulé.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return Conflit("Le motif de l'annulation est obligatoire.");
            var f = await db.Factures.Include(x => x.Lignes).Include(x => x.Avoirs).FirstAsync(x => x.Id == a.FactureId);
            if (a.Total)
            {
                // Annuler un avoir total remet la facture en vigueur : ce qu'elle facturait ne doit pas avoir été refacturé entre-temps.
                if (f.Type == TypesFacture.Acompte)
                {
                    var autres = await db.Factures.Where(x => x.DevisId == f.DevisId && x.Id != f.Id && x.Type == TypesFacture.Acompte && !x.Avoirs.Any(v => v.Total && !v.Annule)).SumAsync(x => x.AcomptePct ?? 0);
                    if (autres + (f.AcomptePct ?? 0) > 100) return Conflit("Impossible d'annuler cet avoir : l'acompte a été refacturé depuis, le total dépasserait 100 % du devis.");
                }
                else
                {
                    var dalles = f.Lignes.Where(l => l.DalleId != null).Select(l => l.DalleId!.Value).ToList();
                    var bons = await db.BonsLivraison.Where(b => b.Lignes.Any(l => dalles.Contains(l.DalleId))).ToListAsync();
                    if (bons.Any(b => b.FactureId != null && b.FactureId != f.Id)) return Conflit("Impossible d'annuler cet avoir : les bons de livraison de cette facture ont été refacturés depuis.");
                    foreach (var b in bons) b.FactureId = f.Id;
                }
            }
            a.Annule = true; a.MotifAnnulation = input.Motif.Trim(); a.AnnulePar = user.UserName(); a.AnnuleLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await db.ImputerAsync([f]);
            return await FacturesEndpoints.ReponseAsync(db, f);
        });

        g.MapPost("/avoirs/{id:guid}/numeroter", (Guid id, NumeroInput? input, FacturationDbContext db, ClaimsPrincipal user, IEnumerable<INumerosVenteDirecte> ventes) =>
            NumeroterAsync(id, input?.Numero, db, user, ventes));
    }

    /// <summary>
    /// Numérotation d'un avoir émis sans numéro (2026-12-17). Société à numérotation manuelle : numéro saisi, unique par société parmi les avoirs
    /// (post-tension et ventes directes), puis figé. Autre société (avoir resté sans numéro après une réaffectation) : numéro AV du compteur.
    /// Un avoir annulé ne se numérote pas (même règle que la facture annulée, à confirmer).
    /// </summary>
    internal static async Task<IResult> NumeroterAsync(Guid id, string? saisi, FacturationDbContext db, ClaimsPrincipal user, IEnumerable<INumerosVenteDirecte> ventes)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var a = await db.Avoirs.FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return Results.NotFound();
        if (!a.SansNumero) return Conflit($"Cet avoir porte déjà son numéro {a.Numero}.");
        if (a.Annule) return Conflit("Cet avoir est annulé : il ne reçoit pas de numéro.");
        var manuelle = NumerotationManuelle.Applicable(await db.Entites.AsNoTracking().FirstOrDefaultAsync(e => e.Code == a.Entite));
        a.ReferenceInterne ??= a.Numero;
        if (manuelle)
        {
            if (NumerotationManuelle.Verifier(saisi, "l'avoir") is { } refus) return Conflit(refus);
            var numero = NumerotationManuelle.Normaliser(saisi);
            if (await NumeroUtiliseAsync(db, ventes, a.Entite, numero, a.Id)) return Conflit(NumerotationManuelle.MessageDoublon(numero, "pièce d'avoir"));
            a.Numero = numero;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(saisi)) return Conflit("Cette société numérote ses avoirs par compteur : le numéro ne se saisit pas.");
            var annee = a.DateAvoir.Year;
            a.Numero = $"AV-{await db.NumeroSuivantAsync($"avoir:{a.Entite}:{annee}"):00000}-{annee}";
        }
        a.SansNumero = false;
        a.NumeroteLe = DateTime.UtcNow; a.NumerotePar = user.UserName(); a.UpdatedAt = DateTime.UtcNow;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Conflit(NumerotationManuelle.MessageDoublon(a.Numero, "pièce d'avoir")); }
        await tx.CommitAsync();
        var f = await db.Factures.AsNoTracking().Include(x => x.Lignes).Include(x => x.Avoirs).Include(x => x.Reajustements).FirstAsync(x => x.Id == a.FactureId);
        await db.ImputerAsync([f]);
        return await FacturesEndpoints.ReponseAsync(db, f);
    }

    /// <summary>Numéro déjà porté par un autre avoir de la société : numéro ou référence interne en post-tension, numéro en vente directe.</summary>
    internal static async Task<bool> NumeroUtiliseAsync(FacturationDbContext db, IEnumerable<INumerosVenteDirecte> ventes, string entite, string numero, Guid sauf)
    {
        var n = numero.ToLower();
        if (await db.Avoirs.AsNoTracking().AnyAsync(x => x.Entite == entite && x.Id != sauf && (x.Numero.ToLower() == n || (x.ReferenceInterne != null && x.ReferenceInterne.ToLower() == n))))
            return true;
        foreach (var v in ventes) if (await v.UtiliseAsync(TypesNumero.Avoir, entite, numero)) return true;
        return false;
    }

    private static IResult Conflit(string message) => Results.Conflict(new { message });
}
