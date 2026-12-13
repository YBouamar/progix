using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;
using static Progix.Modules.Commercial.Endpoints.FichesEndpoints;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>
/// Balance âgée, impayés et leur suivi, règlements, photos hebdomadaires (/api/commercial/recouvrement et /api/commercial/impayes), lot 10.
/// Rien ne se saisit plus (Accroch' importait la balance et saisissait règlements et impayés) : tout se lit dans Facturation et Négoce
/// (<see cref="BalanceAgee"/>, décisions D14 et D15) ; seul s'écrit le commentaire de suivi d'un retour impayé, dont la régularisation se constate.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// <list type="bullet">
/// <item>Lecture : droit « com_recouvrement » ; le technico-commercial ne voit que les clients dont il est titulaire chez la société ; un compte
/// limité, sa société.</item>
/// <item>Commentaire de suivi d'un impayé : « com_impayes_suivi » (directeur commercial, comptabilité client, responsable administratif), société
/// contrôlée dans le point d'accès (réserve B3 : le chemin ne porte pas de société).</item>
/// </list>
/// </summary>
public static class RecouvrementEndpoints
{
    public record SaisieSuivi(string? Commentaire);

    /// <summary>Services lus par le recouvrement.</summary>
    public record Services(CommercialDbContext Db, IEnumerable<ICreancesClients> Sources, IPartenairesLookup Partenaires)
    {
        public BalanceAgee Balance => new(Db, Sources, Partenaires);
    }

    public const int LongueurCommentaire = 2000;
    private static DateOnly Aujourdhui => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Vrai si la personne voit ce client chez cette société : société imposée respectée, technico-commercial titulaire du client.</summary>
    internal static bool Voit(ClaimsPrincipal u, string entite, ConditionsBalance? conditions) =>
        u.VoitEntite(entite) && (!Perimetre.LimiteAuPortefeuille(u) || conditions?.CommercialId == u.UserId());

    private static object Solde(SoldeBalance s) => new
    {
        tranches = s.Tranches, echu = s.Echu, dontImpayes = s.DontImpayes, dontEffets = s.DontEffets, blNonFactures = s.BlNonFactures,
        factures = s.Factures, plus60 = s.Plus60, total = s.Total,
    };

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/recouvrement").WithTags("Commercial : recouvrement").RequireAuthorization().Exige(Droits.ComRecouvrement);

        // ---------- Balance âgée : du jour, ou une photo hebdomadaire (situation=), comparée au besoin à une photo (comparer=)

        g.MapGet("/", async (string? entite, Guid? commercialId, bool? sansCommercial, DateOnly? situation, DateOnly? comparer, [AsParameters] Services s,
            ClaimsPrincipal user) =>
        {
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var limite = Perimetre.LimiteAuPortefeuille(user);
            var moi = user.UserId();
            var aujourdhui = Aujourdhui;
            var photo = situation is { } d && d != aujourdhui;

            // Lignes : (partenaire, société, solde, recouvré 7 j, effets reçus 7 j, impayés, titulaire à retenir pour le filtre).
            List<(Guid Partenaire, string Entite, SoldeBalance Solde, decimal? Recouvre, decimal? Effets, int Impayes, Guid? Commercial)> lignes;
            SituationBalance? jour = null;
            if (photo)
            {
                var photos = await s.Db.PhotosBalance.AsNoTracking().Where(p => p.DateSituation == situation && (e == null || p.Entite == e)).ToListAsync();
                if (photos.Count == 0 && !await s.Db.PhotosBalance.AnyAsync(p => p.DateSituation == situation))
                    return Results.NotFound(new { message = $"Aucune photo de la balance au {situation:dd/MM/yyyy}." });
                // Une photo garde le titulaire de sa date : le technico-commercial y voit les clients qu'il tenait alors.
                lignes = photos.Select(p => (p.PartenaireId, p.Entite, SoldeBalance.De(p), (decimal?)null, (decimal?)null, 0, p.CommercialId)).ToList();
            }
            else
            {
                jour = await s.Balance.LireAsync(e, aujourdhui);
                var cond = await s.Balance.ConditionsAsync(jour.Lignes.Select(l => l.PartenaireId));
                lignes = jour.Lignes.Select(l => (l.PartenaireId, l.Entite, l.Solde, (decimal?)l.Recouvre7j, (decimal?)l.EffetsRecus7j, l.Impayes,
                    cond.GetValueOrDefault((l.PartenaireId, l.Entite))?.CommercialId)).ToList();
            }
            lignes = lignes.Where(l => user.VoitEntite(l.Entite) && (!limite || l.Commercial == moi)).ToList();
            if (!limite && sansCommercial == true) lignes = lignes.Where(l => l.Commercial is null).ToList();
            else if (!limite && commercialId is { } cid) lignes = lignes.Where(l => l.Commercial == cid).ToList();

            var partenaires = lignes.Select(l => l.Partenaire).Distinct().ToList();
            var conditions = await s.Balance.ConditionsAsync(partenaires);
            var fiches = await s.Balance.FichesAsync(partenaires);
            var noms = await s.Partenaires.NomsAsync(partenaires);
            var equipe = await ChiffreAffairesEndpoints.NomsEquipeAsync(s.Db);
            Dictionary<(Guid, string), decimal> compares = [];
            if (comparer is { } dc)
                compares = (await s.Db.PhotosBalance.AsNoTracking().Where(p => p.DateSituation == dc && (e == null || p.Entite == e)).ToListAsync())
                    .ToDictionary(p => (p.PartenaireId, p.Entite), p => p.Total);

            string? NomCommercial(Guid? id, ConditionsBalance? c) => id is { } i ? equipe.GetValueOrDefault(i) ?? (c?.CommercialId == i ? c.CommercialNom : null) : null;
            var rendu = lignes.Select(l =>
            {
                var c = conditions.GetValueOrDefault((l.Partenaire, l.Entite));
                return new
                {
                    partenaireId = l.Partenaire, entite = l.Entite, ficheId = fiches.TryGetValue(l.Partenaire, out var f) ? f : (Guid?)null,
                    client = noms.GetValueOrDefault(l.Partenaire) ?? "", codeClient = c?.CodeClient,
                    commercialId = l.Commercial, commercialNom = NomCommercial(l.Commercial, c),
                    assurance = c?.Assurance, plafond = c?.Plafond, depassePlafond = BalanceAgee.DepassePlafond(l.Solde.Total, c?.Plafond),
                    solde = l.Solde, recouvre7j = l.Recouvre, effetsRecus7j = l.Effets, impayes = l.Impayes,
                    totalCompare = comparer is null ? (decimal?)null : compares.GetValueOrDefault((l.Partenaire, l.Entite)),
                };
            }).OrderByDescending(x => x.solde.Total).ThenBy(x => x.client).ToList();

            var total = SoldeBalance.Somme(rendu.Select(x => x.solde));
            var retours = jour?.Retours.Where(r => !r.Regularise && rendu.Any(x => x.partenaireId == r.ClientId && x.entite == r.Entite)).ToList();
            return Results.Ok(new
            {
                arreteAu = photo ? situation!.Value : aujourdhui, photo, entite = e, comparer,
                tranches = TranchesBalance.Toutes.Select(t => new { code = t.Code, libelle = t.Libelle }),
                lignes = rendu.Select(x => new
                {
                    x.partenaireId, x.entite, x.ficheId, x.client, x.codeClient, x.commercialId, x.commercialNom, x.assurance, x.plafond, x.depassePlafond,
                    solde = Solde(x.solde), x.recouvre7j, x.effetsRecus7j, x.impayes, x.totalCompare,
                }),
                parCommercial = rendu.GroupBy(x => x.commercialId)
                    .Select(grp => (grp.Key, Nom: grp.Key is null ? "Sans commercial" : grp.First().commercialNom ?? "", Solde: SoldeBalance.Somme(grp.Select(x => x.solde)),
                        Recouvre: grp.Sum(x => x.recouvre7j ?? 0)))
                    .OrderByDescending(x => x.Solde.Total)
                    .Select(x => new { commercialId = x.Key, nom = x.Nom, solde = Solde(x.Solde), recouvre7j = x.Recouvre }).ToList(),
                totaux = Solde(total),
                indicateurs = new
                {
                    total = total.Total, plus60 = total.Plus60, echu = total.Echu, dontImpayes = total.DontImpayes, dontEffets = total.DontEffets,
                    impayesEnCours = retours?.Sum(r => r.Montant), nombreImpayes = retours?.Count,
                    recouvre7j = photo ? (decimal?)null : rendu.Sum(x => x.recouvre7j ?? 0), effetsRecus7j = photo ? (decimal?)null : rendu.Sum(x => x.effetsRecus7j ?? 0),
                    plafondsDepasses = rendu.Count(x => x.depassePlafond),
                    totalCompare = comparer is null ? (decimal?)null : rendu.Sum(x => x.totalCompare ?? 0),
                },
                commerciaux = limite ? new List<object>() : rendu.Where(x => x.commercialId is not null).GroupBy(x => x.commercialId)
                    .Select(x => new { id = x.Key, nom = x.First().commercialNom }).OrderBy(x => x.nom).Cast<object>().ToList(),
                peutCommenter = user.Peut(Droits.ComImpayesSuivi),
            });
        });

        // ---------- Dates des photos hebdomadaires (les plus récentes d'abord)

        g.MapGet("/photos", async (CommercialDbContext db) => Results.Ok(new
        {
            dates = await db.PhotosBalance.AsNoTracking().Select(p => p.DateSituation).Distinct().OrderByDescending(d => d).Take(104).ToListAsync(),
        }));

        // ---------- Retours impayés (non régularisés par défaut), avec leur suivi

        g.MapGet("/impayes", async (string? entite, bool? regularises, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var aujourdhui = Aujourdhui;
            var retours = new List<RetourImpaye>();
            foreach (var src in s.Sources) retours.AddRange(await src.RetoursImpayesAsync(e));
            if (regularises != true) retours = retours.Where(r => !r.Regularise).ToList();
            var conditions = await s.Balance.ConditionsAsync(retours.Select(r => r.ClientId));
            retours = retours.Where(r => Voit(user, r.Entite, conditions.GetValueOrDefault((r.ClientId, r.Entite)))).ToList();
            var ids = retours.Select(r => r.EncaissementId).ToList();
            var suivis = await s.Db.SuivisImpayes.AsNoTracking().Where(x => ids.Contains(x.EncaissementId)).OrderByDescending(x => x.CreatedAt).ToListAsync();
            var noms = await s.Partenaires.NomsAsync(retours.Select(r => r.ClientId).Distinct());
            var fiches = await s.Balance.FichesAsync(retours.Select(r => r.ClientId));
            return Results.Ok(new
            {
                total = retours.Where(r => !r.Regularise).Sum(r => r.Montant),
                items = retours.OrderBy(r => r.Regularise).ThenBy(r => r.RetourneLe).Select(r =>
                {
                    var siens = suivis.Where(x => x.Source == r.Source && x.EncaissementId == r.EncaissementId).ToList();
                    var dernier = siens.FirstOrDefault();
                    return new
                    {
                        source = r.Source, id = r.EncaissementId, entite = r.Entite, partenaireId = r.ClientId, client = noms.GetValueOrDefault(r.ClientId) ?? "",
                        ficheId = fiches.TryGetValue(r.ClientId, out var f) ? f : (Guid?)null, projetId = r.ProjetId, mode = r.Mode, reference = r.Reference,
                        montant = r.Montant, dateReglement = r.DateReglement, retourneLe = r.RetourneLe, motif = r.Motif, regularise = r.Regularise,
                        joursDepuisRetour = BalanceAgee.Age(r.RetourneLe, aujourdhui),
                        suivis = siens.Count,
                        dernierSuivi = dernier is null ? null : new { commentaire = dernier.Commentaire, par = dernier.ParNom, le = dernier.CreatedAt },
                    };
                }),
                peutCommenter = user.Peut(Droits.ComImpayesSuivi),
            });
        });

        // ---------- Règlements d'une période (sept derniers jours par défaut)

        g.MapGet("/reglements", async (DateOnly? du, DateOnly? au, string? entite, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var fin = au ?? Aujourdhui;
            var debut = du ?? fin.AddDays(1 - BalanceAgee.JoursRecouvre);
            if (debut > fin) return Conflit("La date de début doit précéder la date de fin.");
            if (fin.DayNumber - debut.DayNumber > 366) return Conflit("Choisissez une période d'un an au plus.");
            var reglements = new List<ReglementClient>();
            foreach (var src in s.Sources) reglements.AddRange(await src.ReglementsAsync(debut, fin, e));
            var conditions = await s.Balance.ConditionsAsync(reglements.Select(r => r.ClientId));
            reglements = reglements.Where(r => Voit(user, r.Entite, conditions.GetValueOrDefault((r.ClientId, r.Entite)))).ToList();
            var noms = await s.Partenaires.NomsAsync(reglements.Select(r => r.ClientId).Distinct());
            return Results.Ok(new
            {
                du = debut, au = fin, entite = e,
                recouvre = reglements.Where(BalanceAgee.CompteDansRecouvre).Sum(r => r.Montant),
                effetsRecus = reglements.Where(r => !BalanceAgee.CompteDansRecouvre(r)).Sum(r => r.Montant),
                items = reglements.OrderByDescending(r => r.Date).Select(r => new
                {
                    source = r.Source, id = r.Id, entite = r.Entite, partenaireId = r.ClientId, client = noms.GetValueOrDefault(r.ClientId) ?? "", projetId = r.ProjetId,
                    date = r.Date, mode = r.Mode, montant = r.Montant, compteDansRecouvre = BalanceAgee.CompteDansRecouvre(r),
                }),
            });
        });

        // ---------- Pièces ouvertes d'un client (relance) : factures avec âge, échéance et retard, bons non facturés, retours impayés

        g.MapGet("/clients/{partenaireId:guid}", async (Guid partenaireId, string? entite, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var aujourdhui = Aujourdhui;
            var pieces = new List<PieceOuverte>();
            var retours = new List<RetourImpaye>();
            foreach (var src in s.Sources)
            {
                pieces.AddRange((await src.PiecesOuvertesAsync(e)).Where(p => p.ClientId == partenaireId && p.ResteTTC > 0));
                retours.AddRange((await src.RetoursImpayesAsync(e)).Where(r => r.ClientId == partenaireId));
            }
            var conditions = await s.Balance.ConditionsAsync([partenaireId]);
            pieces = pieces.Where(p => Voit(user, p.Entite, conditions.GetValueOrDefault((partenaireId, p.Entite)))).ToList();
            retours = retours.Where(r => Voit(user, r.Entite, conditions.GetValueOrDefault((partenaireId, r.Entite)))).ToList();
            var visible = Entites.Labels.Keys.Any(x => (e is null || x == e) && Voit(user, x, conditions.GetValueOrDefault((partenaireId, x))));
            if (!visible) return Results.NotFound();
            var fiches = await s.Balance.FichesAsync([partenaireId]);
            var noms = await s.Partenaires.NomsAsync([partenaireId]);
            var lignes = BalanceAgee.Calculer(pieces, retours, [], aujourdhui);
            return Results.Ok(new
            {
                partenaireId, client = noms.GetValueOrDefault(partenaireId) ?? "", ficheId = fiches.TryGetValue(partenaireId, out var f) ? f : (Guid?)null, entite = e,
                societes = lignes.Select(l =>
                {
                    var c = conditions.GetValueOrDefault((partenaireId, l.Entite));
                    return new
                    {
                        entite = l.Entite, codeClient = c?.CodeClient, plafond = c?.Plafond, assurance = c?.Assurance,
                        depassePlafond = BalanceAgee.DepassePlafond(l.Solde.Total, c?.Plafond), solde = Solde(l.Solde),
                    };
                }),
                pieces = pieces.OrderBy(p => p.Date).Select(p => new
                {
                    source = p.Source, type = p.Type, id = p.PieceId, numero = p.Numero, entite = p.Entite, projetId = p.ProjetId, date = p.Date, echeance = p.Echeance,
                    age = BalanceAgee.Age(p.Date, aujourdhui), tranche = p.Type == TypesPiece.Facture ? TranchesBalance.Toutes[TranchesBalance.Rang(BalanceAgee.Age(p.Date, aujourdhui))].Code : null,
                    joursRetard = p.Echeance is { } ech && ech < aujourdhui ? aujourdhui.DayNumber - ech.DayNumber : 0,
                    reste = p.ResteTTC, effetsEnPortefeuille = p.EffetsEnPortefeuille,
                }),
                retours = retours.OrderByDescending(r => r.RetourneLe).Select(r => new
                {
                    source = r.Source, id = r.EncaissementId, entite = r.Entite, mode = r.Mode, reference = r.Reference, montant = r.Montant,
                    dateReglement = r.DateReglement, retourneLe = r.RetourneLe, motif = r.Motif, regularise = r.Regularise,
                }),
            });
        });

        // ---------- Commentaires de suivi d'un retour impayé (la régularisation se constate, décision D15)

        var i = app.MapGroup("/api/commercial/impayes").WithTags("Commercial : recouvrement").RequireAuthorization().Exige(Droits.ComRecouvrement);

        i.MapGet("/{source}/{id:guid}/suivi", async (string source, Guid id, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            var r = await RetourAsync(s, source, id);
            if (r is null) return Results.NotFound();
            var conditions = await s.Balance.ConditionsAsync([r.ClientId]);
            // Pièce de l'autre société ou client hors du portefeuille : inexistante (404), comme toute pièce ouverte par son identifiant.
            if (!Voit(user, r.Entite, conditions.GetValueOrDefault((r.ClientId, r.Entite)))) return Results.NotFound();
            var noms = await s.Partenaires.NomsAsync([r.ClientId]);
            var suivis = await s.Db.SuivisImpayes.AsNoTracking().Where(x => x.Source == r.Source && x.EncaissementId == id).OrderByDescending(x => x.CreatedAt).ToListAsync();
            return Results.Ok(new
            {
                retour = new
                {
                    source = r.Source, id = r.EncaissementId, entite = r.Entite, partenaireId = r.ClientId, client = noms.GetValueOrDefault(r.ClientId) ?? "",
                    projetId = r.ProjetId, mode = r.Mode, reference = r.Reference, montant = r.Montant, dateReglement = r.DateReglement, retourneLe = r.RetourneLe,
                    motif = r.Motif, regularise = r.Regularise,
                },
                suivis = suivis.Select(x => new { id = x.Id, commentaire = x.Commentaire, parId = x.ParId, par = x.ParNom, le = x.CreatedAt }),
                peutCommenter = user.Peut(Droits.ComImpayesSuivi),
            });
        });

        i.MapPost("/{source}/{id:guid}/suivi", async (string source, Guid id, SaisieSuivi saisie, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            var commentaire = Net(saisie.Commentaire);
            if (commentaire is null) return Conflit("Écrivez le commentaire de suivi.");
            if (commentaire.Length > LongueurCommentaire) return Conflit($"Le commentaire dépasse {LongueurCommentaire} caractères.");
            var r = await RetourAsync(s, source, id);
            if (r is null) return Results.NotFound();
            // Réserve B3 : le chemin ne porte pas de société, elle se contrôle ici.
            if (user.RefusPiece(r.Entite) is { } refus) return refus;
            var suivi = new SuiviImpaye
            {
                Source = r.Source, EncaissementId = r.EncaissementId, Entite = r.Entite, Commentaire = commentaire, ParId = user.UserId(), ParNom = user.UserName(),
            };
            s.Db.SuivisImpayes.Add(suivi);
            await s.Db.SaveChangesAsync();
            return Results.Ok(new { id = suivi.Id, commentaire = suivi.Commentaire, parId = suivi.ParId, par = suivi.ParNom, le = suivi.CreatedAt, regularise = r.Regularise });
        }).Exige(Droits.ComImpayesSuivi);
    }

    /// <summary>Retour impayé d'une source (« projets » ou « negoce »), lu par le contrat des créances ; null si la source ou le retour est inconnu.</summary>
    private static async Task<RetourImpaye?> RetourAsync(Services s, string source, Guid id)
    {
        var src = s.Sources.FirstOrDefault(x => x.Source == source);
        if (src is null) return null;
        return (await src.RetoursImpayesAsync(null)).FirstOrDefault(r => r.EncaissementId == id);
    }
}
