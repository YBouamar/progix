using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Validations (/api/commercial/validations) : ce que la personne doit traiter selon ses droits (ouvertures de compte à son étape, plafonds
/// à son avis ou à sa décision) et ses propres demandes en cours. Les mêmes critères que les chiffres du menu (<c>a-traiter</c>). Une personne
/// sans droit d'étape reçoit des listes « à traiter » vides ; un compte limité à une société ne voit que les demandes de sa société. Les
/// coordonnées des clients ne figurent pas dans ces listes.
/// </summary>
public static class ValidationsEndpoints
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/commercial/validations", async (CommercialDbContext db, ClaimsPrincipal user) =>
        {
            var moi = user.UserId();
            var entite = user.EntiteImposee();

            var etapes = CircuitOuverture.EtapesATraiter.Where(e => user.Peut(CircuitOuverture.Fonctionnalite(e)!)).ToList();
            var statuts = new List<string>();
            if (user.Peut(Droits.ComPlafondAvis)) statuts.Add(StatutsPlafond.AttenteDirecteurCommercial);
            if (user.Peut(Droits.ComPlafondDecision)) statuts.Add(StatutsPlafond.AttenteDirection);

            var ouvertures = db.Ouvertures.AsNoTracking().Where(o => entite == null || o.Entite == entite);
            var plafonds = db.DemandesPlafond.AsNoTracking().Where(d => entite == null || d.Entite == entite);
            var enCours = CircuitOuverture.EtapesATraiter.ToArray();
            var plafondsEnCours = new[] { StatutsPlafond.AttenteDirecteurCommercial, StatutsPlafond.AttenteDirection };

            var ouverturesATraiter = etapes.Count == 0 ? [] : await ouvertures.Where(o => etapes.Contains(o.Etape)).OrderBy(o => o.DemandeLe).ToListAsync();
            var plafondsATraiter = statuts.Count == 0 ? [] : await plafonds.Where(d => statuts.Contains(d.Statut)).OrderBy(d => d.CreatedAt).ToListAsync();
            var mesOuvertures = await ouvertures.Where(o => o.DemandeParId == moi && enCours.Contains(o.Etape)).OrderBy(o => o.DemandeLe).ToListAsync();
            var mesPlafonds = await plafonds.Where(d => d.DemandeurId == moi && plafondsEnCours.Contains(d.Statut)).OrderBy(d => d.CreatedAt).ToListAsync();

            var ids = ouverturesATraiter.Concat(mesOuvertures).Select(o => o.FicheId).Concat(plafondsATraiter.Concat(mesPlafonds).Select(d => d.FicheId)).Distinct().ToList();
            var noms = await db.Fiches.AsNoTracking().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.RaisonSociale);
            string Client(Guid ficheId) => noms.GetValueOrDefault(ficheId, "");

            object Ouverture(OuvertureCompte o) => new
            {
                type = "ouverture", id = o.Id, ficheId = o.FicheId, client = Client(o.FicheId), entite = o.Entite, entiteLibelle = RefusEntite.Libelle(o.Entite),
                etape = o.Etape, etapeLibelle = CircuitOuverture.Libelle(o.Etape), demandeParNom = o.DemandeParNom, demandeLe = o.DemandeLe, commentaire = o.Commentaire,
                validationParNom = o.ValidationParNom, revueParNom = o.RevueParNom,
                peutTraiter = CircuitOuverture.EnCours(o.Etape) && user.Peut(CircuitOuverture.Fonctionnalite(o.Etape)!),
            };
            object Plafond(DemandePlafond d) => new
            {
                type = "plafond", id = d.Id, ficheId = d.FicheId, client = Client(d.FicheId), entite = d.Entite, entiteLibelle = RefusEntite.Libelle(d.Entite),
                statut = d.Statut, action = d.Statut == StatutsPlafond.AttenteDirecteurCommercial ? "avis" : "decision", demandeurNom = d.DemandeurNom, demandeLe = d.CreatedAt,
                plafondActuel = d.PlafondActuel, montantDemande = d.MontantDemande, modaliteDemandee = d.ModaliteDemandee, garantie = d.Garantie, garantieLibelle = CircuitPlafond.LibelleGarantie(d.Garantie),
                motif = d.Motif, avisDC = d.AvisDC, avisDCFavorable = d.AvisDCFavorable, avisDCParNom = d.AvisDCParNom,
                peutTraiter = (d.Statut == StatutsPlafond.AttenteDirecteurCommercial && user.Peut(Droits.ComPlafondAvis)) || (d.Statut == StatutsPlafond.AttenteDirection && user.Peut(Droits.ComPlafondDecision)),
            };

            return Results.Ok(new
            {
                total = ouverturesATraiter.Count + plafondsATraiter.Count,
                aTraiter = new { ouvertures = ouverturesATraiter.Select(Ouverture), plafonds = plafondsATraiter.Select(Plafond) },
                mesDemandes = new { ouvertures = mesOuvertures.Select(Ouverture), plafonds = mesPlafonds.Select(Plafond) },
            });
        }).WithTags("Commercial : crédit").RequireAuthorization();
}
