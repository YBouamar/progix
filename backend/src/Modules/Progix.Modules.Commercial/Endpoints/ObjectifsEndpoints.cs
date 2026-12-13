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
/// Objectifs et statistiques par commercial (réalisation, conversion, entonnoir, motifs de perte) (/api/commercial/objectifs), lot 9a.
/// Objectif annuel de CA commercial HT par commercial et par société (décision D7) ; réalisé = CA attribué (<see cref="ChiffreAffaires"/>, D1 et D2) ;
/// formules d'Accroch' dans <see cref="Statistiques"/>.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// <list type="bullet">
/// <item>Lecture : droit « com_objectifs » ; le technico-commercial ne voit que ses chiffres (« Mes objectifs ») ; un compte limité, sa société.</item>
/// <item>Fixer les objectifs : « com_objectifs » en modification (directeur commercial), par société.</item>
/// </list>
/// </summary>
public static class ObjectifsEndpoints
{
    public record LigneObjectif(Guid CommercialId, decimal? Montant);
    public record SaisieObjectifs(int Annee, string? Entite, List<LigneObjectif>? Lignes);

    private static DateOnly Aujourdhui => DateOnly.FromDateTime(DateTime.UtcNow);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/objectifs").WithTags("Commercial : objectifs").RequireAuthorization().Exige(Droits.ComObjectifs);

        g.MapGet("/", async (int? annee, string? entite, Guid? commercialId, [AsParameters] ChiffreAffairesEndpoints.Services s, IUtilisateursLookup utilisateurs,
            ClaimsPrincipal user) =>
        {
            var a = annee ?? Aujourdhui.Year;
            if (a is < 2000 or > 2100) return Conflit("Année invalide.");
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var maintenant = DateTime.UtcNow;
            var limite = Perimetre.LimiteAuPortefeuille(user);
            var moi = user.UserId();

            var lignes = ChiffreAffaires.Visibles(await s.Ca.LireAsync(new DateOnly(a, 1, 1), new DateOnly(a, 12, 31), e), user).ToList();
            var objectifs = await s.Db.Objectifs.AsNoTracking().Where(o => o.Annee == a && (e == null || o.Entite == e)).ToListAsync();
            var equipe = await s.Db.Equipe.AsNoTracking().ToListAsync();
            var commerciaux = await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial);

            // Commerciaux suivis : l'équipe réglée dans les paramètres (présents dans les statistiques) ; tant qu'elle est vide, les personnes actives de
            // qualité commercial ; plus quiconque a un objectif cette année. Une personne limitée à l'autre société n'est pas suivie pour celle-ci.
            List<Guid> ids;
            if (limite) ids = [moi];
            else
            {
                var base_ = equipe.Count > 0 ? equipe.Where(m => m.DansStatistiques).Select(m => m.UserId) : commerciaux.Select(c => c.Id);
                ids = base_.Concat(objectifs.Select(o => o.CommercialId)).Distinct().ToList();
                if (e is not null)
                {
                    var imposees = await utilisateurs.EntitesImposeesAsync(ids);
                    ids = ids.Where(id => imposees.GetValueOrDefault(id) is not { } x || x == e || objectifs.Any(o => o.CommercialId == id)).ToList();
                }
            }
            string NomDe(Guid id) => equipe.FirstOrDefault(m => m.UserId == id)?.Nom ?? commerciaux.FirstOrDefault(c => c.Id == id)?.Nom
                ?? lignes.FirstOrDefault(l => l.CommercialId == id && !string.IsNullOrWhiteSpace(l.CommercialNom))?.CommercialNom
                ?? (id == moi ? user.UserName() : "Commercial");

            var affaires = await s.Db.Affaires.AsNoTracking().Where(x => (e == null || x.Entite == e) && ids.Contains(x.CommercialId))
                .Select(x => new AffaireStat(x.CommercialId, x.Statut, x.CreatedAt, x.DebutEtude, x.DateOffre, x.DateCloture, x.MotifPerte)).ToListAsync();
            // Prospects devenus clients dans l'année, comptés pour le titulaire de la fiche chez la société (règle d'Accroch').
            var debutAnnee = new DateTime(a, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var convertis = await s.Db.Fiches.AsNoTracking().Where(f => f.DevenuClientLe >= debutAnnee && f.DevenuClientLe < debutAnnee.AddYears(1))
                .Join(s.Db.Conditions.AsNoTracking().Where(c => c.CommercialId != null && (e == null || c.Entite == e)), f => f.Id, c => c.FicheId,
                    (f, c) => new { f.Id, Commercial = c.CommercialId!.Value })
                .Distinct().ToListAsync();

            var prorata = Statistiques.Prorata(a, maintenant);
            // CA du mois : le mois en cours pour l'année en cours, décembre pour une année passée.
            var moisCourant = a == maintenant.Year ? maintenant.Month : a < maintenant.Year ? 12 : 0;
            var stats = ids.Select(id =>
            {
                var objectif = objectifs.Where(o => o.CommercialId == id).Sum(o => o.Montant);
                var siens = lignes.Where(l => l.CommercialId == id).ToList();
                var realise = siens.Sum(l => l.Montant);
                var attendu = Statistiques.Attendu(objectif, prorata);
                var leurs = affaires.Where(x => x.CommercialId == id).ToList();
                var conversion = Statistiques.ConversionDe(leurs, a);
                var membre = equipe.FirstOrDefault(m => m.UserId == id);
                return new
                {
                    commercialId = id, nom = NomDe(id), initiales = membre?.Initiales, objectif, attendu, realise,
                    ecart = realise - attendu, realisation = Statistiques.Realisation(realise, attendu),
                    gagnees = conversion.Gagnees, ratees = conversion.Ratees, cloturees = conversion.Cloturees, conversion = conversion.Taux,
                    enCours = Statistiques.EnCours(leurs), prospectsConvertis = convertis.Count(c => c.Commercial == id),
                    caMois = siens.Where(l => l.Ligne.Date.Month == moisCourant).Sum(l => l.Montant),
                };
            }).OrderBy(x => x.nom).ToList();

            var choisi = limite ? moi : commercialId is { } cid && ids.Contains(cid) ? cid : stats.FirstOrDefault()?.commercialId;
            object? detail = null;
            if (choisi is { } c)
            {
                var st = stats.First(x => x.commercialId == c);
                var leurs = affaires.Where(x => x.CommercialId == c).ToList();
                var libelles = await s.Db.Listes.AsNoTracking().Where(l => l.Type == TypesListe.MotifPerte).ToDictionaryAsync(l => l.Code, l => l.Libelle);
                detail = new
                {
                    st.commercialId, st.nom, st.objectif, objectifMensuel = Math.Round(st.objectif / 12, 2),
                    objectifs = objectifs.Where(o => o.CommercialId == c).Select(o => new { entite = o.Entite, montant = o.Montant }),
                    mensuel = Statistiques.Mensuel(lignes.Where(l => l.CommercialId == c), a),
                    entonnoir = Statistiques.Entonnoir(leurs, a).Select(x => new { code = x.Code, libelle = x.Libelle, nombre = x.Nombre, taux = x.Taux, part = x.Part }),
                    motifs = Statistiques.Motifs(leurs, a).Select(m => new { motif = m.Motif, libelle = libelles.GetValueOrDefault(m.Motif, m.Motif), nombre = m.Nombre }),
                };
            }

            var total = lignes.Sum(l => l.Montant);
            var equipeTotal = new
            {
                objectif = stats.Sum(x => x.objectif), attendu = stats.Sum(x => x.attendu), realise = stats.Sum(x => x.realise),
                gagnees = stats.Sum(x => x.gagnees), cloturees = stats.Sum(x => x.cloturees), caMois = stats.Sum(x => x.caMois),
            };
            return Results.Ok(new
            {
                annee = a, entite = e, arreteAu = Aujourdhui, prorata = Math.Round(prorata, 4),
                peutModifier = !limite && user.Peut(Droits.ComObjectifs, Droits.Modification),
                commerciaux = stats,
                equipe = new
                {
                    equipeTotal.objectif, equipeTotal.attendu, equipeTotal.realise, ecart = equipeTotal.realise - equipeTotal.attendu,
                    realisation = Statistiques.Realisation(equipeTotal.realise, equipeTotal.attendu),
                    equipeTotal.gagnees, equipeTotal.cloturees, conversion = Statistiques.Pourcentage(equipeTotal.gagnees, equipeTotal.cloturees), equipeTotal.caMois,
                },
                // CA de l'année hors des commerciaux suivis (autres personnes et « Non affecté ») : réalisé de l'équipe + hors équipe = total.
                horsEquipe = limite ? 0 : total - equipeTotal.realise,
                nonAffecte = limite ? 0 : lignes.Where(l => l.CommercialId is null).Sum(l => l.Montant),
                total,
                detail,
            });
        });

        g.MapPut("/", async (SaisieObjectifs saisie, CommercialDbContext db, IUtilisateursLookup utilisateurs, ClaimsPrincipal user) =>
        {
            if (saisie.Annee is < 2000 or > 2100) return Conflit("Année invalide.");
            if (Net(saisie.Entite) is not { } e || !Entites.Labels.ContainsKey(e)) return Conflit("Choisissez la société des objectifs : un objectif se fixe par commercial et par société.");
            if (user.RefusPiece(e) is { } refus) return refus;
            var lignes = saisie.Lignes ?? [];
            if (lignes.Any(l => l.Montant < 0)) return Conflit("Un objectif ne peut pas être négatif.");
            if (lignes.GroupBy(l => l.CommercialId).Any(x => x.Count() > 1)) return Conflit("Un commercial ne figure qu'une fois.");
            var existants = await db.Objectifs.Where(o => o.Annee == saisie.Annee && o.Entite == e).ToListAsync();
            var commerciaux = (await utilisateurs.ParQualiteAsync(Droits.QualiteCommercial)).ToDictionary(c => c.Id, c => c.Nom);
            var imposees = await utilisateurs.EntitesImposeesAsync(lignes.Select(l => l.CommercialId));
            int enregistres = 0, retires = 0;
            foreach (var l in lignes)
            {
                var o = existants.FirstOrDefault(x => x.CommercialId == l.CommercialId);
                if (l.Montant is null or 0)
                {
                    if (o is not null) { db.Objectifs.Remove(o); retires++; }
                    continue;
                }
                if (o is null)
                {
                    // Un nouvel objectif va à une personne active de qualité commercial, qui peut tenir des clients de cette société.
                    if (!commerciaux.TryGetValue(l.CommercialId, out var nom)) return Conflit("Un objectif se fixe pour un commercial actif.");
                    if (imposees.GetValueOrDefault(l.CommercialId) is { } autre && autre != e)
                        return Conflit($"{nom} est limité à {RefusEntite.Libelle(autre)} : pas d'objectif chez {RefusEntite.Libelle(e)}.");
                    db.Objectifs.Add(new Objectif { CommercialId = l.CommercialId, Entite = e, Annee = saisie.Annee, Montant = l.Montant.Value });
                }
                else { o.Montant = l.Montant.Value; o.UpdatedAt = DateTime.UtcNow; }
                enregistres++;
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { message = "Objectifs enregistrés.", enregistres, retires });
        }).Exige(Droits.ComObjectifs, Droits.Modification).Exige(u => !Perimetre.LimiteAuPortefeuille(u), "Les objectifs sont fixés par la direction commerciale.");
    }
}
