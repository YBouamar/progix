using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Npgsql;
using Progix.SharedKernel;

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

    /// <summary>
    /// Services qu'un test peut remplacer le temps d'un essai (<see cref="Substituer{T}"/>) sans démarrer une deuxième API : chaque
    /// implémentation enregistrée est enveloppée d'un relais qui appelle le substitut quand il y en a un, l'implémentation réelle sinon.
    /// Ajouter ici un contrat (interface) à rendre remplaçable.
    /// </summary>
    public static readonly Type[] Substituables = [typeof(ISuiviAffaires), typeof(IDevisCreation), typeof(IPlanningDemandesDevis)];

    private readonly ConcurrentDictionary<Type, object> _substituts = new();

    /// <summary>
    /// Remplace le service <typeparamref name="T"/> (une interface de <see cref="Substituables"/>) jusqu'à la libération du résultat.
    /// Les tests d'intégration s'exécutent les uns après les autres (une seule collection) : le remplacement ne gêne pas les autres tests.
    /// </summary>
    public IDisposable Substituer<T>(T substitut) where T : class
    {
        if (!Substituables.Contains(typeof(T))) throw new InvalidOperationException($"{typeof(T).Name} n'est pas dans BaseDeTest.Substituables.");
        _substituts[typeof(T)] = substitut;
        return new Retrait(() => _substituts.TryRemove(typeof(T), out _));
    }

    private sealed class Retrait(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    /// <summary>Relais d'une interface : appelle le substitut du moment, sinon l'implémentation réelle.</summary>
    public class Relais<T> : DispatchProxy where T : class
    {
        private T _reel = null!;
        private Func<object?> _substitut = null!;

        public static T Creer(T reel, Func<object?> substitut)
        {
            var proxy = Create<T, Relais<T>>();
            var relais = (Relais<T>)(object)proxy;
            relais._reel = reel;
            relais._substitut = substitut;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? methode, object?[]? args)
        {
            try { return methode!.Invoke(_substitut() ?? _reel, args); }
            catch (TargetInvocationException e) when (e.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw;
            }
        }
    }

    /// <summary>Enveloppe chaque enregistrement des services remplaçables dans un relais (même durée de vie).</summary>
    private void EnvelopperSubstituables(IServiceCollection services)
    {
        foreach (var type in Substituables)
            foreach (var d in services.Where(x => x.ServiceType == type && !x.IsKeyedService).ToList())
            {
                services.Remove(d);
                var creer = typeof(Relais<>).MakeGenericType(type).GetMethod(nameof(Relais<ISuiviAffaires>.Creer))!;
                services.Add(new ServiceDescriptor(type, sp =>
                {
                    var reel = d.ImplementationInstance ?? d.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, d.ImplementationType!);
                    return creer.Invoke(null, [reel, (Func<object?>)(() => _substituts.GetValueOrDefault(type))])!;
                }, d.Lifetime));
            }
    }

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
                // Services remplaçables le temps d'un essai (Substituer).
                b.ConfigureTestServices(EnvelopperSubstituables);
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
    /// Raccourci de mise en place, hors API : l'ancien stock de la logistique n'a plus d'écran de saisie (le stock est unique), il ne
    /// s'alimente donc que par la base. Insère un stock initial pour un article (code logistique) d'une entité.
    /// </summary>
    public async Task InsererAncienStockAsync(string entite, string code, decimal stockInitial)
    {
        await using var c = new NpgsqlConnection(Chaine(NomBase).ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO projets.articles_stock (\"Id\", \"Entite\", \"Code\", \"StockInitial\", \"Seuil\", \"CreatedAt\", \"UpdatedAt\") VALUES (@id, @e, @c, @q, 0, now(), now())", c);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("e", entite);
        cmd.Parameters.AddWithValue("c", code);
        cmd.Parameters.AddWithValue("q", stockInitial);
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
