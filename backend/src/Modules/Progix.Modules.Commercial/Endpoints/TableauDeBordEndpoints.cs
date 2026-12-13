using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Tableau de bord de l'activité commerciale (/api/commercial/tableau-de-bord), lot 9b, repris de l'accueil d'Accroch' : vue « direction » (toute
/// l'équipe) ou « portefeuille » (technico-commercial : ses chiffres, ses affaires, ses clients). Chaque bloc n'est rendu qu'avec le droit de son
/// écran, et ses chiffres sont ceux de cet écran (lus par <see cref="RapportHebdo"/>, mêmes services et mêmes filtres) :
/// <list type="bullet">
/// <item><c>chiffreAffaires</c> (« com_ca » ou « com_objectifs ») : CA du mois et de l'année, égaux à <c>/chiffre-affaires/realise</c> et au total de <c>/objectifs</c> ;</item>
/// <item><c>objectifs</c> (« com_objectifs ») : équipe et commerciaux, égaux à <c>/objectifs</c> ;</item>
/// <item><c>pipeline</c> (« com_affaires ») : affaires en cours par étape, accrochées du mois, sources, actions en retard ou proches ;</item>
/// <item><c>carnet</c> (« com_carnet ») : égal aux totaux de <c>/carnet</c> ; <c>creances</c> (« com_recouvrement ») : égal aux indicateurs de <c>/recouvrement</c> ;</item>
/// <item><c>reclamations</c> (périmètre des réclamations) et <c>validations</c> (droits d'étape) : mêmes critères que <c>/a-traiter</c>.</item>
/// </list>
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// Droit « com_tableau » ; un compte limité à une société n'a que la sienne ; <c>entite=</c> choisit une société (les deux sinon).
/// </summary>
public static class TableauDeBordEndpoints
{
    /// <summary>Nombre d'actions à venir ou en retard rendues (Accroch' : 8).</summary>
    public const int ActionsMax = 8;

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/tableau-de-bord").WithTags("Commercial : tableau de bord").RequireAuthorization().Exige(Droits.ComTableau);

        g.MapGet("/", async (string? entite, [AsParameters] RapportEndpoints.Services s, ClaimsPrincipal user) =>
        {
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var maintenant = DateTime.UtcNow;
            var aujourdhui = DateOnly.FromDateTime(maintenant);
            var annee = aujourdhui.Year;
            var limite = Perimetre.LimiteAuPortefeuille(user);
            var rapport = s.Rapport;
            var db = s.Db;

            // ---------- Chiffre d'affaires et objectifs (lot 9a)
            object? chiffreAffaires = null, objectifs = null;
            if (user.Peut(Droits.ComCa) || user.Peut(Droits.ComObjectifs))
            {
                var lignes = await rapport.LignesAnneeAsync(annee, e, user);
                var duMois = lignes.Where(l => l.Ligne.Date.Month == aujourdhui.Month).ToList();
                chiffreAffaires = new
                {
                    annee, mois = aujourdhui.Month,
                    caMois = duMois.Sum(l => l.Montant),
                    decadesMois = Enumerable.Range(1, 3).Select(d => duMois.Where(l => l.Decade == d).Sum(l => l.Montant)),
                    caAnnee = lignes.Sum(l => l.Montant),
                    mensuel = Statistiques.Mensuel(lignes, annee),
                };
                if (user.Peut(Droits.ComObjectifs))
                {
                    var suivi = await rapport.SuiviAsync(annee, e, lignes, user, maintenant);
                    object Stat(StatCommercialSuivi x) => new
                    {
                        commercialId = x.CommercialId, nom = x.Nom, initiales = x.Initiales, objectif = x.Objectif, attendu = x.Attendu, realise = x.Realise, ecart = x.Ecart,
                        realisation = x.Realisation, gagnees = x.Gagnees, ratees = x.Ratees, cloturees = x.Cloturees, conversion = x.Conversion, enCours = x.EnCours,
                        prospectsConvertis = x.ProspectsConvertis, caMois = x.CaMois,
                    };
                    objectifs = new
                    {
                        annee, prorata = Math.Round(suivi.Prorata, 4),
                        equipe = new
                        {
                            objectif = suivi.Objectif, attendu = suivi.Attendu, realise = suivi.Realise, ecart = suivi.Realise - suivi.Attendu, realisation = suivi.Realisation,
                            gagnees = suivi.Gagnees, cloturees = suivi.Cloturees, conversion = suivi.Conversion, caMois = suivi.CaMois,
                            prospectsConvertis = suivi.Commerciaux.Sum(x => x.ProspectsConvertis), enCours = suivi.Commerciaux.Sum(x => x.EnCours),
                        },
                        commerciaux = suivi.Commerciaux.Select(Stat),
                        moi = limite ? suivi.Commerciaux.Select(Stat).FirstOrDefault() : null,
                        horsEquipe = suivi.HorsEquipe, nonAffecte = suivi.NonAffecte, total = suivi.Total,
                    };
                }
            }

            // ---------- Pipeline, accrochées du mois, sources de l'année, actions (affaires du périmètre, lot 6)
            object? pipeline = null;
            if (user.Peut(Droits.ComAffaires))
            {
                var affaires = s.Perimetre.Affaires(user).AsNoTracking();
                if (e is not null) affaires = affaires.Where(a => a.Entite == e);
                var parStatut = await affaires.Where(a => StatutsAffaire.Ouverts.Contains(a.Statut))
                    .GroupBy(a => a.Statut).Select(x => new { Statut = x.Key, Nombre = x.Count(), Ca = x.Sum(a => a.CaEstime ?? 0) }).ToListAsync();
                var debutMois = new DateOnly(annee, aujourdhui.Month, 1);
                var debutAnnee = new DateOnly(annee, 1, 1);
                var accrocheesMois = await affaires.CountAsync(a => StatutsAffaire.Gagnes.Contains(a.Statut) && a.DateAccroche >= debutMois);
                var suiviesMois = await affaires.CountAsync(a => StatutsAffaire.Ouverts.Contains(a.Statut) || a.DateCloture >= debutMois);
                var sources = await affaires.Where(a => StatutsAffaire.Gagnes.Contains(a.Statut) && a.DateCloture >= debutAnnee)
                    .GroupBy(a => a.Source).Select(x => new { Source = x.Key, Nombre = x.Count() }).ToListAsync();
                var libellesSources = await db.Listes.AsNoTracking().Where(l => l.Type == TypesListe.Source).ToDictionaryAsync(l => l.Code, l => l.Libelle);

                // Actions en retard ou à venir dans le délai réglé (paramètre « jours_actions », 7 jours au départ).
                var parametre = await db.Parametres.AsNoTracking().FirstOrDefaultAsync(p => p.Cle == ClesParametre.JoursActions);
                var jours = int.TryParse(parametre?.Valeur, out var j) && j > 0 ? j : 7;
                var limiteActions = aujourdhui.AddDays(jours);
                var actions = await affaires.Where(a => a.ProchaineAction != null && a.ProchaineActionDate != null && a.ProchaineActionDate <= limiteActions)
                    .OrderBy(a => a.ProchaineActionDate).ThenBy(a => a.Code).Take(ActionsMax).ToListAsync();
                var ficheIds = actions.Select(a => a.FicheId).Distinct().ToList();
                var clients = await db.Fiches.AsNoTracking().Where(f => ficheIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.RaisonSociale);

                var etapes = StatutsAffaire.Ouverts.Select(st => new
                {
                    statut = st, libelle = Pipeline.Libelle(st),
                    nombre = parStatut.FirstOrDefault(p => p.Statut == st)?.Nombre ?? 0, caEstime = parStatut.FirstOrDefault(p => p.Statut == st)?.Ca ?? 0,
                }).ToList();
                pipeline = new
                {
                    etapes, enCours = etapes.Sum(x => x.nombre), caEnCours = etapes.Sum(x => x.caEstime),
                    accrocheesMois, suiviesMois,
                    sources = sources.OrderByDescending(x => x.Nombre).ThenBy(x => x.Source)
                        .Select(x => new { code = x.Source, libelle = libellesSources.GetValueOrDefault(x.Source, x.Source), nombre = x.Nombre }),
                    joursActions = jours,
                    actions = actions.Select(a => new
                    {
                        affaireId = a.Id, code = a.Code, projet = a.Projet, client = clients.GetValueOrDefault(a.FicheId, ""), commercialNom = a.CommercialNom,
                        prochaineAction = a.ProchaineAction, prevueLe = a.ProchaineActionDate, enRetard = a.ProchaineActionDate < aujourdhui,
                    }),
                };
            }

            // ---------- Carnet (lot 10)
            object? carnet = null;
            if (user.Peut(Droits.ComCarnet))
            {
                var lu = await rapport.CarnetAsync(e, user, aujourdhui);
                carnet = new
                {
                    affaires = lu.Lignes.Count, commande = lu.Commande, livre = lu.Livre, reste = lu.Reste,
                    estimeARelier = new { nombre = lu.EstimesARelier.Count(), montant = lu.EstimesARelier.Sum(l => l.Valeur.Reste) },
                    caTroisMois = new { du = lu.Du, au = lu.Au, montant = lu.MontantTroisMois, moyenMensuel = Math.Round(lu.MontantTroisMois / 3, 2) },
                    visibilite = lu.Visibilite,
                };
            }

            // ---------- Créances : balance du jour (lot 10)
            object? creances = null;
            if (user.Peut(Droits.ComRecouvrement))
            {
                var bal = await rapport.BalanceAsync(e, user, aujourdhui);
                var t = bal.Total;
                creances = new
                {
                    arreteAu = bal.Au,
                    tranches = TranchesBalance.Toutes.Select((x, i) => new { code = x.Code, libelle = x.Libelle, montant = t.Tranches[i] }),
                    total = t.Total, plus60 = t.Plus60, echu = t.Echu, dontImpayes = t.DontImpayes, dontEffets = t.DontEffets, blNonFactures = t.BlNonFactures,
                    impayesEnCours = bal.ImpayesEnCours, nombreImpayes = bal.RetoursEnCours.Count,
                    recouvre7j = bal.Recouvre7j, effetsRecus7j = bal.EffetsRecus7j, plafondsDepasses = bal.PlafondsDepasses,
                };
            }

            // ---------- Réclamations hors délai (périmètre) et validations à faire (droits d'étape), critères de /a-traiter
            var reclamationsVisibles = s.Perimetre.Reclamations(user).AsNoTracking();
            if (e is not null) reclamationsVisibles = reclamationsVisibles.Where(r => r.Entite == e);
            var horsDelai = await reclamationsVisibles.CountAsync(r => r.Etape == EtapesReclamation.Traitement && r.Echeance < maintenant);
            var reclamationsEnCours = await reclamationsVisibles.CountAsync(r => r.Etape != EtapesReclamation.Cloturee);

            var etapesOuverture = CircuitOuverture.EtapesATraiter.Where(x => user.Peut(CircuitOuverture.Fonctionnalite(x)!)).ToList();
            var statutsPlafond = new List<string>();
            if (user.Peut(Droits.ComPlafondAvis)) statutsPlafond.Add(StatutsPlafond.AttenteDirecteurCommercial);
            if (user.Peut(Droits.ComPlafondDecision)) statutsPlafond.Add(StatutsPlafond.AttenteDirection);
            var ouvertures = etapesOuverture.Count == 0 ? 0 : await db.Ouvertures.CountAsync(o => etapesOuverture.Contains(o.Etape) && (e == null || o.Entite == e));
            var plafonds = statutsPlafond.Count == 0 ? 0 : await db.DemandesPlafond.CountAsync(d => statutsPlafond.Contains(d.Statut) && (e == null || d.Entite == e));

            return Results.Ok(new
            {
                profil = limite ? "portefeuille" : "direction",
                arreteAu = aujourdhui, annee, mois = aujourdhui.Month, semaine = RapportHebdo.Semaine(aujourdhui), entite = e,
                chiffreAffaires, objectifs, pipeline, carnet, creances,
                reclamations = new { horsDelai, enCours = reclamationsEnCours },
                validations = new { ouvertures, plafonds, total = ouvertures + plafonds, valideur = etapesOuverture.Count + statutsPlafond.Count > 0 },
                peutRapport = user.Peut(Droits.ComRapport) && !limite,
                peutCreerAffaire = user.Peut(Droits.ComAffaires, Droits.Modification),
            });
        });
    }
}
