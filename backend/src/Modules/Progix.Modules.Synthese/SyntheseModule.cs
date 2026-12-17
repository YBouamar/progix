using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Synthese.Application;
using Progix.Modules.Synthese.Endpoints;
using Progix.SharedKernel;

namespace Progix.Modules.Synthese;

/// <summary>
/// Synthèse (décidée le 2026-12-17) : consultation, impression et export des états de synthèse (clients et projets, facturation et règlements,
/// commercial, exécution), réservés au directeur, au chef de projet et au responsable administratif. Le module n'a aucune table : il lit les autres
/// modules par leurs contrats.
/// </summary>
public class SyntheseModule : IModule
{
    public string Name => "Synthèse";

    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddScoped<Sources>().AddScoped<Constructeur>();

    public void MapEndpoints(IEndpointRouteBuilder app) => SyntheseEndpoints.Map(app);

    public Task InitializeAsync(IServiceProvider services, CancellationToken ct) => Task.CompletedTask;
}
