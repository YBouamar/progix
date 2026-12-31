using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Projets.Endpoints;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets;

public class ProjetsModule : IModule
{
    public string Name => "Projets";

    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddMemoryCache().AddScoped<IRattachementProjet, Infrastructure.RattachementProjet>().AddScoped<ILienProjet, Infrastructure.LiensDesPiecesProjets>().AddScoped<ISyntheseProjets, Infrastructure.SyntheseProjets>().AddScoped<IContexteFichiers, FichiersProjet>().AddScoped<IContexteFichiers, FichiersDalle>().AddScoped<IContexteFichiers, FichiersPlans>().AddScoped<IProjetsDuPartenaire, Infrastructure.ProjetsDuPartenaire>().AddScoped<CircuitBct>().AddScoped<ICircuitBct>(sp => sp.GetRequiredService<CircuitBct>()).AddScoped<IContexteFichiers, FichiersRapportBct>().AddScoped<IContexteFichiers, FichiersRapportForcage>().AddScoped<AccesPlanning>().AddScoped<PassageExecution>().AddScoped<SuiviEtudes>().AddScoped<EtudesProjet>().AddScoped<IIngenieurEtude>(sp => sp.GetRequiredService<EtudesProjet>()).AddScoped<IDemandesPlanning, DemandesPlanning>().AddScoped<IContexteFichiers, FichiersDemande>().AddScoped<IContexteFichiers, FichiersPhotos>().AddScoped<IContexteFichiers, FichiersRapport>().AddScoped<IContexteFichiers, FichiersAdapt>().AddScoped<IUsagesCommercial, UsagesCommercialProjets>().AddScoped<ILecturePoutre, Infrastructure.LecturePoutre>().AddScoped<IProjetsStatut, ProjetsLookup>().AddScoped<IProjetsLookup, ProjetsLookup>().AddScoped<IProjetsConsultables, ProjetsConsultables>().AddScoped<IFichesChantier, FichesChantier>().AddDbContext<ProjetsDbContext>((sp, o) => o.AddInterceptors(sp.GetRequiredService<IntercepteurChangements>()).UseNpgsql(
            configuration.GetConnectionString("Postgres"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", ProjetsDbContext.Schema)));

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        ProjetsEndpoints.Map(app);
        PlanningEndpoints.Map(app);
        EtiquettesPlanningEndpoints.Map(app);
        AvisPlanningEndpoints.Map(app);
        ProjetPartenairesEndpoints.Map(app);
        RemarquesEndpoints.Map(app);
        AvisMessagesEndpoints.Map(app);
        RemarquesDallesEndpoints.Map(app);
        FichiersDallesEndpoints.Map(app);
        DallesEndpoints.Map(app);
        EquipeEndpoints.Map(app);
        SuiviEndpoints.Map(app);
        VersionsEndpoints.Map(app);
        TensionEndpoints.Map(app);
        InjectionEndpoints.Map(app);
        CommandeEndpoints.Map(app);
        CommandesEndpoints.Map(app);
        LogistiqueEndpoints.Map(app);
        TableauDeBordEndpoints.Map(app);
        RepartitionEndpoints.Map(app);
        AutoControleEndpoints.Map(app);
        PerformanceEndpoints.Map(app);
        RapportsEcrasementEndpoints.Map(app);
        TypesConstructionEndpoints.Map(app);
        EtudesEndpoints.Map(app);
        EtudesProjetEndpoints.Map(app);
        AvisEtudesEndpoints.Map(app);
        ExecutionEndpoints.Map(app);
        EnvoisBctEndpoints.Map(app);
        ControlePlansEndpoints.Map(app);
        ChantierEndpoints.Map(app);
        RegionsEndpoints.Map(app);
        ATraiterEndpoints.Map(app);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProjetsDbContext>();
        await db.Database.MigrateAsync(ct);
        await Infrastructure.RepriseCreateurs.ExecuterAsync(db, scope.ServiceProvider.GetRequiredService<IUtilisateursLookup>(), ct);
        // Commandes usine d'avant le modèle « un tendon par ligne » : converties une fois, avec leurs fiches de tension et d'injection.
        await Infrastructure.RepriseTendons.ExecuterAsync(db, ct);
        // Accessoires de commande proposés au premier démarrage, modifiables ensuite dans le Paramétrage.
        if (!await db.Accessoires.AnyAsync(ct))
        {
            db.Accessoires.AddRange(Domain.Accessoire.ParDefaut.Select((a, i) => new Domain.Accessoire { Libelle = a.Libelle, Unite = a.Unite, Ordre = i }));
            await db.SaveChangesAsync(ct);
        }
        else
        {
            // Les accessoires créés avant l'ajout de l'unité reçoivent leur unité par défaut.
            var sansUnite = await db.Accessoires.Where(a => a.Unite == null).ToListAsync(ct);
            foreach (var a in sansUnite)
                if (Domain.Accessoire.ParDefaut.FirstOrDefault(d => d.Libelle == a.Libelle) is { Unite: not null } d) a.Unite = d.Unite;
            await db.SaveChangesAsync(ct);
        }
        // Niveaux des dalles créés au premier démarrage (ceux proposés jusqu'ici, plus ceux déjà portés par une dalle), paramétrables ensuite.
        if (!await db.Niveaux.AnyAsync(ct))
        {
            var utilises = await db.Dalles.Select(d => d.Niveau).Distinct().ToListAsync(ct);
            var valeurs = Enumerable.Range(Domain.NiveauDalle.DefautMin, Domain.NiveauDalle.DefautMax - Domain.NiveauDalle.DefautMin + 1).Union(utilises).Order().ToList();
            var niveaux = valeurs.Select(v => new Domain.NiveauDalle { Valeur = v, Libelle = Domain.Dalle.NiveauParDefaut(v) }).ToList();
            // La mezzanine se place juste après le rez-de-chaussée ; sa valeur n'a jamais été utilisée.
            var apresRdc = niveaux.FindIndex(n => n.Valeur == 0) + 1;
            niveaux.Insert(apresRdc, new Domain.NiveauDalle { Valeur = valeurs.Max() + 1, Libelle = "Mezzanine" });
            for (var i = 0; i < niveaux.Count; i++) niveaux[i].Ordre = i;
            db.Niveaux.AddRange(niveaux);
            await db.SaveChangesAsync(ct);
        }
        Domain.NiveauxDalle.Charger(await db.Niveaux.AsNoTracking().ToListAsync(ct));
        // Types de construction créés au premier démarrage (ceux proposés jusqu'ici, plus ceux déjà portés par un projet), paramétrables ensuite.
        if (!await db.TypesConstruction.AnyAsync(ct))
        {
            var codes = Domain.TypeConstructionParam.ParDefaut.ToList();
            foreach (var c in await db.Projets.Select(p => p.TypeConstruction).Distinct().ToListAsync(ct))
                if (codes.All(x => x.Code != c)) codes.Add((c, c));
            db.TypesConstruction.AddRange(codes.Select((t, i) => new Domain.TypeConstructionParam { Code = t.Code, Libelle = t.Libelle, Ordre = i }));
            await db.SaveChangesAsync(ct);
        }
        Domain.TypesConstruction.Charger(await db.TypesConstruction.AsNoTracking().ToListAsync(ct));
    }
}
