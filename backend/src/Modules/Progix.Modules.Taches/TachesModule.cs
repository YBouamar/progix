using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Taches.Endpoints;
using Progix.Modules.Taches.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Taches;

/// <summary>Mes tâches (décidé le 2026-12-24) : ouvert à toutes les fonctions, sans module d'habilitation.</summary>
public class TachesModule : IModule
{
    public string Name => "Taches";

    // Pas d'IntercepteurChangements ici : il annonce chaque enregistrement à tous les écrans. Une tâche ne s'annonce qu'à ses personnes.
    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddDbContext<TachesDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("Postgres"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", TachesDbContext.Schema)));

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        TachesEndpoints.Map(app);
        AvisTachesEndpoints.Map(app);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TachesDbContext>().Database.MigrateAsync(ct);
    }
}
