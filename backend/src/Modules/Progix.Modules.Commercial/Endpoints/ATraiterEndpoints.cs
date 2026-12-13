using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Chiffres du menu de l'activité commerciale, clés des entrées de nav.ts : demandes à valider selon les droits de la personne (ouvertures de
/// compte à son étape, plafonds à son avis ou à sa décision) et réclamations hors délai de son périmètre. Lu par le layout pour tout le monde :
/// sans droit, tout vaut zéro.
/// </summary>
public static class ATraiterEndpoints
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/commercial/a-traiter", async (CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var entite = user.EntiteImposee();
            var etapes = new List<string>();
            if (user.Peut(Droits.ComOuvertureValidation)) etapes.Add(EtapesOuverture.ValidationManager);
            if (user.Peut(Droits.ComOuvertureRevue)) etapes.Add(EtapesOuverture.RevueRessources);
            if (user.Peut(Droits.ComOuvertureSaisie)) etapes.Add(EtapesOuverture.SaisieComptabilite);
            var statuts = new List<string>();
            if (user.Peut(Droits.ComPlafondAvis)) statuts.Add(StatutsPlafond.AttenteDirecteurCommercial);
            if (user.Peut(Droits.ComPlafondDecision)) statuts.Add(StatutsPlafond.AttenteDirection);
            var ouvertures = etapes.Count == 0 ? 0 : await db.Ouvertures.CountAsync(o => etapes.Contains(o.Etape) && (entite == null || o.Entite == entite));
            var plafonds = statuts.Count == 0 ? 0 : await db.DemandesPlafond.CountAsync(d => statuts.Contains(d.Statut) && (entite == null || d.Entite == entite));
            var maintenant = DateTime.UtcNow;
            var horsDelai = await perimetre.Reclamations(user).CountAsync(r => r.Etape == EtapesReclamation.Traitement && r.Echeance < maintenant);
            return Results.Ok(new Dictionary<string, int> { ["cValidations"] = ouvertures + plafonds, ["cReclamations"] = horsDelai });
        }).WithTags("Commercial").RequireAuthorization();
}
