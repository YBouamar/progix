using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Messagerie.Endpoints;
using Progix.Modules.Messagerie.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Messagerie;

/// <summary>Messagerie entre utilisateurs (décidée le 2026-12-24) : ouverte à toutes les fonctions, sans module d'habilitation.</summary>
public class MessagerieModule : IModule
{
    public string Name => "Messagerie";

    // Pas d'IntercepteurChangements ici : il annonce chaque enregistrement à tous les écrans. Un message ne s'annonce qu'aux participants.
    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddScoped<IContexteFichiers, FichiersMessagerie>().AddDbContext<MessagerieDbContext>(o => o.UseNpgsql(
            configuration.GetConnectionString("Postgres"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", MessagerieDbContext.Schema)));

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        ConversationsEndpoints.Map(app);
        AvisMessagerieEndpoints.Map(app);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<MessagerieDbContext>().Database.MigrateAsync(ct);
    }
}
