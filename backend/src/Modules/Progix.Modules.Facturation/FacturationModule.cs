using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Facturation.Endpoints;
using Progix.Modules.Facturation.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation;

/// <summary>Livraisons, factures et encaissements.</summary>
public class FacturationModule : IModule
{
    public string Name => "Facturation";

    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddScoped<ILienProjet, Infrastructure.LiensDesPiecesFacturation>()
            .AddScoped<IEncoursProjet, Infrastructure.EncoursFacturation>().AddScoped<IContratsProjet, Infrastructure.ContratsProjet>().AddScoped<IBordereauxBct, Infrastructure.BordereauxBct>()
            // États de synthèse (2026-12-17) : lectures et impression dans la charte des documents.
            .AddScoped<IThemesEntites, Infrastructure.ThemesEntitesFacturation>().AddScoped<ISyntheseFacturation, Infrastructure.SyntheseFacturation>().AddScoped<IRenduPdfEtat, Infrastructure.RenduPdfEtatFacturation>()
            .AddScoped<IContexteFichiers, Infrastructure.FichiersContratSigne>().AddScoped<IContexteFichiers, Infrastructure.FichiersJustificatifPaiement>().AddScoped<IUsagesDalle, Infrastructure.UsagesDalleFacturation>().AddScoped<IUsagesProjet, Infrastructure.UsagesProjetFacturation>().AddScoped<IVerificationDocuments, Infrastructure.VerificationFacturation>().AddScoped<IReaffectationEntite, Infrastructure.NumerotationLivraisons>().AddScoped<IVerrouEntite, Infrastructure.VerrouEntiteFacturation>().AddScoped<IDeplacementDalle, Infrastructure.DeplacementDalleFacturation>().AddDbContext<FacturationDbContext>((sp, o) => o.AddInterceptors(sp.GetRequiredService<IntercepteurChangements>()).UseNpgsql(
            configuration.GetConnectionString("Postgres"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", FacturationDbContext.Schema)));

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        LivraisonsEndpoints.Map(app);
        FacturesEndpoints.Map(app);
        EncaissementsEndpoints.Map(app);
        PaiementsEndpoints.Map(app);
        StatistiquesPaiementsEndpoints.Map(app);
        AvoirsEndpoints.Map(app);
        TresorerieEndpoints.Map(app);
        DepensesDalleEndpoints.Map(app);
        EntitesEndpoints.Map(app);
        PdfEndpoints.Map(app);
        TableauDeBordEndpoints.Map(app);
        ContratsEndpoints.Map(app);
        CourriersEndpoints.Map(app);
        FichesEndpoints.Map(app);
        ClientSyntheseEndpoints.Map(app);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FacturationDbContext>();
        await db.Database.MigrateAsync(ct);
        Pdf.Polices.Installer();
        var codes = await db.Entites.Select(e => e.Code).ToListAsync(ct);
        db.Entites.AddRange(Domain.ParametresEntite.Defauts().Where(d => !codes.Contains(d.Code)));
        await db.SaveChangesAsync(ct);
        if (!await db.CategoriesDepense.AnyAsync(ct))
        {
            db.CategoriesDepense.AddRange(Domain.CategorieDepense.Defauts.Select((l, i) => new Domain.CategorieDepense { Libelle = l, Ordre = i }));
            await db.SaveChangesAsync(ct);
        }
        await Infrastructure.NumerotationLivraisons.ReprendreAsync(db, scope.ServiceProvider.GetRequiredService<IProjetsLookup>(), ct);
        await Infrastructure.NumerotationCourriers.ReprendreAsync(db, scope.ServiceProvider.GetRequiredService<IProjetsLookup>(), ct);
        await Infrastructure.Paiements.ReprendreAsync(db, scope.ServiceProvider.GetRequiredService<IProjetsLookup>(), scope.ServiceProvider.GetRequiredService<IDevisLookup>(), ct);
        await Infrastructure.ContratsProjet.ReprendreAsync(db, scope.ServiceProvider.GetRequiredService<IProjetsStatut>(), ct);
    }
}
