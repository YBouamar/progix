// Déclenche une tâche récurrente Hangfire tout de suite, comme le bouton « Déclencher » du tableau de bord (absent hors développement),
// sans changer son calendrier. Usage : dotnet run -- <nom de la tâche>, avec la chaîne de connexion dans CS et les assemblages de l'API
// copiés dans ./api (pour lire le type de la tâche).
using System.Reflection;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;

AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    var fichier = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "api", new AssemblyName(e.Name).Name + ".dll");
    return File.Exists(fichier) ? Assembly.LoadFrom(fichier) : null;
};
var tache = args.Length > 0 ? args[0] : throw new ArgumentException("Nom de la tâche récurrente attendu.");
var cs = Environment.GetEnvironmentVariable("CS") ?? throw new InvalidOperationException("Variable CS absente.");
var options = new PostgreSqlStorageOptions { SchemaName = "hangfire", PrepareSchemaIfNecessary = false };
var storage = new PostgreSqlStorage(new NpgsqlConnectionFactory(cs, options), options);
var id = new RecurringJobManager(storage).TriggerJob(tache);
Console.WriteLine($"Tâche {tache} déclenchée : travail {id}.");
