using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Endpoints;

public record AnnulationInput(string? Motif);

/// <summary>Retour d'un chèque ou d'un effet impayé : date du retour par la banque et motif.</summary>
public record RetourImpayeInput(DateOnly? Date, string? Motif);

/// <summary>Règles communes aux encaissements : plafond des espèces, annulation.</summary>
public static class EncaissementsEndpoints
{
    /// <summary>Plafond légal des règlements en espèces : par client et par mois civil.</summary>
    public const decimal PlafondEspeces = PlafondEspecesClient.Montant;

    /// <summary>Annulation d'un règlement : responsable administratif, chef de projet, directeur.</summary>

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").WithTags("Encaissements").RequireAuthorization().Exige(Droits.Paiements);

        g.MapPost("/encaissements/{id:guid}/annuler", async (Guid id, AnnulationInput input, FacturationDbContext db, ClaimsPrincipal user) =>
        {
            var e = await db.Encaissements.FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            if (!user.Peut(Droits.EncaissementsAnnulation)) return Results.Forbid();
            if (e.Annule) return Conflit("Cet encaissement est déjà annulé.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return Conflit("Le motif de l'annulation est obligatoire.");
            e.Annule = true; e.MotifAnnulation = input.Motif.Trim(); e.AnnulePar = user.UserName(); e.AnnuleLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = e.Id, projetId = e.ProjetId, annule = true });
        });

        // Chèque ou effet retourné impayé par la banque : le règlement est annulé et marqué impayé, avec la date du retour et le motif.
        g.MapPost("/encaissements/{id:guid}/retour-impaye", async (Guid id, RetourImpayeInput input, FacturationDbContext db, ClaimsPrincipal user) =>
        {
            var e = await db.Encaissements.FirstOrDefaultAsync(x => x.Id == id);
            if (e is null) return Results.NotFound();
            if (!user.Peut(Droits.EncaissementsAnnulation)) return Results.Forbid();
            if (e.Annule) return Conflit(e.RetourneImpaye ? "Ce règlement est déjà marqué retourné impayé." : "Ce règlement est annulé.");
            if (e.Remboursement || e.Mode is not (ModesPaiement.Cheque or ModesPaiement.Effet)) return Conflit("Seul un chèque ou un effet reçu du client peut être retourné impayé.");
            if (input.Date is not { } date) return Conflit("La date du retour par la banque est obligatoire.");
            if (date < e.DatePaiement || date > DateOnly.FromDateTime(DateTime.UtcNow)) return Conflit("La date du retour est comprise entre la date du règlement et aujourd'hui.");
            if (string.IsNullOrWhiteSpace(input.Motif)) return Conflit("Le motif du retour est obligatoire (par exemple : provision insuffisante).");
            e.Annule = true; e.RetourneImpaye = true; e.RetourneLe = date;
            e.MotifAnnulation = $"{(e.Mode == ModesPaiement.Cheque ? "Chèque" : "Effet")} retourné impayé le {date:dd/MM/yyyy} : {input.Motif.Trim()}";
            e.AnnulePar = user.UserName(); e.AnnuleLe = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(new { id = e.Id, projetId = e.ProjetId, annule = true, retourneImpaye = true });
        });
    }

    private static IResult Conflit(string message) => Results.Conflict(new { message });

    /// <summary>Espèces encaissées par les autres modules (ventes directes) pour ce client sur le mois : elles comptent dans le même plafond.</summary>
    internal static async Task<decimal> EspecesAutresModules(IEnumerable<IEspecesClient> sources, Guid clientId, DateOnly date)
    {
        var total = 0m;
        foreach (var s in sources.Where(s => s.Source != Infrastructure.EspecesFacturation.Nom)) total += await s.DuMoisAsync(clientId, date);
        return total;
    }

    /// <summary>Espèces déjà encaissées pour un client sur le mois civil de la date, toutes entités confondues.</summary>
    internal static async Task<decimal> EspecesDuMois(FacturationDbContext db, Guid clientId, DateOnly date)
    {
        var debut = new DateOnly(date.Year, date.Month, 1);
        var fin = debut.AddMonths(1);
        return await db.Encaissements.Where(e => e.ClientId == clientId && !e.Annule && !e.Remboursement && e.Mode == ModesPaiement.Especes && e.DatePaiement >= debut && e.DatePaiement < fin)
            .SumAsync(e => (decimal?)e.Montant) ?? 0;
    }
}
