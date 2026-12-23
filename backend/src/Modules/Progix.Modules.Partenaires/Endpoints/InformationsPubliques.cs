using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Infrastructure;

namespace Progix.Modules.Partenaires.Endpoints;

/// <summary>
/// Les deux seuls points d'accès anonymes du lien de saisie (décidé le 2026-12-23) : « ouvrir » dit si le lien est valable, « envoyer » reçoit les
/// informations. Le jeton arrive dans le corps, jamais dans l'adresse. Toute session est ignorée, aucune n'est créée, et un lien inconnu, expiré,
/// annulé ou déjà utilisé reçoit exactement la même réponse ; un doublon, la même qu'un envoi ordinaire.
/// </summary>
public static class InformationsPubliques
{
    public const string Refus = "Ce lien n'est plus valable. Demandez-en un nouveau à la personne qui vous l'a envoyé.";

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/public/informations").WithTags("Informations client").AllowAnonymous().AddEndpointFilter(async (contexte, suite) =>
        {
            var http = contexte.HttpContext;
            var entetes = http.Response.Headers;
            entetes.CacheControl = "no-store";
            entetes.XContentTypeOptions = "nosniff";
            entetes["Referrer-Policy"] = "no-referrer";
            var services = http.RequestServices;
            if (!AccesPublic.MemeOrigine(http.Request.Headers, http.Request.Host.Value, ((IConfiguration)services.GetService(typeof(IConfiguration))!)["App:PublicUrl"]))
                return Message(StatusCodes.Status403Forbidden, "Cette demande ne vient pas de la page de saisie.");
            var visiteur = AccesPublic.AdresseVisiteur(http.Connection.RemoteIpAddress, http.Request.Headers["X-Forwarded-For"]);
            if (!((LimitePublique)services.GetService(typeof(LimitePublique))!).Admet(visiteur))
            {
                entetes.RetryAfter = ((int)LimitePublique.Fenetre.TotalSeconds).ToString();
                return Message(StatusCodes.Status429TooManyRequests, "Trop de demandes en peu de temps. Réessayez dans quelques minutes.");
            }
            // Même ouverte dans un navigateur connecté à PROGIX, la page n'agit au nom de personne.
            http.User = new ClaimsPrincipal(new ClaimsIdentity());
            http.Request.Headers.Remove("X-Progix-Fenetre");
            return await suite(contexte);
        });

        g.MapPost("/ouvrir", async (HttpContext http, ServiceInformations service) =>
        {
            var (o, refus) = await LireAsync<OuverturePublique>(http);
            if (o is null) return refus!;
            return await service.OuvrirAsync(o.Jeton, http.RequestAborted) is { } d ? Results.Ok(new { expireLe = d.ExpireLe }) : LienRefuse();
        });

        g.MapPost("/envoyer", async (HttpContext http, ServiceInformations service) =>
        {
            var (e, refus) = await LireAsync<EnvoiPublic>(http);
            if (e is null) return refus!;
            // Le contenu se contrôle avant le lien : ses erreurs ne disent rien de l'état du lien.
            var (infos, erreurs) = SaisiePublique.Controler(e.Informations ?? new());
            if (erreurs.Count > 0) return Results.ValidationProblem(erreurs);
            return await service.RecevoirAsync(e.Jeton, infos, http.RequestAborted) ? Results.Ok(new { recu = true }) : LienRefuse();
        });
    }

    private static IResult LienRefuse() => Message(StatusCodes.Status404NotFound, Refus);
    private static IResult Message(int code, string message) => Results.Json(new { message }, statusCode: code);

    /// <summary>Corps JSON lu dans la limite de taille, quelle que soit la longueur annoncée.</summary>
    private static async Task<(T? Valeur, IResult? Refus)> LireAsync<T>(HttpContext http) where T : class
    {
        if (!http.Request.HasJsonContentType()) return (null, Message(StatusCodes.Status415UnsupportedMediaType, "Format de demande non pris en charge."));
        if (http.Request.ContentLength > SaisiePublique.CorpsMax) return (null, TropGros());
        using var corps = new MemoryStream();
        var tampon = new byte[8192];
        for (int lu; (lu = await http.Request.Body.ReadAsync(tampon, http.RequestAborted)) > 0;)
        {
            if (corps.Length + lu > SaisiePublique.CorpsMax) return (null, TropGros());
            corps.Write(tampon, 0, lu);
        }
        return SaisiePublique.Lire<T>(corps.ToArray()) is { } v ? (v, null) : (null, Message(StatusCodes.Status400BadRequest, "Demande illisible."));

        static IResult TropGros() => Message(StatusCodes.Status413PayloadTooLarge, "Les informations envoyées sont trop longues.");
    }
}
