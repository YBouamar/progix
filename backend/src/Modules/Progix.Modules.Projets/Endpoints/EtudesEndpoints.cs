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
/// Page Étude (refaite le 2026-12-26) : les projets en étude, du devis à la validation des fichiers de leurs dalles. Le directeur, le chef de projet et l'ingénieur en chef
/// voient tout ; un ingénieur, les seuls projets dont il est l'ingénieur d'étude. Rangée jour par jour comme le Planning, ou en agenda avec « du » et « au ». Aucun montant.
/// </summary>
public static class EtudesEndpoints
{
    public const int TaillePage = 20;

    // Filtres de la page, en plus des étapes.
    public const string AAffecter = "a_affecter";
    public const string EnRetard = "retard";
    public const string SansDate = "sans_date";

    internal static bool VoitTout(ClaimsPrincipal u) => u.AUnRole(Policies.RolesAffectationEtude);

    /// <summary>« À affecter », « En retard » et « Sans date » (jamais fixée, ou à renouveler) ; un projet qui attend le client n'attend pas de date.</summary>
    private static bool Garde(ProjetEnEtude e, string? filtre, string situation) => filtre switch
    {
        null or "" => true,
        AAffecter => e.Ingenieur is null,
        EnRetard => situation == DateEtude.Retard,
        SansDate => situation is DateEtude.SansDate or DateEtude.Nouvelle,
        _ => e.Etape == filtre,
    };

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/api/etudes", async (string? filtre, string? q, Guid? ingenieur, int? page, string? quand, DateOnly? livraisonDu, DateOnly? livraisonAu, DateOnly? du, DateOnly? au, bool? toutAPlanifier, bool? toutClient,
            ProjetsDbContext db, SuiviEtudes suivi, IPartenairesLookup partenaires, IUtilisateursLookup users,
            IFichiersLookup fichiers, IHabilitations habilitations, ClaimsPrincipal user) =>
        {
            if (!user.AUnRole(EtudeProjet.RolesVue)) return Results.Forbid();
            var tout = VoitTout(user);
            var projets = SuiviEtudes.EnEtude(db);
            var miens = SuiviEtudes.DeLIngenieur(db, user.UserId());
            if (!tout) projets = projets.Where(p => miens.Contains(p.Id));
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = $"%{q.Trim()}%";
                var clients = await partenaires.RechercherAsync(q);
                projets = projets.Where(p => EF.Functions.ILike(p.Code, like) || EF.Functions.ILike(p.Libelle, like) || EF.Functions.ILike(p.Ville ?? "", like) || clients.Contains(p.ClientId));
            }
            // Ingénieurs proposés par le filtre : les actifs, et ceux qui portent encore une étude.
            var actifs = await users.ParRolesAsync(EtudeProjet.RolesIngenieur);
            var affectes = !tout ? [] : await db.Affectations.AsNoTracking().Where(a => a.Fonction == Fonctions.IngenieurEtude && a.Fin == null && SuiviEtudes.EnEtude(db).Any(p => p.Id == a.ProjetId))
                .Select(a => new { a.UserId, a.UserNom }).Distinct().ToListAsync();
            if (tout && ingenieur is Guid choisi)
            {
                var siens = SuiviEtudes.DeLIngenieur(db, choisi);
                projets = projets.Where(p => siens.Contains(p.Id));
            }

            var jour = HeureMaroc.Aujourdhui;
            var liste = (await suivi.ChargerAsync(projets)).Select(e => (E: e, Situation: e.Situation(jour))).ToList();
            object Compteur(string code, string label) => new { code, label, nb = liste.Count(x => Garde(x.E, code, x.Situation)) };
            var compteurs = new[] { Compteur("", "Tous"), Compteur(AAffecter, "À affecter"), Compteur(EnRetard, "En retard"), Compteur(SansDate, "Sans date") }
                .Concat(EtapesEtude.Ordre.Where(x => x != EtapesEtude.Terminee).Select(x => Compteur(x, EtapesEtude.Labels[x])));
            var ingenieurs = actifs.Select(u => new { id = u.Id, nom = u.Nom, actif = true })
                .Concat(affectes.Where(a => actifs.All(u => u.Id != a.UserId)).DistinctBy(a => a.UserId).Select(a => new { id = a.UserId, nom = a.UserNom, actif = false }));

            // À planifier : ceux sans ingénieur d'abord. Dans un jour, les plus récents en tête.
            var garde = liste.Where(x => Garde(x.E, filtre, x.Situation)).OrderByDescending(x => x.E.Projet.DateCreation).ThenBy(x => x.E.Projet.Code).ToLookup(x => RangementEtudes.Groupe(x.Situation));
            var aPlanifier = garde[RangementEtudes.APlanifier].OrderBy(x => x.E.Ingenieur is null ? 0 : 1).Select(x => x.E);
            var dates = garde[RangementEtudes.Jour].OrderBy(x => x.E.Date);

            if (du is DateOnly debut && au is DateOnly fin)
            {
                object Evenement(ProjetEnEtude e) => new
                {
                    id = e.Projet.Id, code = e.Projet.Code, libelle = e.Projet.Libelle, bloque = e.Projet.Bloque, ingenieur = e.Ingenieur?.UserNom, date = e.Date,
                    situation = e.Situation(jour), situationLabel = DateEtude.Labels[e.Situation(jour)], etapeLabel = EtapesEtude.Labels[e.Etape], lien = LiensProjet.Etude(e.Projet.Id, e.Etape),
                };
                return Results.Ok(new
                {
                    items = dates.Concat(garde[RangementEtudes.Client]).Where(x => x.E.Date >= debut && x.E.Date <= fin).OrderBy(x => x.E.Date).Select(x => Evenement(x.E)),
                    sansDate = aPlanifier.Select(Evenement), clientSansDate = garde[RangementEtudes.Client].Count(x => x.E.Date is null), aujourdhui = jour, voitTout = tout, compteurs, ingenieurs,
                });
            }

            bool Retient(ProjetEnEtude e, string groupe) => RangementEtudes.Retient(quand, livraisonDu, livraisonAu, groupe, e.Date, jour);
            var ranges = RangementEtudes.Decouper(aPlanifier.Where(e => Retient(e, RangementEtudes.APlanifier)).ToList(),
                dates.Where(x => x.E.Date is not null && Retient(x.E, RangementEtudes.Jour)).Select(x => (x.E, x.E.Date!.Value)).ToList(),
                garde[RangementEtudes.Client].Select(x => x.E).Where(e => Retient(e, RangementEtudes.Client)).ToList(), page ?? 1, TaillePage, toutAPlanifier ?? false, toutClient ?? false);
            var montres = ranges.Items;
            var noms = await partenaires.NomsAsync(montres.Select(e => e.Projet.ClientId).Distinct());
            var nombres = await fichiers.NombresAsync(FichiersDalle.Nom, montres.SelectMany(e => e.Dalles).Where(d => d.Etape == EtapesEtude.Fichiers).Select(d => d.Dalle.Id).ToList());

            return Results.Ok(new
            {
                items = montres.Select(e => new
                {
                    id = e.Projet.Id, code = e.Projet.Code, libelle = e.Projet.Libelle, ville = e.Projet.Ville, client = noms.GetValueOrDefault(e.Projet.ClientId, ""), bloque = e.Projet.Bloque,
                    groupe = RangementEtudes.Groupe(e.Situation(jour)), nbDalles = e.Dalles.Count, terminees = e.Terminees, depassements = e.Dalles.Count(d => d.Depassement), etude = EtudesProjetEndpoints.Affectation(e, actifs, jour),
                    dalles = e.Dalles.Select(d => new
                    {
                        id = d.Dalle.Id, reference = $"{e.Projet.Code}-{d.Dalle.Suffixe}", emplacement = d.Dalle.Emplacement, surface = d.Dalle.Surface,
                        etape = d.Etape, etapeLabel = EtapesEtude.Labels[d.Etape], crans = EtapesEtude.Crans(d.Etape), depassement = d.Depassement,
                        detail = d.Etape == EtapesEtude.Fichiers && nombres.GetValueOrDefault(d.Dalle.Id) == 0 ? "Aucun fichier déposé" : d.Detail,
                        lien = LiensProjet.Etude(e.Projet.Id, d.Etape, d.Dalle.Id),
                    }),
                }),
                groupes = ranges.Groupes, total = ranges.Groupes.Where(g => g.Code == RangementEtudes.Client).Sum(g => g.Nb) + ranges.Dates + aPlanifier.Count(e => Retient(e, RangementEtudes.APlanifier)),
                totalDates = ranges.Dates, page = ranges.Page, pageSize = TaillePage, aujourdhui = jour, voitTout = tout, peutAffecter = await EtudesProjetEndpoints.PeutAffecterAsync(habilitations, user), compteurs, ingenieurs,
            });
        }).WithTags("Étude").RequireAuthorization();
}
