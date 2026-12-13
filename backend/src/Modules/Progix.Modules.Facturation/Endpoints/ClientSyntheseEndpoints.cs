using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Endpoints;

/// <summary>
/// Fiche 360° d'un client (décidé le 2026-12-02) : ses projets, l'avancement de ses dalles, ce qui est dû, facturé et encaissé,
/// ses chèques retournés impayés, ses dalles coulées pas entièrement payées et les dépenses de ses projets.
/// Réservée aux rôles qui voient les chiffres financiers des projets.
/// </summary>
public static class ClientSyntheseEndpoints
{
    /// <summary>Une dalle est réalisée au coulage du béton (étape 7) ; elle est terminée à la réception finale (étape 11).</summary>
    public const int EtapeCoulage = 7;
    public const int EtapeReceptionFinale = 11;

    /// <summary>Taux en pour cent arrondi à 0,1, null sans base.</summary>
    internal static decimal? Taux(decimal part, decimal total) => total > 0 ? Math.Round(part / total * 100m, 1) : null;

    /// <summary>Type « client final » du module Partenaires.</summary>
    internal const string TypeClientFinal = "client_final";

    /// <summary>Client : fiche de type client final, ou partenaire désigné client d'au moins un projet.</summary>
    internal static bool EstClient(string? type, int nbProjets) => type is null || type == TypeClientFinal || nbProjets > 0;

    internal static string MessageNonClient(string nom) => $"{nom} n'est pas un client : sa fiche n'a pas de situation financière.";

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/clients/{id:guid}/synthese", async (Guid id, FacturationDbContext db, IProjetsLookup projetsLookup, IDevisLookup devis,
            IPartenairesLookup partenaires, CancellationToken ct) =>
        {
            var legal = await partenaires.LegalAsync(id, ct);
            if (legal is null) return Results.NotFound();
            var jour = DateOnly.FromDateTime(DateTime.UtcNow);
            var projets = await projetsLookup.ParClientAsync(id, ct);
            // Un partenaire non client (bureau d'études, sous-traitant, laboratoire...) n'a pas de situation financière :
            // seule une fiche de type client final, ou un partenaire client d'au moins un projet, en affiche une.
            if (!EstClient(legal.Type, projets.Count)) return Results.Conflict(new { message = MessageNonClient(legal.Nom) });

            var lignesProjets = new List<object>();
            var dallesNonSoldees = new List<object>();
            var toutesFactures = new List<(ProjetResume Projet, Facture Facture)>();
            var tousEncaissements = new List<Encaissement>();
            decimal contractuel = 0, paye = 0, reste = 0, effets = 0, avoirs = 0;
            foreach (var p in projets)
            {
                var (situation, encaissements, facturesProjet) = await Paiements.SituationAsync(db, p, devis, ct);
                toutesFactures.AddRange(facturesProjet.Select(f => (p, f)));
                tousEncaissements.AddRange(encaissements);
                var duProjet = situation.Sum(s => s.Du);
                var payeProjet = situation.Sum(s => s.Paye);
                contractuel += situation.Sum(s => s.MontantTTC); avoirs += situation.Sum(s => s.Avoirs);
                paye += payeProjet; reste += situation.Sum(s => s.Reste); effets += situation.Sum(s => s.EffetsEnAttente);
                var surface = p.Dalles.Sum(d => d.Surface);
                lignesProjets.Add(new
                {
                    id = p.Id, code = p.Code, libelle = p.Libelle, entite = p.Entite, statut = p.Statut, ville = p.Ville, typeLabel = p.TypeLabel,
                    dalles = p.Dalles.Count, surface,
                    surfaceCoulee = p.Dalles.Where(d => d.EtapesFaites >= EtapeCoulage).Sum(d => d.Surface),
                    surfaceTerminee = p.Dalles.Where(d => d.EtapesFaites >= EtapeReceptionFinale).Sum(d => d.Surface),
                    tauxRealisation = Taux(p.Dalles.Where(d => d.EtapesFaites >= EtapeReceptionFinale).Sum(d => d.Surface), surface),
                    du = duProjet, paye = payeProjet, reste = situation.Sum(s => s.Reste), tauxPaiement = Taux(payeProjet, duProjet),
                });
                // Dalles coulées dont le dû n'est pas entièrement réglé.
                foreach (var s in situation.Where(s => s.Reste > 0))
                    if (p.Dalles.FirstOrDefault(d => d.Id == s.DalleId) is { EtapesFaites: >= EtapeCoulage } d)
                        dallesNonSoldees.Add(new
                        {
                            projetId = p.Id, projetCode = p.Code, dalleId = d.Id, reference = d.Reference, emplacement = d.Emplacement,
                            etape = d.EtapesFaites, du = s.Du, paye = s.Paye, effetsEnAttente = s.EffetsEnAttente, reste = s.Reste, taux = s.Taux,
                        });
            }

            var ids = projets.Select(p => p.Id).ToList();
            var depenses = await db.Depenses.AsNoTracking().Where(x => x.ProjetId != null && ids.Contains(x.ProjetId.Value) && !x.Annule).ToListAsync(ct);
            var factures = toutesFactures.Where(x => !x.Facture.Annulee).ToList();
            var facture = factures.Sum(x => x.Facture.Du);
            var regleFactures = factures.Sum(x => x.Facture.Regle);
            var valides = tousEncaissements.Where(e => !e.Annule && !e.Remboursement).ToList();
            var impayes = tousEncaissements.Where(e => e.RetourneImpaye).OrderByDescending(e => e.RetourneLe).ToList();
            var surfaceTotale = projets.Sum(p => p.Dalles.Sum(d => d.Surface));
            var surfaceTerminee = projets.Sum(p => p.Dalles.Where(d => d.EtapesFaites >= EtapeReceptionFinale).Sum(d => d.Surface));
            var enRetard = factures.Where(x => FacturesEndpoints.Statut(x.Facture) == "retard").ToList();

            return Results.Ok(new
            {
                client = new { id = legal.Id, nom = legal.Nom, nature = legal.Nature, identifiants = legal.Identifiants, adresse = legal.Adresse, exonereTva = legal.ExonereTva },
                indicateurs = new
                {
                    projets = projets.Count,
                    projetsEnCours = projets.Count(p => p.Dalles.Any(d => d.EtapesFaites < EtapeReceptionFinale)),
                    dalles = projets.Sum(p => p.Dalles.Count),
                    dallesTerminees = projets.Sum(p => p.Dalles.Count(d => d.EtapesFaites >= EtapeReceptionFinale)),
                    surfaceTotale,
                    surfaceCoulee = projets.Sum(p => p.Dalles.Where(d => d.EtapesFaites >= EtapeCoulage).Sum(d => d.Surface)),
                    surfaceTerminee,
                    // Taux de réalisation : surface arrivée à la réception finale sur la surface de toutes les dalles.
                    tauxRealisation = Taux(surfaceTerminee, surfaceTotale),
                    // Montant des dalles au prix des devis validés, après avoirs.
                    contractuel = contractuel - avoirs,
                    facture,
                    encaisse = paye,
                    resteAPayer = reste,
                    effetsEnAttente = effets,
                    // Taux de recouvrement : réglé sur facturé (factures non annulées, après avoirs).
                    tauxRecouvrement = Taux(regleFactures, facture),
                    tauxPaiement = Taux(paye, contractuel - avoirs),
                    resteFactures = factures.Sum(x => Math.Max(0, x.Facture.Reste)),
                    facturesEnRetard = enRetard.Count,
                    montantEnRetard = enRetard.Sum(x => x.Facture.Reste),
                    chequesImpayes = impayes.Count,
                    montantImpaye = impayes.Sum(e => e.Montant),
                    depenses = depenses.Sum(x => x.Montant),
                    dernierPaiement = valides.OrderByDescending(e => e.DatePaiement).Select(e => (DateOnly?)e.DatePaiement).FirstOrDefault(),
                },
                projets = lignesProjets,
                dallesNonSoldees,
                factures = toutesFactures.OrderByDescending(x => x.Facture.DateFacture).ThenByDescending(x => x.Facture.Numero).Select(x => new
                {
                    id = x.Facture.Id, numero = x.Facture.Numero, projetId = x.Projet.Id, projetCode = x.Projet.Code, date = x.Facture.DateFacture, echeance = x.Facture.Echeance,
                    du = x.Facture.Du, regle = x.Facture.Regle, reste = Math.Max(0, x.Facture.Reste), statut = FacturesEndpoints.Statut(x.Facture),
                    statutLabel = FacturesEndpoints.LibelleStatut(FacturesEndpoints.Statut(x.Facture)),
                }),
                paiements = tousEncaissements.OrderByDescending(e => e.DatePaiement).ThenByDescending(e => e.CreatedAt).Select(e => new
                {
                    id = e.Id, projetId = e.ProjetId, projetCode = e.ProjetCode, date = e.DatePaiement, mode = e.Mode, modeLabel = ModesPaiement.Libelles.GetValueOrDefault(e.Mode, e.Mode),
                    montant = e.Remboursement ? -e.Montant : e.Montant, reference = e.Reference, banque = e.Banque, enAttente = e.EnAttente(jour),
                    annule = e.Annule, retourneImpaye = e.RetourneImpaye, remboursement = e.Remboursement,
                }),
                impayes = impayes.Select(e => new
                {
                    id = e.Id, projetId = e.ProjetId, projetCode = e.ProjetCode, date = e.DatePaiement, retourneLe = e.RetourneLe,
                    modeLabel = ModesPaiement.Libelles.GetValueOrDefault(e.Mode, e.Mode), montant = e.Montant, reference = e.Reference, banque = e.Banque, motif = e.MotifAnnulation,
                }),
                depenses = new
                {
                    parProjet = depenses.GroupBy(x => x.ProjetCode ?? "").Select(g => new { projetCode = g.Key, montant = g.Sum(x => x.Montant), nombre = g.Count() }).OrderByDescending(x => x.montant),
                    parCategorie = depenses.GroupBy(x => string.IsNullOrWhiteSpace(x.Categorie) ? "Sans catégorie" : x.Categorie!).Select(g => new { categorie = g.Key, montant = g.Sum(x => x.Montant) }).OrderByDescending(x => x.montant),
                },
            });
        }).WithTags("Clients").RequireAuthorization().Exige(Droits.Montants);
    }
}
