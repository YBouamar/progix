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

        g.MapGet("/", async (int? annee, string? entite, Guid? commercialId, [AsParameters] ChiffreAffairesEndpoints.Services s, RapportHebdo rapport,
            ClaimsPrincipal user) =>
        {
            var a = annee ?? Aujourdhui.Year;
            if (a is < 2000 or > 2100) return Conflit("Année invalide.");
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var maintenant = DateTime.UtcNow;

            // Commerciaux suivis et formules : une seule lecture avec le tableau de bord et le rapport (RapportHebdo.SuiviAsync).
            var lignes = ChiffreAffaires.Visibles(await s.Ca.LireAsync(new DateOnly(a, 1, 1), new DateOnly(a, 12, 31), e), user).ToList();
            var suivi = await rapport.SuiviAsync(a, e, lignes, user, maintenant);
            var limite = suivi.Limite;
            var stats = suivi.Commerciaux.Select(x => new
            {
                commercialId = x.CommercialId, nom = x.Nom, initiales = x.Initiales, objectif = x.Objectif, attendu = x.Attendu, realise = x.Realise,
                ecart = x.Ecart, realisation = x.Realisation, gagnees = x.Gagnees, ratees = x.Ratees, cloturees = x.Cloturees, conversion = x.Conversion,
                enCours = x.EnCours, prospectsConvertis = x.ProspectsConvertis, caMois = x.CaMois,
            }).ToList();

            var ids = suivi.Commerciaux.Select(x => x.CommercialId).ToList();
            var choisi = limite ? user.UserId() : commercialId is { } cid && ids.Contains(cid) ? cid : stats.FirstOrDefault()?.commercialId;
            object? detail = null;
            if (choisi is { } c && stats.FirstOrDefault(x => x.commercialId == c) is { } st)
            {
                var objectifs = await s.Db.Objectifs.AsNoTracking().Where(o => o.Annee == a && (e == null || o.Entite == e) && o.CommercialId == c).ToListAsync();
                var leurs = await s.Db.Affaires.AsNoTracking().Where(x => (e == null || x.Entite == e) && x.CommercialId == c)
                    .Select(x => new AffaireStat(x.CommercialId, x.Statut, x.CreatedAt, x.DebutEtude, x.DateOffre, x.DateCloture, x.MotifPerte)).ToListAsync();
                var libelles = await s.Db.Listes.AsNoTracking().Where(l => l.Type == TypesListe.MotifPerte).ToDictionaryAsync(l => l.Code, l => l.Libelle);
                detail = new
                {
                    st.commercialId, st.nom, st.objectif, objectifMensuel = Math.Round(st.objectif / 12, 2),
                    objectifs = objectifs.Select(o => new { entite = o.Entite, montant = o.Montant }),
                    mensuel = Statistiques.Mensuel(lignes.Where(l => l.CommercialId == c), a),
                    entonnoir = Statistiques.Entonnoir(leurs, a).Select(x => new { code = x.Code, libelle = x.Libelle, nombre = x.Nombre, taux = x.Taux, part = x.Part }),
                    motifs = Statistiques.Motifs(leurs, a).Select(m => new { motif = m.Motif, libelle = libelles.GetValueOrDefault(m.Motif, m.Motif), nombre = m.Nombre }),
                };
            }

            var total = lignes.Sum(l => l.Montant);
            var gagnees = stats.Sum(x => x.gagnees);
            var cloturees = stats.Sum(x => x.cloturees);
            return Results.Ok(new
            {
                annee = a, entite = e, arreteAu = Aujourdhui, prorata = Math.Round(suivi.Prorata, 4),
                peutModifier = !limite && user.Peut(Droits.ComObjectifs, Droits.Modification),
                commerciaux = stats,
                equipe = new
                {
                    objectif = suivi.Objectif, attendu = suivi.Attendu, realise = suivi.Realise, ecart = suivi.Realise - suivi.Attendu,
                    realisation = Statistiques.Realisation(suivi.Realise, suivi.Attendu),
                    gagnees, cloturees, conversion = Statistiques.Pourcentage(gagnees, cloturees), caMois = stats.Sum(x => x.caMois),
                },
                // CA de l'année hors des commerciaux suivis (autres personnes et « Non affecté ») : réalisé de l'équipe + hors équipe = total.
                horsEquipe = limite ? 0 : total - suivi.Realise,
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
