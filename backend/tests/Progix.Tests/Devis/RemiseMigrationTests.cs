using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Infrastructure;
using Progix.Tests.Projets;

namespace Progix.Tests.Devis;

/// <summary>Reprise de la remise unique sur chaque dalle (migration RemiseParDalle), sur une base neuve remplie avec l'ancien schéma.</summary>
public class RemiseMigrationTests : IAsyncLifetime
{
    private const string Avant = "FermetureEcartsCommandeUsine";
    private readonly string _base = $"progix_test_{Guid.NewGuid():N}";
    private string _cs = "";

    public async Task InitializeAsync()
    {
        var serveur = Environment.GetEnvironmentVariable("PROGIX_TEST_PG");
        if (string.IsNullOrWhiteSpace(serveur)) return;
        await using var c = new NpgsqlConnection(serveur);
        await c.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {_base}", c).ExecuteNonQueryAsync();
        _cs = new NpgsqlConnectionStringBuilder(serveur) { Database = _base }.ToString();
        await using var db = Devis();
        await db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().Single(m => m.EndsWith(Avant)));
    }

    public async Task DisposeAsync()
    {
        var serveur = Environment.GetEnvironmentVariable("PROGIX_TEST_PG");
        if (string.IsNullOrWhiteSpace(serveur) || _cs == "") return;
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(serveur);
        await c.OpenAsync();
        await new NpgsqlCommand($"DROP DATABASE IF EXISTS {_base} WITH (FORCE)", c).ExecuteNonQueryAsync();
    }

    private DevisDbContext Devis() => new(new DbContextOptionsBuilder<DevisDbContext>()
        .UseNpgsql(_cs, o => o.MigrationsHistoryTable("__ef_migrations", DevisDbContext.Schema)).Options);

    private static string N(decimal v) => v.ToString(CultureInfo.InvariantCulture);

    private static readonly (decimal Surface, int Prix)[] Lignes21 =
        Enumerable.Range(0, 21).Select(i => (412.37m + i * 31.41m, 240 + i * 7)).ToArray();

    /// <summary>Devis d'avant : totaux de l'ancien calcul (remise retirée une fois, sur la surface totale).</summary>
    private async Task<(Guid Id, decimal Brut, decimal Remise, decimal Net)> InsererAsync(string etat, decimal remise, (decimal Surface, int Prix)[] lignes, bool exonere = false)
    {
        var id = Guid.NewGuid();
        var brut = lignes.Sum(l => Math.Round(l.Prix * l.Surface, 2));
        var surface = lignes.Sum(l => l.Surface);
        var remiseTotale = Math.Min(brut, Math.Round(remise * surface, 2));
        var net = brut - remiseTotale;
        var tva = exonere ? 0 : Math.Round(net * 0.2m, 2);
        await using var c = new NpgsqlConnection(_cs);
        await c.OpenAsync();
        var sql = $"""
            INSERT INTO devis.devis ("Id", "Numero", "Entite", "Version", "ProjetId", "Etat", "DateDevis", "DureeValidite", "RemiseM2", "RemiseMotif", "Forfait", "ExonereTva", "SurfaceTotale",
                "TotalHT", "RemiseTotale", "NetHT", "Tva", "TotalTTC", "CreePar", "CreatedAt", "ValideLe", "Echeances")
            VALUES ('{id}', '{id.ToString()[..18]}', 'APT', 1, '{Guid.NewGuid()}', '{etat}', '2026-12-01', 30, {N(remise)}, 'Volume du projet', 100, {(exonere ? "true" : "false")}, {N(surface)},
                {N(brut)}, {N(remiseTotale)}, {N(net)}, {N(tva)}, {N(net + tva)}, 'test', now(), {(etat == "valide" ? "now()" : "NULL")}, '[]');
            """ + string.Concat(lignes.Select((l, i) => $"""

            INSERT INTO devis.lignes ("Id", "DevisId", "DalleId", "Ordre", "Reference", "Emplacement", "Surface", "RatioActif", "RatioPassif", "PrixM2", "MontantHT", "CreatedAt", "Systemes")
            VALUES ('{Guid.NewGuid()}', '{id}', '{Guid.NewGuid()}', {i}, 'D{i:00}', 'étage {i}', {N(l.Surface)}, 3, 4, {l.Prix}, {N(Math.Round(l.Prix * l.Surface, 2))}, now(), '[]');
            """));
        await new NpgsqlCommand(sql, c).ExecuteNonQueryAsync();
        return (id, brut, remiseTotale, net);
    }

    [FactBase]
    public async Task Reprise_de_vingt_et_une_dalles_a_25_dirhams()
    {
        var etats = new[] { "envoye", "expire", "valide", "annule", "remplace" };
        var emis = new List<(Guid Id, decimal Brut, decimal Remise, decimal Net)>();
        foreach (var e in etats) emis.Add(await InsererAsync(e, 25, Lignes21));
        var brouillon = await InsererAsync("brouillon", 25, Lignes21);
        // Demi-centimes, remise au-dessus d'un prix, dalle sans surface : les cas limites d'un brouillon.
        (decimal, int)[] limites = [(100.5m, 141), (100.1m, 141), (100.3m, 141), (100.7m, 142), (50m, 5), (0m, 0)];
        var limite = await InsererAsync("brouillon", 7.25m, limites, exonere: true);
        var sans = await InsererAsync("brouillon", 0, Lignes21);

        await using (var db = Devis()) await db.Database.MigrateAsync();

        await using var lu = Devis();
        async Task<DevisEntete> Lire(Guid id) => await lu.Devis.AsNoTracking().Include(d => d.Lignes).Include(d => d.Evenements).SingleAsync(d => d.Id == id);
        foreach (var (id, brut, remise, net) in emis)
        {
            var d = await Lire(id);
            Assert.True(d.AncienCalcul);
            Assert.Equal((25m, brut, remise, net), (d.RemiseM2, d.TotalHT, d.RemiseTotale, d.NetHT));
            Assert.Equal((Math.Round(net * 0.2m, 2), net + Math.Round(net * 0.2m, 2)), (d.Tva, d.TotalTTC));
            Assert.Empty(d.Evenements);
            Assert.All(d.Lignes, l => Assert.Equal((25m, l.PrixM2 - 25m), (l.RemiseM2, l.PrixNet)));
        }
        // La facture d'un devis validé prend le même prix net par dalle qu'avant.
        var valide = await Lire(emis[2].Id);
        var prixNet = (await new DevisLookup(lu).ValidesAsync(valide.ProjetId)).Single();
        Assert.Equal(emis[2].Net, prixNet.NetHT);
        Assert.All(valide.Lignes, l => Assert.Equal(l.PrixM2 - 25m, prixNet.PrixNet[l.DalleId]));

        foreach (var (id, brut) in new[] { (brouillon.Id, brouillon.Brut), (limite.Id, limite.Brut), (sans.Id, sans.Brut) })
        {
            var d = await Lire(id);
            Assert.False(d.AncienCalcul);
            Assert.Equal(0, d.RemiseM2);
            Assert.Equal(brut, d.TotalHT);
            // Les totaux écrits par la reprise sont exactement ceux du calcul de l'application.
            var repris = (d.RemiseTotale, d.NetHT, d.Tva, d.TotalTTC);
            Calcul.Totaliser(d);
            Assert.Equal((d.RemiseTotale, d.NetHT, d.Tva, d.TotalTTC), repris);
        }
        var b = await Lire(brouillon.Id);
        Assert.All(b.Lignes, l => Assert.Equal(25, l.RemiseM2));
        Assert.True(Math.Abs(b.NetHT - brouillon.Net) <= 0.11m, $"{b.NetHT} contre {brouillon.Net}");
        Assert.Contains("25,00 DH/m²", Assert.Single(b.Evenements).Quoi);
        var li = await Lire(limite.Id);
        Assert.Equal([7.25m, 7.25m, 7.25m, 7.25m, 5m, 7.25m], li.Lignes.OrderBy(l => l.Ordre).Select(l => l.RemiseM2));
        Assert.Equal(0, li.Tva);
        var s = await Lire(sans.Id);
        Assert.Equal((sans.Net, 0m), (s.NetHT, s.RemiseTotale));
        Assert.Empty(s.Evenements);
    }
}
