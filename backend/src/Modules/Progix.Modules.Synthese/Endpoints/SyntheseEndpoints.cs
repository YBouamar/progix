using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Progix.Modules.Synthese.Application;
using Progix.Modules.Synthese.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Synthese.Endpoints;

/// <summary>
/// Synthèse (décidée le 2026-12-17) : catalogue des états, listes des filtres, calcul d'un état, impression PDF et export Excel.
/// Tout est réservé au droit « synthese » (contrôle par chemin et par point d'accès). Un compte limité à une société ne voit que la sienne.
/// </summary>
public static class SyntheseEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/synthese").WithTags("Synthèse").RequireAuthorization().Exige(Droits.Synthese);

        // Catalogue du Centre d'infos (2026-12-20) : pour chaque état, les critères pris en compte (en rouge dans le panneau commun).
        g.MapGet("/etats", () => Results.Ok(new
        {
            criteres = Criteres.Tous, sansDonnee = Criteres.SansDonnee,
            remplaces = CatalogueEtats.Remplaces,
            themes = CatalogueEtats.Themes.Select(t => new
            {
                titre = t,
                etats = CatalogueEtats.Tous.Where(e => e.Theme == t).Select(e => new
                {
                    code = e.Code, titre = e.Titre, description = e.Description, criteres = e.Criteres, filtres = e.Filtres, requis = e.Requis,
                    paysage = e.Paysage, statistique = e.Statistique, periode = e.Periode,
                    choix = e.Choix is null ? null : new { libelle = e.Choix.Libelle, defaut = e.Choix.Defaut, options = e.Choix.Options.Select(o => new { code = o.Key, libelle = o.Value }) },
                }),
            }),
        }));

        // Listes des filtres : clients, projets (de la société imposée), commerciaux des projets, activités.
        g.MapGet("/references", async (Sources src, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var entite = user.FiltreEntite(null);
            var projets = await src.ProjetsAsync(entite, ct);
            var stock = await src.StockAsync(entite, ct);
            var desProjets = await src.NomsAsync(projets.Select(p => p.ClientId), ct);
            var clients = (await src.ClientsAsync(ct)).Items.Select(c => (Id: c.Id, Nom: c.Nom)).Concat(desProjets.Select(x => (Id: x.Key, Nom: x.Value)))
                .DistinctBy(c => c.Id).OrderBy(c => c.Nom, StringComparer.CurrentCultureIgnoreCase).Select(c => new { id = c.Id, nom = c.Nom }).ToList();
            return Results.Ok(new
            {
                entiteImposee = entite,
                clients,
                projets = projets.OrderBy(p => p.Code).Select(p => new { id = p.Id, code = p.Code, libelle = p.Libelle, entite = p.Entite, clientId = p.ClientId }),
                commerciaux = projets.Where(p => p.CommercialId is not null).GroupBy(p => p.CommercialId!.Value)
                    .Select(x => new { id = x.Key, nom = x.First().CommercialNom ?? "" }).OrderBy(c => c.nom),
                entites = Entites.Labels.Where(e => entite is null || e.Key == entite).Select(e => new { code = e.Key, libelle = e.Value }),
                modes = new[] { ("virement", "Virement"), ("cheque", "Chèque"), ("especes", "Espèces"), ("effet", "Effet") }.Select(x => new { code = x.Item1, libelle = x.Item2 }),
                etatsReglement = CalculsListes.EtatsReglement.Select(x => new { code = x.Key, libelle = x.Value }),
                familles = stock.Select(s => s.Categorie).Where(c => c.Length > 0).Distinct().Order(StringComparer.CurrentCultureIgnoreCase),
                // Mesures : le m² des dalles et des zones, les unités des devis à prix libre et celles des articles du négoce.
                mesures = new[] { "m²", "forfait", "ml", "u", "h" }.Concat(stock.Select(s => s.Unite)).Where(u => u.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase),
                activites = (await src.ActivitesAsync(ct)).Select(a => new { code = a.Code, libelle = a.Code == "post_tension" ? "Post-tension" : a.Libelle })
                    .Append(new { code = CatalogueEtats.VenteDirecte, libelle = "Ventes directes" }),
            });
        });

        g.MapGet("/etats/{code}", async (string code, HttpRequest req, Constructeur c, ClaimsPrincipal user, CancellationToken ct) =>
            await Calculer(code, req, c, user, ct) is var (etat, refus) && etat is not null ? Results.Ok(etat) : refus!);

        g.MapGet("/etats/{code}/pdf", async (string code, HttpRequest req, Constructeur c, IRenduPdfEtat rendu, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (etat, refus) = await Calculer(code, req, c, user, ct);
            if (etat is null) return refus!;
            var pdf = await rendu.RendreAsync(Exports.VersPdf(etat, user.UserName()), ct);
            return Results.File(pdf, "application/pdf", $"{Exports.NomFichier(etat)}.pdf");
        });

        g.MapGet("/etats/{code}/excel", async (string code, HttpRequest req, Constructeur c, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (etat, refus) = await Calculer(code, req, c, user, ct);
            if (etat is null) return refus!;
            return Results.File(Exports.Excel(etat), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{Exports.NomFichier(etat)}.xlsx");
        });
    }

    private static async Task<(EtatSynthese? Etat, IResult? Refus)> Calculer(string code, HttpRequest req, Constructeur c, ClaimsPrincipal user, CancellationToken ct)
    {
        if (CatalogueEtats.Trouver(code) is not { } def) return (null, Results.NotFound(new { message = "État inconnu." }));
        var f = Lire(req.Query);
        // Société imposée à un compte limité : elle l'emporte sur celle demandée (BUSINESS_RULES 1).
        f = f with { Entite = user.FiltreEntite(f.Entite), EntiteImposee = user.FiltreEntite(null) };
        try { return (await c.ConstruireAsync(def, f, ct), null); }
        catch (RefusEtat e) { return (null, Results.Conflict(new { message = e.Message })); }
    }

    /// <summary>Critères lus dans la requête ; une valeur illisible est ignorée.</summary>
    public static FiltresEtat Lire(IQueryCollection q)
    {
        static string? S(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        static DateOnly? D(string? v) => DateOnly.TryParse(v, out var d) ? d : null;
        static Guid? G(string? v) => Guid.TryParse(v, out var g) ? g : null;
        static decimal? N(string? v) => decimal.TryParse(v?.Replace(" ", "").Replace(',', '.'), System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
        static bool B(string? v) => v is "1" or "true" or "oui";
        var entite = S(q["entite"]);
        var mode = S(q["mode"]);
        var etat = S(q["etatRgl"]);
        return new FiltresEtat(D(q["du"]), D(q["au"]), entite is not null && Entites.Labels.ContainsKey(entite) ? entite : null, G(q["client"]), G(q["projet"]),
            S(q["activite"]), G(q["commercial"]), S(q["choix"]), S(q["tri"]), q["sens"] == "desc")
        {
            LivDu = D(q["livDu"]), LivAu = D(q["livAu"]),
            Mode = mode is "virement" or "cheque" or "especes" or "effet" ? mode : null,
            EtatReglement = etat is not null && CalculsListes.EtatsReglement.ContainsKey(etat) ? etat : null,
            Famille = S(q["famille"]), Produit = S(q["produit"]), Mesure = S(q["mesure"]), Solde = N(q["solde"]), Facture = S(q["facture"]), Tva = N(q["tva"]),
            Confirme = S(q["confirme"]) switch { "oui" => true, "non" => false, _ => null },
            Detail = B(q["detail"]), TriLivraison = B(q["triLiv"]), Groupage = B(q["groupage"]), GroupeProduit = B(q["parProduit"]), AvecSurface = B(q["surface"]),
        };
    }
}
