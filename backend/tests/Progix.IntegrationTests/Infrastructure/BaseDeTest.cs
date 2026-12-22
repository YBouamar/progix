using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Progix.IntegrationTests.Infrastructure;

/// <summary>
/// Test d'intégration : ignoré proprement quand la variable PROGIX_TEST_PG (chaîne de connexion du serveur PostgreSQL) est absente,
/// pour que <c>dotnet test</c> reste vert sur un poste sans base.
/// </summary>
public sealed class FactIntegrationAttribute : FactAttribute
{
    public FactIntegrationAttribute()
    {
        if (string.IsNullOrWhiteSpace(BaseDeTest.ServeurPostgres))
            Skip = $"Variable {BaseDeTest.Variable} absente : tests d'intégration ignorés.";
    }
}

/// <summary>
/// Base de test partagée par tous les tests d'une exécution : base PostgreSQL au nom unique, créée au début et supprimée à la fin,
/// API complète démarrée par WebApplicationFactory (migrations appliquées au démarrage, comme en production).
/// </summary>
public sealed class BaseDeTest : IAsyncLifetime
{
    public const string Variable = "PROGIX_TEST_PG";
    public const string MotDePasse = "Progix#2026";

    public static string? ServeurPostgres => Environment.GetEnvironmentVariable(Variable);

    public string NomBase { get; } = $"progix_it_{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}"[..36];

    private WebApplicationFactory<Program>? _api;

    public WebApplicationFactory<Program> Api => _api ?? throw new InvalidOperationException("API non démarrée.");

    private NpgsqlConnectionStringBuilder Chaine(string base_) => new(ServeurPostgres) { Database = base_ };

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(ServeurPostgres)) return;
        await ExecuterAsync($"CREATE DATABASE \"{NomBase}\"");
        try
        {
            var chaine = Chaine(NomBase).ConnectionString;
            _api = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.UseSetting("ConnectionStrings:Postgres", chaine);
                b.UseSetting("Seed:AdminPassword", MotDePasse);
                b.UseSetting("Seed:DemoUsers", "false");
                // Stockage S3 volontairement injoignable : ces tests ne déposent aucun fichier, l'API démarre quand même.
                b.UseSetting("Storage:Endpoint", "http://127.0.0.1:1");
                b.UseSetting("Logging:LogLevel:Default", "Warning");
                // Pas de serveur Hangfire : aucun courriel ni purge ne doit partir pendant les tests.
                b.ConfigureServices(s => s.RemoveAll<IHostedService>());
            });
            // Premier client : démarre l'API et applique les migrations.
            using var _ = _api.CreateClient();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(ServeurPostgres)) return;
        if (_api is not null) await _api.DisposeAsync();
        _api = null;
        NpgsqlConnection.ClearAllPools();
        await ExecuterAsync($"DROP DATABASE IF EXISTS \"{NomBase}\" WITH (FORCE)");
    }

    /// <summary>Ouvre une session HTTP connectée par le cookie, comme le navigateur.</summary>
    public async Task<Session> ConnecterAsync(string login, string motDePasse = MotDePasse)
    {
        var client = Api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false });
        var s = new Session(client, login);
        await s.ConnecterAsync(motDePasse);
        return s;
    }

    /// <summary>
    /// Raccourci de mise en place, hors API : fait passer les dalles d'un projet à l'étape voulue (étape 4 : commande usine préparée,
    /// dalle livrable). Le parcours réel des étapes exige des plans et des photos déposés sur le stockage S3, absent ici.
    /// </summary>
    public async Task FixerEtapesAsync(Guid projetId, int etapesFaites)
    {
        await using var c = new NpgsqlConnection(Chaine(NomBase).ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("UPDATE projets.dalles SET \"EtapesFaites\" = @n WHERE \"ProjetId\" = @p", c);
        cmd.Parameters.AddWithValue("n", etapesFaites);
        cmd.Parameters.AddWithValue("p", projetId);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Raccourci de mise en place, hors API : exécute une requête sur la base de test, avec un identifiant en paramètre <c>@id</c>
    /// (par exemple pour poser une date d'étape ou simuler une donnée d'avant une reprise).
    /// </summary>
    public async Task SqlAsync(string sql, Guid id)
    {
        await using var c = new NpgsqlConnection(Chaine(NomBase).ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        cmd.Parameters.AddWithValue("id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>Raccourci de contrôle, hors API : première valeur entière d'une requête, avec un identifiant en paramètre <c>@id</c>.</summary>
    public async Task<long> EntierAsync(string sql, Guid id)
    {
        await using var c = new NpgsqlConnection(Chaine(NomBase).ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        cmd.Parameters.AddWithValue("id", id);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    /// <summary>
    /// Raccourci de mise en place, hors API : commande usine d'une dalle avec sa surface (la saisie réelle exige l'étape de commande soumise
    /// et des fichiers). Une commande annulée ne compte pas dans la surface d'exécution.
    /// </summary>
    public async Task CommandeUsineAsync(Guid dalleId, int numero, decimal surface, bool annulee = false)
    {
        await using var c = new NpgsqlConnection(Chaine(NomBase).ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO projets.commandes_usine (\"Id\", \"DalleId\", \"Numero\", \"Surface\", \"NbCables\", \"Lignes\", \"Accessoires\", \"Modifications\", \"CreatedAt\", \"AnnuleeLe\") " +
            "VALUES (@id, @d, @n, @s, 0, '[]', '[]', '[]', now(), @a)", c);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("d", dalleId);
        cmd.Parameters.AddWithValue("n", numero);
        cmd.Parameters.AddWithValue("s", surface);
        cmd.Parameters.AddWithValue("a", annulee ? DateTime.UtcNow : DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Raccourci de mise en place, hors API : inscrit un fichier déposé sur une cible (plan, modèle, rapport du bureau de contrôle), sans son contenu :
    /// le stockage S3 est absent des tests. Renvoie son identifiant.
    /// </summary>
    public async Task<Guid> FichierAsync(string contexte, Guid cibleId, string? categorie = null, string nom = "fichier.pdf")
    {
        var id = Guid.NewGuid();
        await using var c = new NpgsqlConnection(Chaine(NomBase).ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO fichiers.fichiers (\"Id\", \"Contexte\", \"CibleId\", \"Categorie\", \"Nom\", \"Taille\", \"ContentType\", \"Cle\", \"Complet\", \"Supprime\", \"AjouteParId\", \"AjoutePar\", \"CreatedAt\") " +
            "VALUES (@id, @ctx, @cible, @cat, @nom, 10, 'application/pdf', @cle, true, false, @id, 'Test', now())", c);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("ctx", contexte);
        cmd.Parameters.AddWithValue("cible", cibleId);
        cmd.Parameters.AddWithValue("cat", (object?)categorie ?? DBNull.Value);
        cmd.Parameters.AddWithValue("nom", nom);
        cmd.Parameters.AddWithValue("cle", $"test/{id:N}");
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private async Task ExecuterAsync(string sql)
    {
        await using var c = new NpgsqlConnection(Chaine("postgres").ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Nom)]
public sealed class CollectionIntegration : ICollectionFixture<BaseDeTest>
{
    public const string Nom = "Intégration PostgreSQL";
}
