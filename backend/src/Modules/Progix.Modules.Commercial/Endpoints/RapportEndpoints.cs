using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Rapport hebdomadaire Excel de la direction commerciale (/api/commercial/rapport.xlsx), lot 9b, repris du « Rapport global » d'Accroch' :
/// onglet « Rapport global » (chiffre d'affaires, affaires, recouvrement par commercial) et onglet « Affaires en cours ». Les chiffres sont ceux des
/// écrans (lots 9a et 10), lus par <see cref="RapportHebdo"/>. <c>GET /api/commercial/rapport</c> rend le même contenu en JSON.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// Droit « com_rapport » (directeur commercial, manager, chef de projet, directeur), refusé à une fonction limitée à son portefeuille ; un compte
/// limité à une société n'a que la sienne.
/// </summary>
public static class RapportEndpoints
{
    /// <summary>Services lus par le rapport.</summary>
    public record Services(CommercialDbContext Db, ChiffreAffaires Ca, Carnet Carnet, BalanceAgee Balance, Perimetre Perimetre, IUtilisateursLookup Utilisateurs)
    {
        public RapportHebdo Rapport => new(Db, Ca, Carnet, Balance, Perimetre, Utilisateurs);
    }

    public const string TypeExcel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial").WithTags("Commercial : rapport").RequireAuthorization()
            .Exige(Droits.ComRapport).Exige(u => !Perimetre.LimiteAuPortefeuille(u), "Le rapport hebdomadaire est réservé à la direction commerciale.");

        g.MapGet("/rapport.xlsx", async (string? entite, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var maintenant = DateTime.UtcNow;
            var m = await s.Rapport.LireRapportAsync(e, user, maintenant);
            return Results.File(RapportHebdo.Excel(m, maintenant), TypeExcel, m.NomFichier);
        });

        g.MapGet("/rapport", async (string? entite, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var m = await s.Rapport.LireRapportAsync(e, user, DateTime.UtcNow);
            return Results.Ok(new
            {
                titre = m.Titre, nomFichier = m.NomFichier, annee = m.Annee, mois = m.Mois, semaine = m.Semaine, arreteAu = m.Au, entite = m.Entite,
                chiffreAffaires = new
                {
                    lignes = m.Ca.Select(l => new
                    {
                        commercialId = l.CommercialId, nom = l.Nom, caMois = l.CaMois, cumulAnnee = l.CumulAnnee, objectifADate = l.ObjectifADate,
                        realisation = l.Realisation, nombreClients = l.NombreClients, objectifAnnuel = l.ObjectifAnnuel,
                    }),
                    total = new
                    {
                        caMois = m.Ca.Sum(l => l.CaMois), cumulAnnee = m.Ca.Sum(l => l.CumulAnnee), objectifADate = m.Ca.Sum(l => l.ObjectifADate),
                        objectifAnnuel = m.Ca.Sum(l => l.ObjectifAnnuel), nombreClients = m.Ca.Sum(l => l.NombreClients),
                    },
                },
                affaires = new
                {
                    lignes = m.Affaires.Select(l => new
                    {
                        commercialId = l.CommercialId, nom = l.Nom, prospectees = l.Prospectees, accrochees = l.Accrochees, transformation = l.Transformation,
                        carnet = l.Carnet, carnetEnMois = l.CarnetEnMois,
                    }),
                    total = new { prospectees = m.Affaires.Sum(l => l.Prospectees), accrochees = m.Affaires.Sum(l => l.Accrochees), carnet = m.Affaires.Sum(l => l.Carnet) },
                },
                recouvrement = new
                {
                    lignes = m.Recouvrement.Select(l => new
                    {
                        commercialId = l.CommercialId, nom = l.Nom, plus40 = l.Plus40, plus60 = l.Plus60, impayes = l.Impayes, recouvreSemaine = l.RecouvreSemaine, total = l.Total,
                    }),
                    total = new
                    {
                        plus40 = m.Recouvrement.Sum(l => l.Plus40), plus60 = m.Recouvrement.Sum(l => l.Plus60), impayes = m.Recouvrement.Sum(l => l.Impayes),
                        recouvreSemaine = m.Recouvrement.Sum(l => l.RecouvreSemaine), total = m.Recouvrement.Sum(l => l.Total),
                    },
                },
                affairesEnCours = m.EnCours.Select(a => new
                {
                    commercial = a.Commercial, code = a.Code, societe = a.Societe, client = a.Client, projet = a.Projet, ville = a.Ville, caEstime = a.CaEstime,
                    statut = a.Statut, prochaineAction = a.ProchaineAction, prevueLe = a.PrevueLe,
                }),
            });
        });
    }
}
