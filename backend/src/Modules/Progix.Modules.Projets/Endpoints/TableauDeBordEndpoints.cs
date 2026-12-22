using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

public static class TableauDeBordEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        // Vue d'ensemble des projets : répartition par statut, projets bloqués, validations attendues, stock bas.
        app.MapGet("/api/tableau-de-bord/projets", async (ProjetsDbContext db, ClaimsPrincipal user, string? entite, string? activite) =>
        {
            var projets = await db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime && (string.IsNullOrEmpty(entite) || p.Entite == entite) && (string.IsNullOrEmpty(activite) || p.Activite == activite)).ToListAsync();
            var ids = projets.Select(p => p.Id).ToList();

            // Étapes à double validation dont une validation manque : la commande usine une fois saisie, la mise en tension et l'injection avant saisie.
            var etapes = new[] { Etapes.CommandeUsine, Etapes.MiseEnTension, Etapes.Injection };
            var faites = etapes.Select(e => e - 1).ToList();
            var dalles = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId) && faites.Contains(d.EtapesFaites)).Select(d => new { d.Id, d.ProjetId, d.EtapesFaites }).ToListAsync();
            var dalleIds = dalles.Select(d => d.Id).ToList();
            var lignes = await db.Etapes.AsNoTracking().Where(e => dalleIds.Contains(e.DalleId) && etapes.Contains(e.Numero)).ToListAsync();
            var bloques = projets.Where(p => p.Bloque).Select(p => p.Id).ToHashSet();
            var validations = dalles.Count(d =>
            {
                if (bloques.Contains(d.ProjetId)) return false;
                var numero = d.EtapesFaites + 1;
                var e = lignes.FirstOrDefault(x => x.DalleId == d.Id && x.Numero == numero);
                if (e?.Validee == true) return false;
                return numero != Etapes.CommandeUsine || e?.FaitLe != null;
            });

            // Avancement des dalles : combien en sont à chaque étape (celle qui reste à faire) et combien sont réalisées.
            var avancement = await db.Dalles.AsNoTracking().Where(d => ids.Contains(d.ProjetId)).GroupBy(d => d.EtapesFaites).Select(g => new { faites = g.Key, nb = g.Count() }).ToListAsync();
            var realisees = avancement.Where(a => a.faites >= Etapes.Total).Sum(a => a.nb);

            return Results.Ok(new
            {
                dalles = new
                {
                    total = avancement.Sum(a => a.nb), realisees, enCours = avancement.Sum(a => a.nb) - realisees,
                    parEtape = Enumerable.Range(1, Etapes.Total).Select(n => new { numero = n, label = Etapes.Get(n).Label, nb = avancement.Where(a => a.faites == n - 1).Sum(a => a.nb) }),
                },
                total = projets.Count,
                statuts = StatutsProjet.Labels.Select(s => new { code = s.Key, label = s.Value, nb = projets.Count(p => p.Statut == s.Key) }),
                bloques = projets.Where(p => p.Bloque).OrderByDescending(p => p.BlocageLe).Select(p => new { id = p.Id, code = p.Code, libelle = p.Libelle, motif = p.BlocageMotif, par = p.BlocagePar, le = p.BlocageLe }),
                validationsEnAttente = validations,
            });
        }).WithTags("Tableau de bord").RequireAuthorization().Exige(Droits.TableauDirection);

        // Tableau de bord personnel, sans aucun montant : les projets et les dalles de la personne connectée, selon son rôle.
        app.MapGet("/api/tableau-de-bord/mes-projets", async (ProjetsDbContext db, IPartenairesLookup partenaires, IDevisLookup devis, IPortefeuilleCommercial portefeuille, ClaimsPrincipal user) =>
        {
            var moi = user.UserId();
            var actifs = db.Projets.AsNoTracking().DeLaSociete(user).Where(p => !p.Supprime);
            List<Projet> projets;
            HashSet<Guid>? mesDalles = null;
            // Rôles de l'ingénieur sur chacun de ses projets (devis, pré-exécution et exécution), affichés sur son tableau de bord.
            Dictionary<Guid, List<string>>? mesRoles = null;
            string perimetre;
            // Une fonction limitée à ses affectations voit ses projets ; les autres supervisent l'ensemble.
            var limite = user.SeulementAffectations();
            if (limite && user.AQualite(Droits.QualiteCommercial))
            {
                // Projets qui le concernent (décidé le 2026-12-14) : dont il est le commercial (projet ou devis), ou dont le client est dans son portefeuille.
                var ids = (await PerimetreCommercial.ProjetsAsync(db, devis, portefeuille, moi)).ToList();
                projets = await actifs.Where(p => ids.Contains(p.Id)).ToListAsync();
                perimetre = "Projets dont vous êtes le commercial ou dont le client est dans votre portefeuille";
            }
            else if (limite && user.AQualite(Droits.QualiteChefRegion))
            {
                var ids = await PerimetreChantier.Projets(db, moi).Distinct().ToListAsync();
                projets = await actifs.Where(p => ids.Contains(p.Id)).ToListAsync();
                perimetre = "Projets des chefs de chantier de votre région";
            }
            else if (limite && (user.AQualite(Droits.QualiteIngenieur) || user.AQualite(Droits.QualiteChefChantier)))
            {
                // Un ingénieur suit les projets où il tient l'un des deux rôles (devis, pré-exécution et exécution).
                var fonctions = user.AQualite(Droits.QualiteIngenieur) ? Fonctions.Ingenieurs : [Fonctions.ChefChantier];
                var miennes = await db.Affectations.AsNoTracking().Where(a => a.UserId == moi && fonctions.Contains(a.Fonction) && a.Fin == null)
                    .Select(a => new { a.ProjetId, a.Fonction }).ToListAsync();
                var ids = miennes.Select(a => a.ProjetId).Distinct().ToList();
                projets = await actifs.Where(p => ids.Contains(p.Id)).ToListAsync();
                if (user.AQualite(Droits.QualiteIngenieur))
                    mesRoles = miennes.GroupBy(a => a.ProjetId).ToDictionary(g => g.Key,
                        g => Fonctions.Ingenieurs.Where(f => g.Any(a => a.Fonction == f)).Select(f => f == Fonctions.IngenieurDevis ? "Devis" : "Exécution").ToList());
                perimetre = "Projets auxquels vous êtes affecté";
            }
            else if (limite && user.AQualite(Droits.QualiteDessinateur))
            {
                var miennes = await db.Dalles.AsNoTracking().Where(d => d.DessinateurId == moi).Select(d => new { d.Id, d.ProjetId }).ToListAsync();
                mesDalles = miennes.Select(d => d.Id).ToHashSet();
                var ids = miennes.Select(d => d.ProjetId).Distinct().ToList();
                projets = await actifs.Where(p => ids.Contains(p.Id)).ToListAsync();
                perimetre = "Dalles dont vous êtes le dessinateur";
            }
            else
            {
                // Chefs et responsables supervisent l'ensemble des projets.
                projets = await actifs.ToListAsync();
                perimetre = "Tous les projets";
            }

            var pids = projets.Select(p => p.Id).ToList();
            var dalles = await db.Dalles.AsNoTracking().Where(d => pids.Contains(d.ProjetId)).OrderBy(d => d.Numero).ToListAsync();
            if (mesDalles is not null) dalles = dalles.Where(d => mesDalles.Contains(d.Id)).ToList();
            var parId = projets.ToDictionary(p => p.Id);
            // Projets d'une autre activité : leurs zones avancent dans les étapes de l'activité, pas dans les 11 étapes de la post-tension.
            var codes = projets.Where(p => p.Activite != Activites.PostTension).Select(p => p.Activite).Distinct().ToList();
            var activites = codes.Count == 0 ? [] : (await db.Activites.AsNoTracking().Include(a => a.Etapes).Where(a => codes.Contains(a.Code)).ToListAsync()).ToDictionary(a => a.Code);
            var idsZones = dalles.Where(d => activites.ContainsKey(parId[d.ProjetId].Activite)).Select(d => d.Id).ToList();
            var faitesZones = (await db.EtapesZone.AsNoTracking().Where(z => idsZones.Contains(z.DalleId) && z.FaitLe != null).Select(z => new { z.DalleId, z.EtapeActiviteId }).ToListAsync())
                .ToLookup(z => z.DalleId, z => z.EtapeActiviteId);
            var enCharge = (await db.Affectations.AsNoTracking().Where(a => a.UserId == moi && a.Fin == null && a.Fonction == Fonctions.Ingenieur).Select(a => a.ProjetId).ToListAsync()).ToHashSet();
            bool Finie(Dalle d) => activites.TryGetValue(parId[d.ProjetId].Activite, out var a)
                ? SuiviActivite.Prochaine(a.Etapes, faitesZones[d.Id].ToHashSet()) is null : d.EtapesFaites >= Etapes.Total;
            var realisees = dalles.Where(Finie).Select(d => d.Id).ToHashSet();
            var enCours = dalles.Where(d => !realisees.Contains(d.Id)).ToList();
            var ids2 = enCours.Select(d => d.Id).ToList();
            var etapes = await db.Etapes.AsNoTracking().Where(e => ids2.Contains(e.DalleId)).ToListAsync();
            var auBct = (await db.EnvoisBct.AsNoTracking().Where(e => ids2.Contains(e.DalleId) && e.Reponse == null && e.AnnuleLe == null).Select(e => e.DalleId).ToListAsync()).ToHashSet();
            var noms = await partenaires.NomsAsync(projets.Select(p => p.ClientId));

            var lignes = enCours.Select(d =>
            {
                var p = parId[d.ProjetId];
                var emplacement = string.Join(" · ", new[] { d.Bloc, d.Immeuble, Dalle.NiveauLabel(d.Niveau) }.Where(x => !string.IsNullOrWhiteSpace(x)));
                if (activites.TryGetValue(p.Activite, out var activite))
                {
                    var actives = activite.Etapes.Where(x => x.Actif).OrderBy(x => x.Ordre).ToList();
                    var faites = faitesZones[d.Id].ToHashSet();
                    var prochaine = SuiviActivite.Prochaine(actives, faites)!;
                    var fonction = user.FindFirstValue(ClaimTypes.Role);
                    var realise = activite.Prestation ? SuiviActivite.PeutRealiserPrestation(fonction, false, enCharge.Contains(p.Id)) : SuiviActivite.PeutRealiser(prochaine, fonction, false);
                    var nbFaites = actives.Count(x => faites.Contains(x.Id));
                    return new
                    {
                        id = d.Id, projetId = p.Id, reference = $"{p.Code}-{d.Suffixe}", projet = p.Libelle, niveau = Dalle.NiveauLabel(d.Niveau), emplacement,
                        etape = actives.IndexOf(prochaine) + 1, etapeLabel = prochaine.Libelle, total = actives.Count,
                        lien = LiensProjet.Zone(p.Id, d.Id, SuiviActivite.DansChantier(activite.Prestation, actives, prochaine)), faites = nbFaites, verrou = p.Bloque ? "Projet bloqué" : null,
                        aFaire = !p.Bloque && realise && !user.Peut(Droits.EtapeDeverrouillage), activite = (string?)p.Activite,
                    };
                }
                var def = Etapes.Get(d.EtapesFaites + 1);
                var e = etapes.FirstOrDefault(x => x.DalleId == d.Id && x.Numero == def.Numero);
                // Ce qui empêche d'avancer : projet bloqué, validations attendues avant la saisie, ou étape saisie en attente de validation.
                string? verrou = p.Bloque ? "Projet bloqué" : null;
                if (verrou is null && def.DoubleValidation && e?.Validee != true)
                {
                    var manque = e?.ValidationTechniqueLe == null && e?.ValidationAdministrativeLe == null ? "validations technique et administrative attendues"
                        : e?.ValidationTechniqueLe == null ? "validation technique attendue"
                        : e?.ValidationAdministrativeLe == null ? "validation administrative attendue" : "validation du responsable des chantiers attendue";
                    if (def.ValidationAvant) verrou = $"Verrouillée : {manque}";
                    else if (e?.FaitLe != null) verrou = $"Saisie, {manque}";
                }
                return new
                {
                    id = d.Id, projetId = p.Id, reference = $"{p.Code}-{d.Suffixe}", projet = p.Libelle,
                    niveau = Dalle.NiveauLabel(d.Niveau), emplacement,
                    etape = def.Numero, etapeLabel = def.Label, total = Etapes.Total, lien = LiensProjet.Dalle(p.Id, d.Id, def.Numero), faites = d.EtapesFaites, verrou,
                    aFaire = verrou is null && (def.Numero == Etapes.ValidationBct ? NotificationsEtapes.BctAFaire(auBct.Contains(d.Id), f => user.Peut(f)) : user.Peut(Droits.Etape(def.Numero))) && !user.Peut(Droits.EtapeDeverrouillage), activite = (string?)null,
                };
            }).OrderByDescending(x => x.aFaire).ThenByDescending(x => x.faites).ToList();

            return Results.Ok(new
            {
                perimetre,
                nbProjets = projets.Count, nbDalles = dalles.Count, dallesRealisees = realisees.Count,
                dallesEnCours = enCours.Count, enRealisation = projets.Count(p => p.Statut == StatutsProjet.EnRealisation), actions = lignes.Count(l => l.aFaire),
                projets = projets.OrderByDescending(p => p.DateCreation).Select(p => new
                {
                    id = p.Id, code = p.Code, libelle = p.Libelle, client = noms.GetValueOrDefault(p.ClientId, ""), statut = p.Statut,
                    statutLabel = StatutsProjet.Labels.GetValueOrDefault(p.Statut, p.Statut), bloque = p.Bloque,
                    dalles = dalles.Count(d => d.ProjetId == p.Id), realisees = dalles.Count(d => d.ProjetId == p.Id && realisees.Contains(d.Id)),
                    roles = mesRoles?.GetValueOrDefault(p.Id),
                }),
                dalles = lignes.Take(60),
            });
        }).WithTags("Tableau de bord").RequireAuthorization();
    }
}
