using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Progix.Modules.Negoce.Application;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Endpoints;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce;

/// <summary>Ventes directes (poutrelles, hourdis, agglos...), achats et stock, avec les mêmes clients, projets et entités que la post-tension.</summary>
public class NegoceModule : IModule
{
    public string Name => "Négoce";

    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddScoped<IEntitesPieces, EntitesPiecesNegoce>().AddScoped<ICategoriesArticlesLookup, CategoriesArticlesLookup>().AddScoped<DroitsNegoce>().AddScoped<IFichesGroupe, FichesGroupeNegoce>().AddScoped<Numeros>().AddScoped<GestionStock>().AddScoped<CessionsGroupe>().AddScoped<IStockPostTension, StockPostTension>().AddScoped<ILotsProductionLookup, LotsProductionLookup>().AddScoped<ILivraisonLots, LivraisonLots>()
            .AddScoped<IVerificationDocuments, VerificationNegoce>().AddScoped<IEspecesClient, EspecesNegoce>()
            // Activité commerciale (lot 3) : ventes directes lues par contrats, avancement des affaires signalé après chaque pièce.
            .AddScoped<IChiffreAffairesClients, ChiffreAffairesNegoce>().AddScoped<ICreancesClients, CreancesNegoce>().AddScoped<ICarnetVentes, CarnetVentesNegoce>()
            .AddScoped<IPiecesAffaire, PiecesAffaireNegoce>().AddScoped<SuiviVentes>().AddScoped<SyntheseNegoce>().AddScoped<ISyntheseNegoce>(sp => sp.GetRequiredService<SyntheseNegoce>()).AddScoped<ISynthesePieces, SynthesePiecesNegoce>().AddScoped<ISyntheseDevis, SyntheseDevisNegoce>().AddScoped<INumerosVenteDirecte, NumerosVenteDirecte>()
            .AddScoped<IContexteFichiers, FichiersFactureFournisseur>().AddScoped<IContexteFichiers, FichiersPaiementFournisseur>().AddScoped<IContexteFichiers, FichiersPaiementClient>()
            .AddDbContext<NegoceDbContext>((sp, o) => o.AddInterceptors(sp.GetRequiredService<IntercepteurChangements>()).UseNpgsql(
                configuration.GetConnectionString("Postgres"),
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations", NegoceDbContext.Schema)));

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        CatalogueEndpoints.Map(app);
        GroupesEndpoints.Map(app);
        FournisseursEndpoints.Map(app);
        StockEndpoints.Map(app);
        ProductionEndpoints.Map(app);
        SignaturesEndpoints.Map(app);
        ImpressionsEndpoints.Map(app);
        AchatsEndpoints.Map(app);
        DevisEndpoints.Map(app);
        LivraisonsEndpoints.Map(app);
        FacturesEndpoints.Map(app);
        VentesProjetEndpoints.Map(app);
        TableauDeBordEndpoints.Map(app);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NegoceDbContext>();
        await db.Database.MigrateAsync(ct);
        await DonneesDeReference.InstallerAsync(db, ct);
        // Accessoires des commandes usine : chacun a son article au catalogue, pour pouvoir l'approvisionner avant le premier envoi.
        if (scope.ServiceProvider.GetService<IAccessoiresCommande>() is { } accessoires)
            await scope.ServiceProvider.GetRequiredService<IStockPostTension>().DeclarerAsync(await accessoires.AccessoiresAsync(ct), ct);
        // Fiches « société du groupe » (client chez les Partenaires, fournisseur ici) : le négoce démarre le dernier, tous les schémas sont alors à jour.
        if (scope.ServiceProvider.GetService<ISocietesGroupe>() is { } societes)
            foreach (var s in await societes.IdentitesAsync(ct))
                foreach (var fiches in scope.ServiceProvider.GetServices<IFichesGroupe>())
                    await fiches.SynchroniserAsync(s, ct);
    }
}

/// <summary>
/// Données de départ : unités et catégories usuelles, le toron T15,7 (stocké en tonnes, 1,18 kg le mètre), et la gaine et l'ancrage de chaque
/// système. Unités, catégories et toron sont posés une seule fois ; chaque article de post-tension est créé s'il n'a jamais existé.
/// </summary>
public static class DonneesDeReference
{
    public static readonly (string Libelle, string Symbole)[] Unites =
        [("Pièce", "u"), ("Mètre", "m"), ("Mètre carré", "m²"), ("Mètre cube", "m³"), ("Tonne", "t"), ("Kilogramme", "kg"), ("Sac", "sac"), ("Palette", "palette")];

    public static readonly string[] Categories = ["Poutrelles", "Hourdis", "Agglos", "Post-tension", "Divers"];

    public static async Task InstallerAsync(NegoceDbContext db, CancellationToken ct)
    {
        if (!await db.Unites.AnyAsync(ct))
        {
            db.Unites.AddRange(Unites.Select(u => new Unite { Libelle = u.Libelle, Symbole = u.Symbole }));
            await db.SaveChangesAsync(ct);
        }
        if (!await db.Categories.AnyAsync(ct))
        {
            db.Categories.AddRange(Categories.Select((l, i) => new CategorieArticle { Libelle = l, Ordre = i + 1 }));
            await db.SaveChangesAsync(ct);
        }
        if (!await db.Articles.AnyAsync(ct))
        {
            var categorie = await db.Categories.FirstAsync(c => c.Libelle == "Post-tension", ct);
            var tonne = await db.Unites.FirstAsync(u => u.Libelle == "Tonne", ct);
            db.Articles.Add(new Article { Code = "TOR-T15.7", Designation = "Toron T15,7", CategorieId = categorie.Id, UniteId = tonne.Id, Origine = OriginesArticle.Achete, KgParMetre = 1.18m });
            await db.SaveChangesAsync(ct);
        }
        await ArticlesPostTensionAsync(db, ct);
        // Types d'essais de départ, posés une seule fois : ils se modifient ensuite dans la configuration.
        if (!await db.TypesEssai.AnyAsync(ct))
        {
            var categories = await db.Categories.ToDictionaryAsync(c => c.Libelle, c => c.Id, ct);
            db.TypesEssai.AddRange(Essais.Depart.Select((t, i) => new TypeEssai
            {
                Nom = t.Nom, Unite = t.Unite, AgeJours = t.Age, Minimum = t.Min, Maximum = t.Max, Ordre = i + 1,
                CategorieIds = t.Categories.Where(categories.ContainsKey).Select(c => categories[c]).ToList(),
            }));
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>Articles consommés par les commandes usine : toron, gaine et ancrage de chaque système. Un article désactivé n'est pas recréé.</summary>
    public static async Task ArticlesPostTensionAsync(NegoceDbContext db, CancellationToken ct)
    {
        var existants = await db.Articles.Where(a => a.CodeLogistique != null).Select(a => a.CodeLogistique!).ToListAsync(ct);
        var toron = await db.Articles.FirstOrDefaultAsync(a => a.Code == "TOR-T15.7", ct);
        if (!existants.Contains(StockPostTension.Toron) && toron is { CodeLogistique: null })
        {
            toron.CodeLogistique = StockPostTension.Toron;
            existants.Add(StockPostTension.Toron);
        }
        var categorie = await db.Categories.FirstOrDefaultAsync(c => c.Libelle == "Post-tension", ct);
        var metre = await db.Unites.FirstOrDefaultAsync(u => u.Symbole == "m", ct);
        var piece = await db.Unites.FirstOrDefaultAsync(u => u.Symbole == "u", ct);
        if (categorie is null || metre is null || piece is null) { await db.SaveChangesAsync(ct); return; }
        var codes = await db.Articles.Select(a => a.Code).ToListAsync(ct);
        foreach (var t in SystemesAncrage.Torons)
            foreach (var (prefixe, nom, unite) in new[] { ("gaine", "Gaine", metre), ("ancrage", "Ancrage", piece) })
            {
                var codeLogistique = $"{prefixe}:{t}";
                var code = $"{nom[..3].ToUpperInvariant()}-S{t}";
                if (existants.Contains(codeLogistique) || codes.Contains(code)) continue;
                db.Articles.Add(new Article
                {
                    Code = code, Designation = $"{nom} S{t}", CategorieId = categorie.Id, UniteId = unite.Id, Origine = OriginesArticle.Achete, CodeLogistique = codeLogistique,
                });
            }
        await db.SaveChangesAsync(ct);
    }
}
