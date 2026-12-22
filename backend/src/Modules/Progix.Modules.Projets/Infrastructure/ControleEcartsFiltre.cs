using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Après toute écriture réussie sur une dalle (surface, ancrages, exports ADAPT), le module Devis relève les écarts entre le devis validé
/// et la pré-exécution (décidé le 2026-12-17). Un échec du relevé ne bloque jamais l'écriture : il se refait à la prochaine lecture.
/// </summary>
internal static class ControleEcartsFiltre
{
    public static RouteGroupBuilder AvecControleEcarts(this RouteGroupBuilder g)
    {
        g.AddEndpointFilter(async (ctx, suite) =>
        {
            var resultat = await suite(ctx);
            var http = ctx.HttpContext;
            if (HttpMethods.IsGet(http.Request.Method) || http.GetRouteValue("id") is not string brut || !Guid.TryParse(brut, out var projetId)) return resultat;
            try
            {
                foreach (var c in http.RequestServices.GetServices<IControleEcarts>()) await c.SynchroniserAsync(projetId, http.RequestAborted);
            }
            catch (Exception ex)
            {
                http.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Ecarts").LogWarning(ex, "Relevé des écarts non fait pour le projet {Projet}", projetId);
            }
            return resultat;
        });
        return g;
    }
}
