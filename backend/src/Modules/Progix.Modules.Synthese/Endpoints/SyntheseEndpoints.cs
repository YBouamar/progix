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
/// Tout est réservé à la politique <see cref="Policies.Synthese"/> (directeur, chef de projet, responsable administratif).
/// </summary>
public static class SyntheseEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/synthese").WithTags("Synthèse").RequireAuthorization(Policies.Synthese);

        // Catalogue du Centre d'infos : pour chaque état, les critères pris en compte (en rouge dans le panneau commun).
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

        // Listes des filtres : clients (des projets et des factures), projets, commerciaux des projets, sociétés.
        g.MapGet("/references", async (Sources src, CancellationToken ct) =>
        {
            var projets = await src.ProjetsAsync(null, ct);
            var factures = await src.FacturesAsync(null, ct);
            var noms = await src.NomsAsync(projets.Select(p => p.ClientId).Concat(factures.Select(f => f.ClientId)), ct);
            return Results.Ok(new
            {
                entites = Entites.Labels.Select(e => new { code = e.Key, libelle = e.Value }),
                clients = noms.Select(x => new { id = x.Key, nom = x.Value }).OrderBy(c => c.nom, StringComparer.CurrentCultureIgnoreCase),
                projets = projets.OrderBy(p => p.Code).Select(p => new { id = p.Id, code = p.Code, libelle = p.Libelle, entite = p.Entite, clientId = p.ClientId }),
                commerciaux = projets.Where(p => p.CommercialId is not null).GroupBy(p => p.CommercialId!.Value)
                    .Select(x => new { id = x.Key, nom = x.First().CommercialNom ?? "" }).OrderBy(c => c.nom),
                modes = new[] { ("virement", "Virement"), ("cheque", "Chèque"), ("especes", "Espèces"), ("effet", "Effet") }.Select(x => new { code = x.Item1, libelle = x.Item2 }),
                etatsReglement = CalculsListes.EtatsReglement.Select(x => new { code = x.Key, libelle = x.Value }),
            });
        });

        g.MapGet("/etats/{code}", async (string code, HttpRequest req, Constructeur c, CancellationToken ct) =>
            await Calculer(code, req, c, ct) is var (etat, refus) && etat is not null ? Results.Ok(etat) : refus!);

        g.MapGet("/etats/{code}/pdf", async (string code, HttpRequest req, Constructeur c, IRenduPdfEtat rendu, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (etat, refus) = await Calculer(code, req, c, ct);
            if (etat is null) return refus!;
            var pdf = await rendu.RendreAsync(Exports.VersPdf(etat, user.UserName()), ct);
            return Results.File(pdf, "application/pdf", $"{Exports.NomFichier(etat)}.pdf");
        });

        g.MapGet("/etats/{code}/excel", async (string code, HttpRequest req, Constructeur c, CancellationToken ct) =>
        {
            var (etat, refus) = await Calculer(code, req, c, ct);
            if (etat is null) return refus!;
            return Results.File(Exports.Excel(etat), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{Exports.NomFichier(etat)}.xlsx");
        });
    }

    private static async Task<(EtatSynthese? Etat, IResult? Refus)> Calculer(string code, HttpRequest req, Constructeur c, CancellationToken ct)
    {
        if (CatalogueEtats.Trouver(code) is not { } def) return (null, Results.NotFound(new { message = "État inconnu." }));
        try { return (await c.ConstruireAsync(def, Lire(req.Query), ct), null); }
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
            G(q["commercial"]), S(q["choix"]), S(q["tri"]), q["sens"] == "desc")
        {
            LivDu = D(q["livDu"]), LivAu = D(q["livAu"]),
            Mode = mode is "virement" or "cheque" or "especes" or "effet" ? mode : null,
            EtatReglement = etat is not null && CalculsListes.EtatsReglement.ContainsKey(etat) ? etat : null,
            Produit = S(q["produit"]), Solde = N(q["solde"]), Facture = S(q["facture"]), Tva = N(q["tva"]),
            Confirme = S(q["confirme"]) switch { "oui" => true, "non" => false, _ => null },
            Detail = B(q["detail"]), TriLivraison = B(q["triLiv"]), Groupage = B(q["groupage"]), GroupeProduit = B(q["parProduit"]), AvecSurface = B(q["surface"]),
        };
    }
}
