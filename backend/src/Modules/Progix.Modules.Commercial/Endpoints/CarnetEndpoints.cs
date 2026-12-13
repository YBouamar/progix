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
/// Carnet de commandes et prévisions de livraison (/api/commercial/carnet), lot 10. Le commandé et le livré ne se saisissent plus (Accroch') :
/// ils sont lus sur les pièces liées aux affaires (<see cref="Carnet"/>, décision D16) ; seules se saisissent les livraisons prévues par mois.
/// Chaque point d'accès pose sa propre condition d'accès (« Exige ») : le contrôle par chemin de ControleDroits ne couvre pas /api/commercial.
/// <list type="bullet">
/// <item>Lecture : droit « com_carnet » ; le technico-commercial ne voit que ses affaires, la logistique et la direction toutes ; un compte
/// limité, sa société.</item>
/// <item>Prévisions : « com_carnet » en modification ; le technico-commercial seulement sur ses affaires (mêmes règles que
/// <c>/affaires/{id}/livraisons-prevues</c>, lot 6).</item>
/// </list>
/// </summary>
public static class CarnetEndpoints
{
    public record LignePrevision(Guid AffaireId, int Annee, int Mois, decimal? Montant);
    public record SaisieCarnet(List<LignePrevision>? Lignes);

    /// <summary>Services lus par le carnet.</summary>
    public record Services(CommercialDbContext Db, Perimetre Perimetre, PiecesAffaires Pieces, IPartenairesLookup Partenaires,
        IEnumerable<IChiffreAffairesClients> Sources, IProjetsLookup Projets, ICarnetVentes Ventes)
    {
        public Carnet Carnet => new(Db, Pieces, Partenaires);
        public ChiffreAffaires Ca => new(Db, Sources, Projets, Ventes);
    }

    private static DateOnly Aujourdhui => DateOnly.FromDateTime(DateTime.UtcNow);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/commercial/carnet").WithTags("Commercial : carnet de commandes").RequireAuthorization().Exige(Droits.ComCarnet);

        // ---------- Carnet : affaires accrochées pas encore entièrement livrées, prévisions sur six mois, visibilité

        g.MapGet("/", async (string? entite, Guid? commercialId, [AsParameters] Services s, ClaimsPrincipal user) =>
        {
            if (ChiffreAffairesEndpoints.Societe(user, entite, out var e) is { } refus) return refus;
            var limite = Perimetre.LimiteAuPortefeuille(user);
            var aujourdhui = Aujourdhui;

            var q = AffairesEndpoints.AffairesDuCarnet(s.Db, s.Perimetre, user).AsNoTracking().Where(a => a.Statut == StatutsAffaire.Accrochee);
            if (e is not null) q = q.Where(a => a.Entite == e);
            var affairesPerimetre = await q.OrderBy(a => a.CommercialNom).ThenBy(a => a.DateAccroche).ThenBy(a => a.Code).ToListAsync();
            var affaires = !limite && commercialId is { } cid ? affairesPerimetre.Where(a => a.CommercialId == cid).ToList() : affairesPerimetre;

            var lignes = await s.Carnet.LireAsync(affaires);
            var grille = Carnet.Grille(aujourdhui);
            var ids = lignes.Select(l => l.Affaire.Id).ToList();
            var prevues = await s.Db.LivraisonsPrevues.AsNoTracking().Where(p => ids.Contains(p.AffaireId)).ToListAsync();
            var equipe = await s.Db.Equipe.AsNoTracking().ToDictionaryAsync(m => m.UserId);
            var ficheIds = lignes.Select(l => l.Affaire.FicheId).Distinct().ToList();
            var fiches = await s.Db.Fiches.AsNoTracking().Where(f => ficheIds.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.RaisonSociale);
            var noms = await s.Partenaires.NomsAsync(lignes.Select(l => l.PartenaireId).OfType<Guid>().Distinct());

            var rendu = lignes.Select(l =>
            {
                var a = l.Affaire;
                var (parMois, apres, nonPlanifie) = Carnet.Prevoir(l.Valeur.Reste, prevues.Where(p => p.AffaireId == a.Id), grille);
                var membre = equipe.GetValueOrDefault(a.CommercialId);
                return new
                {
                    affaireId = a.Id, code = a.Code, projet = a.Projet, entite = a.Entite, ficheId = a.FicheId, partenaireId = l.PartenaireId,
                    client = l.PartenaireId is { } p ? noms.GetValueOrDefault(p) ?? fiches.GetValueOrDefault(a.FicheId) ?? "" : fiches.GetValueOrDefault(a.FicheId) ?? "",
                    commercialId = a.CommercialId, commercialNom = membre?.Nom ?? a.CommercialNom, initiales = membre?.Initiales,
                    dateAccroche = a.DateAccroche, origine = l.Valeur.Origine, estimeARelier = l.Valeur.Origine == OriginesCarnet.Estime,
                    commande = l.Valeur.Commande, livre = l.Valeur.Livre, reste = l.Valeur.Reste,
                    previsions = parMois, prevuApres = apres, nonPlanifie,
                    peutModifier = AffairesEndpoints.PeutPrevoir(user, a),
                };
            }).ToList();

            // Visibilité : reste à livrer ÷ CA commercial HT moyen des trois derniers mois complets, même lecture et même attribution que le lot 9a.
            var (du, au) = Carnet.TroisDerniersMois(aujourdhui);
            var ca = ChiffreAffaires.Visibles(await s.Ca.LireAsync(du, au, e), user);
            if (!limite && commercialId is { } c2) ca = ca.Where(l => l.CommercialId == c2);
            var caTroisMois = ca.Sum(l => l.Montant);
            var reste = rendu.Sum(x => x.reste);

            return Results.Ok(new
            {
                arreteAu = aujourdhui, entite = e, commercialId = limite ? user.UserId() : commercialId,
                mois = grille.Select(m => new { annee = m.Annee, mois = m.Mois }),
                lignes = rendu,
                totaux = new
                {
                    affaires = rendu.Count, commande = rendu.Sum(x => x.commande), livre = rendu.Sum(x => x.livre), reste,
                    previsions = Enumerable.Range(0, grille.Count).Select(i => rendu.Sum(x => x.previsions[i])),
                    prevuApres = rendu.Sum(x => x.prevuApres), nonPlanifie = rendu.Sum(x => x.nonPlanifie),
                    estimeARelier = new { nombre = rendu.Count(x => x.estimeARelier), montant = rendu.Where(x => x.estimeARelier).Sum(x => x.reste) },
                },
                caTroisMois = new { du, au, montant = caTroisMois, moyenMensuel = Math.Round(caTroisMois / 3, 2) },
                visibilite = Carnet.Visibilite(reste, caTroisMois),
                // Commerciaux du filtre : ceux des affaires accrochées du périmètre (la direction filtre, le technico-commercial ne voit que lui).
                commerciaux = limite ? new List<object>() : affairesPerimetre.GroupBy(a => a.CommercialId)
                    .Select(x => new { id = x.Key, nom = equipe.GetValueOrDefault(x.Key)?.Nom ?? x.First().CommercialNom })
                    .OrderBy(x => x.nom).Cast<object>().ToList(),
                peutModifier = user.Peut(Droits.ComCarnet, Droits.Modification),
            });
        });

        // ---------- Prévisions de livraison de plusieurs affaires (grille du carnet), tout ou rien

        g.MapPut("/previsions", async (SaisieCarnet saisie, CommercialDbContext db, Perimetre perimetre, ClaimsPrincipal user) =>
        {
            var lignes = saisie.Lignes ?? [];
            if (lignes.Count == 0) return Conflit("Aucune prévision à enregistrer.");
            if (lignes.Count > 2000) return Conflit("Trop de prévisions en une fois (2000 au plus).");
            if (lignes.FirstOrDefault(l => l.Mois is < 1 or > 12 || l.Annee is < 2000 or > 2100) is { } invalide)
                return Conflit($"Mois invalide : {invalide.Mois:00}/{invalide.Annee}.");
            if (lignes.Any(l => l.Montant is < 0)) return Conflit("Une prévision de livraison ne peut pas être négative.");
            if (lignes.GroupBy(l => (l.AffaireId, l.Annee, l.Mois)).Any(x => x.Count() > 1)) return Conflit("Un même mois est saisi deux fois pour une affaire.");

            var ids = lignes.Select(l => l.AffaireId).Distinct().ToList();
            var affaires = await AffairesEndpoints.AffairesDuCarnet(db, perimetre, user).Where(a => ids.Contains(a.Id)).ToListAsync();
            if (affaires.Count != ids.Count) return Results.NotFound(new { message = "Une des affaires est introuvable." });
            if (affaires.FirstOrDefault(a => !AffairesEndpoints.PeutPrevoir(user, a)) is { } interdite)
                return RefusEntite.Refuser($"Vous ne pouvez pas modifier les prévisions de livraison de l'affaire {interdite.Code}.");
            if (affaires.FirstOrDefault(a => !StatutsAffaire.Gagnes.Contains(a.Statut)) is { } ouverte)
                return Conflit($"Les livraisons se prévoient pour une affaire accrochée : {ouverte.Code} ne l'est pas.");

            var existantes = await db.LivraisonsPrevues.Where(p => ids.Contains(p.AffaireId)).ToListAsync();
            int enregistrees = 0, retirees = 0;
            foreach (var l in lignes)
            {
                var e = existantes.FirstOrDefault(x => x.AffaireId == l.AffaireId && x.Annee == l.Annee && x.Mois == l.Mois);
                if (l.Montant is not > 0)
                {
                    if (e is not null) { db.LivraisonsPrevues.Remove(e); retirees++; }
                    continue;
                }
                var montant = Math.Round(l.Montant.Value, 2);
                if (e is null) db.LivraisonsPrevues.Add(new LivraisonPrevue { AffaireId = l.AffaireId, Annee = l.Annee, Mois = l.Mois, Montant = montant });
                else { e.Montant = montant; e.UpdatedAt = DateTime.UtcNow; }
                enregistrees++;
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { enregistrees, retirees });
        }).Exige(Droits.ComCarnet, Droits.Modification);
    }
}
