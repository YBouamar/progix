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
        services.AddScoped<IEntitesPieces, Infrastructure.EntitesPiecesProjets>().AddScoped<ISyntheseProjets, Infrastructure.SyntheseProjets>().AddScoped<IAccessoiresCommande, Infrastructure.AccessoiresCommande>().AddMemoryCache().AddScoped<IContexteFichiers, FichiersProjet>().AddScoped<IContexteFichiers, FichiersDalle>().AddScoped<IContexteFichiers, FichiersEtapeZone>().AddScoped<IContexteFichiers, FichiersEtude>().AddScoped<IContexteFichiers, FichiersPlans>().AddScoped<CircuitBct>().AddScoped<ICircuitBct>(sp => sp.GetRequiredService<CircuitBct>()).AddScoped<IContexteFichiers, FichiersRapportBct>().AddScoped<AccesPlanning>().AddScoped<IDemandesPlanning, DemandesPlanning>().AddScoped<IPlanningDemandesDevis, PlanningDemandesDevis>().AddScoped<IContexteFichiers, FichiersDemande>().AddScoped<IContexteFichiers, FichiersPhotos>().AddScoped<IContexteFichiers, FichiersRapport>().AddScoped<IContexteFichiers, FichiersAdapt>().AddScoped<IUsagesTypeConstruction, UsagesTypeConstructionProjets>().AddScoped<IUsagesCommercial, UsagesCommercialProjets>().AddScoped<IProjetsStatut, ProjetsLookup>().AddScoped<IProjetsCreation, ProjetsCreation>().AddScoped<IProjetsLookup, ProjetsLookup>().AddScoped<IProjetsConsultables, ProjetsConsultables>().AddScoped<ILotsRattaches, LotsRattaches>().AddScoped<ISuiviZones, SuiviZones>().AddScoped<IFichesChantier, FichesChantier>().AddDbContext<ProjetsDbContext>((sp, o) => o.AddInterceptors(sp.GetRequiredService<IntercepteurChangements>()).UseNpgsql(
            configuration.GetConnectionString("Postgres"),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", ProjetsDbContext.Schema)));

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        ProjetsEndpoints.Map(app);
        PlanningEndpoints.Map(app);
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
        ActivitesEndpoints.Map(app);
        SuiviActiviteEndpoints.Map(app);
        OrdresFabricationEndpoints.Map(app);
        FabricationEndpoints.Map(app);
        ChantierZonesEndpoints.Map(app);
        InterventionsEndpoints.Map(app);
        ChargeEndpoints.Map(app);
        EtudesEndpoints.Map(app);
        ExecutionEndpoints.Map(app);
        EnvoisBctEndpoints.Map(app);
        ControlePlansEndpoints.Map(app);
        ChantierEndpoints.Map(app);
        RegionsEndpoints.Map(app);
        FondPlanEndpoints.Map(app);
        ATraiterEndpoints.Map(app);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProjetsDbContext>();
        await db.Database.MigrateAsync(ct);
        // Commandes usine d'avant le modèle « un tendon par ligne » : converties une fois, avec leurs fiches de tension et d'injection.
        await Infrastructure.RepriseTendons.ExecuterAsync(db, ct);
        // Activités et étapes de départ (lot 4 BECOMAR), posées une seule fois, réglables ensuite dans « Activités et étapes ».
        if (!await db.Activites.AnyAsync(a => a.Code == Domain.Activites.PostTension, ct))
        {
            var fonctions = scope.ServiceProvider.GetService<IUtilisateursLookup>() is { } u ? (await u.FonctionsAsync(ct)).Select(f => f.Code).ToHashSet() : null;
            // Les activités de service (lot 5), ajoutées par la migration ActivitesServices, passent après celles-ci.
            db.Activites.AddRange(Domain.Activites.Depart.Select((a, i) => new Domain.Activite
            {
                Code = a.Code, Libelle = a.Libelle, Ordre = i,
                Etapes = a.Code == Domain.Activites.PostTension ? [] : Domain.Activites.EtapesDepart.Select((e, j) => new Domain.EtapeActivite
                {
                    Ordre = j, Libelle = e.Libelle, Nature = e.Nature, DocumentExige = e.Document,
                    Fonctions = e.Fonctions.Where(f => fonctions is null || fonctions.Contains(f)).ToList(),
                }).ToList(),
            }));
            await db.SaveChangesAsync(ct);
            // Base neuve : les activités de service posées par la migration passent après celles-ci.
            var prestations = await db.Activites.Where(x => x.Prestation).OrderBy(x => x.Ordre).ToListAsync(ct);
            for (var k = 0; k < prestations.Count; k++) prestations[k].Ordre = Domain.Activites.Depart.Length + k;
            await db.SaveChangesAsync(ct);
        }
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
