using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Infrastructure;
using Progix.Modules.Identity.Endpoints;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Endpoints;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Retours de l'équipe (2026-12-17) : supprimer un type de construction (refusé s'il est utilisé) ; supprimer un commercial (suppression logique, jamais refusée).</summary>
public class ParametrageTypesCommerciauxTests
{
    [Fact]
    public void Refus_type_nomme_le_type_les_projets_et_propose_de_desactiver()
    {
        var m = TypesConstructionEndpoints.MessageRefus("Villa", 3);
        Assert.Contains("« Villa »", m);
        Assert.Contains("3 projet(s)", m);
        Assert.Contains("décochez « Proposé »", m);
    }

    [Fact]
    public void Suppression_logique_commercial_trace_date_et_auteur_et_desactive_le_compte()
    {
        var auteur = Guid.NewGuid();
        var u = new Progix.Modules.Identity.Domain.AppUser { FullName = "Amine Alaoui" };
        Assert.True(u.IsActive);
        Assert.False(u.EstSupprime);
        CommerciauxEndpoints.Supprimer(u, auteur);
        Assert.True(u.EstSupprime);
        Assert.False(u.IsActive);
        Assert.Equal(auteur, u.SupprimePar);
        Assert.InRange(u.SupprimeLe!.Value, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
        Assert.Equal("Amine Alaoui", u.FullName);
    }

    [Fact]
    public async Task Usages_commercial_agreges_des_modules()
    {
        var id = Guid.NewGuid();
        var usages = await CommerciauxEndpoints.UsagesAsync(id, [new Faux("projet(s)", 1), new Faux("devis", 0), new Faux("autre", 4)]);
        Assert.Equal(["projet(s)", "autre"], usages.Select(u => u.Libelle));
    }

    private sealed class Faux(string libelle, int n) : IUsagesCommercial
    {
        public Task<IReadOnlyList<UsageReferentiel>> UsagesAsync(Guid commercialId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UsageReferentiel>>(n > 0 ? [new UsageReferentiel(libelle, n)] : []);
    }
}

/// <summary>Décomptes d'usage sur une vraie base PostgreSQL (variable PROGIX_TEST_PG ; ignorés sans elle).</summary>
public class ParametrageTypesCommerciauxBaseTests
{
    private static readonly string? Pg = Environment.GetEnvironmentVariable("PROGIX_TEST_PG");

    private static async Task<(ProjetsDbContext Projets, DevisDbContext Devis)> BaseAsync()
    {
        var nom = "progix_param_" + Guid.NewGuid().ToString("N")[..10];
        await using (var admin = new Npgsql.NpgsqlConnection(Pg)) { await admin.OpenAsync(); await using var c = admin.CreateCommand(); c.CommandText = $"CREATE DATABASE {nom}"; await c.ExecuteNonQueryAsync(); }
        var cs = $"{Pg};Database={nom}";
        var projets = new ProjetsDbContext(new DbContextOptionsBuilder<ProjetsDbContext>().UseNpgsql(cs, o => o.MigrationsHistoryTable("__ef_migrations", ProjetsDbContext.Schema)).Options);
        var devis = new DevisDbContext(new DbContextOptionsBuilder<DevisDbContext>().UseNpgsql(cs, o => o.MigrationsHistoryTable("__ef_migrations", DevisDbContext.Schema)).Options);
        await projets.Database.MigrateAsync();
        await devis.Database.MigrateAsync();
        return (projets, devis);
    }

    [Fact]
    public async Task Type_utilise_refuse_type_libre_supprimable()
    {
        if (string.IsNullOrEmpty(Pg)) return; // sans base de test, le test ne fait rien
        var (db, _) = await BaseAsync();
        var villa = new TypeConstructionParam { Code = "villa", Libelle = "Villa" };
        db.TypesConstruction.Add(villa);
        await db.SaveChangesAsync();
        Assert.Null(await TypesConstructionEndpoints.RefusSuppression(db, villa));
        db.Projets.Add(new Projet { Code = "APT-2026-00001", Libelle = "Test", ClientId = Guid.NewGuid(), TypeConstruction = "villa", CreePar = "test" });
        await db.SaveChangesAsync();
        var refus = await TypesConstructionEndpoints.RefusSuppression(db, villa);
        Assert.NotNull(refus);
        Assert.Contains("1 projet(s)", refus);
    }

    [Fact]
    public async Task Commercial_porte_par_projet_ou_devis_est_compte()
    {
        if (string.IsNullOrEmpty(Pg)) return; // sans base de test, le test ne fait rien
        var (db, devis) = await BaseAsync();
        var libre = Guid.NewGuid();
        var projet = Guid.NewGuid();
        var com = Guid.NewGuid();
        Assert.Empty(await new UsagesCommercialProjets(db).UsagesAsync(libre));
        Assert.Empty(await new UsagesCommercialDevis(devis).UsagesAsync(libre));
        db.Projets.Add(new Projet { Id = projet, Code = "APT-2026-00002", Libelle = "Test", ClientId = Guid.NewGuid(), CommercialId = com, CreePar = "test" });
        await db.SaveChangesAsync();
        devis.Devis.Add(new DevisEntete { Numero = "DEV-00001-2026", Entite = "apt", ProjetId = projet, CommercialId = com });
        await devis.SaveChangesAsync();
        Assert.Equal(1, (await new UsagesCommercialProjets(db).UsagesAsync(com)).Single().Nombre);
        Assert.Equal(1, (await new UsagesCommercialDevis(devis).UsagesAsync(com)).Single().Nombre);
    }
}
