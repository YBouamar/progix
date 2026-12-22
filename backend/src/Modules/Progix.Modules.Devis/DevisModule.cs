using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Devis.Endpoints;
using Progix.Modules.Devis.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Devis;

public class DevisModule : IModule
{
    public string Name => "Devis";

    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddScoped<Infrastructure.ControleEcarts>().AddScoped<IControleEcarts>(sp => sp.GetRequiredService<Infrastructure.ControleEcarts>()).AddScoped<IEtatPreExecution, Infrastructure.EtatPreExecution>().AddScoped<IEntitesPieces, Infrastructure.EntitesPiecesDevis>().AddScoped<IDevisLookup, Infrastructure.DevisLookup>().AddScoped<IDevisCreation, Infrastructure.DevisCreation>().AddScoped<Infrastructure.SynchroIngenieurDevis>().AddScoped<ISynchroIngenieurDevis>(sp => sp.GetRequiredService<Infrastructure.SynchroIngenieurDevis>()).AddScoped<IPiecesAffaire, Infrastructure.PiecesAffaireDevis>().AddScoped<ISyntheseDevis, Infrastructure.SyntheseDevis>().AddScoped<Infrastructure.SuiviAffairesDevis>().AddScoped<IUsagesDalle, Infrastructure.UsagesDalleDevis>().AddScoped<IUsagesProjet, Infrastructure.UsagesProjetDevis>().AddScoped<IUsagesCommercial, Infrastructure.UsagesCommercialDevis>().AddScoped<IContexteFichiers, Infrastructure.FichiersDevis>().AddScoped<IContexteFichiers, Infrastructure.FichiersDevisSignes>().AddScoped<IContexteFichiers, Infrastructure.FichiersDevisTravail>().AddScoped<IContexteFichiers, Infrastructure.FichiersPreExecution>().AddScoped<Infrastructure.DevisDocuments>()
            .AddScoped<IDevisDocuments>(sp => sp.GetRequiredService<Infrastructure.DevisDocuments>()).AddScoped<IVerificationDocuments>(sp => sp.GetRequiredService<Infrastructure.DevisDocuments>()).AddScoped<IReaffectationEntite, Infrastructure.NumerotationDevis>().AddScoped<INumerotationDevis, Infrastructure.NumerotationDevisPartagee>().AddDbContext<DevisDbContext>((sp, o) => o.AddInterceptors(sp.GetRequiredService<IntercepteurChangements>()).UseNpgsql(
            configuration.GetConnectionString("Postgres"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", DevisDbContext.Schema)));

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        DevisEndpoints.Map(app);
        DevisEtatsEndpoints.Map(app);
        DevisImportEndpoints.Map(app);
        PreExecutionEndpoints.Map(app);
        ComparaisonEndpoints.Map(app);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DevisDbContext>();
        await db.Database.MigrateAsync(ct);
        await Infrastructure.NumerotationDevis.ReprendreAsync(db, scope.ServiceProvider.GetRequiredService<IProjetsLookup>(), ct);
        // Reprise : le commercial se choisit désormais sur le projet. Celui du devis le plus récent (non rejeté) devient celui du projet qui n'en a pas.
        var statut = scope.ServiceProvider.GetRequiredService<IProjetsStatut>();
        var commerciaux = await db.Devis.AsNoTracking().Where(d => d.CommercialId != null && d.Etat != Domain.EtatsDevis.Annule)
            .OrderByDescending(d => d.CreatedAt).Select(d => new { d.ProjetId, d.CommercialId, d.CommercialNom }).ToListAsync(ct);
        foreach (var c in commerciaux.DistinctBy(c => c.ProjetId))
            await statut.DefinirCommercialSiAbsentAsync(c.ProjetId, c.CommercialId!.Value, c.CommercialNom ?? "", ct);
        // Reprise (décidée le 2026-12-14) : l'ingénieur du devis le plus récent devient l'ingénieur du devis du projet qui n'en a jamais eu.
        // Idempotente : un projet qui a déjà eu un ingénieur du devis (même retiré depuis) n'est plus touché.
        var ingenieurs = await db.Devis.AsNoTracking().Where(d => d.IngenieurId != null)
            .Select(d => new Domain.IngenieurDuDevis.LigneReprise(d.ProjetId, d.IngenieurId!.Value, d.IngenieurNom ?? "", d.CreatedAt, d.Etat)).ToListAsync(ct);
        foreach (var r in Domain.IngenieurDuDevis.Reprendre(ingenieurs))
            await statut.DefinirIngenieurDevisSiAbsentAsync(r.ProjetId, r.UserId, r.Nom, r.Debut, ct);
    }
}
