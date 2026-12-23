using Hangfire;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Endpoints;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial;

/// <summary>
/// Activité commerciale (intégration d'Accroch', décidée le 2026-12-13) : prospects, fiches commerciales, affaires, réclamations, crédit client,
/// objectifs, CA commercial, carnet et recouvrement, lus dans Devis, Facturation et Négoce par contrats. Fichier gelé après le lot 0 :
/// tous les services et fichiers de points d'accès y sont déjà branchés, les lots suivants remplissent leurs fichiers.
/// </summary>
public class CommercialModule : IModule
{
    public string Name => "Commercial";

    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services
            .AddScoped<Perimetre>().AddScoped<ServiceAvis>().AddScoped<Fiches>().AddScoped<NumerotationCommercial>()
            .AddScoped<Rattachement>().AddScoped(PiecesAffaires.Creer).AddScoped<ChiffreAffaires>().AddScoped<Carnet>().AddScoped<BalanceAgee>().AddScoped<RapportHebdo>()
            .AddScoped<EscaladeReclamations>().AddScoped<RecalculAffaires>().AddScoped<PhotoBalanceHebdo>()
            .AddScoped<IEntitesPieces, EntitesPiecesCommercial>().AddScoped<IReaffectationEntite, ReaffectationCommercial>()
            .AddScoped<IUsagesTypeConstruction, UsagesTypeConstructionCommercial>().AddScoped<IUsagesCommercial, UsagesCommercialCommercial>()
            .AddScoped<ISuiviAffaires, SuiviAffaires>().AddScoped<IPortefeuilleCommercial, PortefeuilleCommercial>()
            .AddScoped<IContexteFichiers, FichiersReclamation>().AddScoped<IContexteFichiers, FichiersFiche>().AddScoped<IContexteFichiers, FichiersDemandeDevis>()
            .AddScoped<IDemandesDevisLookup, DemandesDevisLookup>().AddScoped<RepriseDemandesPlanning>().AddScoped<AlerteDemandesDevis>().AddScoped<ServiceDemandesDevis>().AddScoped<ISyntheseCommercial, SyntheseCommercial>()
            .AddDbContext<CommercialDbContext>((sp, o) => o.AddInterceptors(sp.GetRequiredService<IntercepteurChangements>()).UseNpgsql(
                configuration.GetConnectionString("Postgres"),
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", CommercialDbContext.Schema)));

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        ATraiterEndpoints.Map(app);
        AvisEndpoints.Map(app);
        ProspectsEndpoints.Map(app);
        FichesEndpoints.Map(app);
        PrescripteursEndpoints.Map(app);
        AffairesEndpoints.Map(app);
        CreditEndpoints.Map(app);
        ValidationsEndpoints.Map(app);
        ReclamationsEndpoints.Map(app);
        ObjectifsEndpoints.Map(app);
        ChiffreAffairesEndpoints.Map(app);
        CarnetEndpoints.Map(app);
        RecouvrementEndpoints.Map(app);
        TableauDeBordEndpoints.Map(app);
        RapportEndpoints.Map(app);
        ParametresEndpoints.Map(app);
        DemandesDevisEndpoints.Map(app);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
        await db.Database.MigrateAsync(ct);
        await DonneesDeDepart.InstallerAsync(db, ct);
        // Demandes de devis en attente d'avant le planning (le module Projets, qui le tient, est déjà prêt).
        await scope.ServiceProvider.GetRequiredService<RepriseDemandesPlanning>().ExecuterAsync();
        // Tâches de fond du module, enregistrées ici pour ne pas retoucher Program.cs.
        if (scope.ServiceProvider.GetService<IRecurringJobManager>() is { } taches)
        {
            taches.AddOrUpdate<EscaladeReclamations>("commercial-escalade-reclamations", j => j.ExecuterAsync(), "*/15 * * * *");
            taches.AddOrUpdate<RecalculAffaires>("commercial-recalcul-affaires", j => j.ExecuterAsync(), Cron.Daily(2));
            taches.AddOrUpdate<PhotoBalanceHebdo>("commercial-photo-balance", j => j.ExecuterAsync(), Cron.Weekly(DayOfWeek.Monday, 5));
            taches.AddOrUpdate<AlerteDemandesDevis>("commercial-alerte-demandes-devis", j => j.ExecuterAsync(), Cron.Hourly());
            taches.AddOrUpdate<RepriseDemandesPlanning>("commercial-reprise-planning", j => j.ExecuterAsync(), Cron.Hourly(30));
        }
    }
}
