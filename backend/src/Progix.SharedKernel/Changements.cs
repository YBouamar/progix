using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Progix.SharedKernel;

/// <summary>
/// Une modification enregistrée en base, annoncée aux écrans ouverts pour qu'ils se mettent à jour (décidé le 2026-12-02).
/// Les sujets ne portent que des identifiants (« projet:…, dalle:…, devis:…, client:…, type:Facture ») : jamais de données.
/// </summary>
/// <param name="Origine">Fenêtre du navigateur à l'origine de l'enregistrement (en-tête X-Progix-Fenetre) : elle a déjà son écran à jour.</param>
public record Changement(IReadOnlyList<string> Sujets, string? Auteur, string? Origine = null)
{
    /// <summary>Personnes à prévenir, elles seules ; null : tous les écrans. À remplir dès qu'une donnée n'est pas visible de tous (tâches).</summary>
    public IReadOnlySet<Guid>? Destinataires { get; init; }
}

/// <summary>Diffusion en mémoire des modifications à chaque écran abonné. L'API tourne en une seule instance.</summary>
public sealed class BusChangements
{
    private readonly ConcurrentDictionary<Guid, (Channel<Changement> Canal, Guid? UserId)> abonnes = new();

    public (Guid Id, ChannelReader<Changement> Lecteur) Abonner(Guid? userId = null)
    {
        // File bornée : un écran trop lent perd les plus anciens avis, il se recharge de toute façon au suivant.
        var canal = Channel.CreateBounded<Changement>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest });
        var id = Guid.NewGuid();
        abonnes[id] = (canal, userId);
        return (id, canal.Reader);
    }

    public void Desabonner(Guid id)
    {
        if (abonnes.TryRemove(id, out var c)) c.Canal.Writer.TryComplete();
    }

    public void Publier(Changement c)
    {
        foreach (var a in abonnes.Values)
            if (c.Destinataires is null || (a.UserId is Guid u && c.Destinataires.Contains(u))) a.Canal.Writer.TryWrite(c);
    }
}

/// <summary>
/// Relève, à chaque enregistrement d'un module, les entités ajoutées, modifiées ou supprimées et les publie une fois l'enregistrement réussi.
/// Sujets : le type (« type:Projet »), l'entité elle-même, et ses rattachements connus (ProjetId, DalleId, DevisId, ClientId,
/// CibleId des fichiers déposés).
/// </summary>
public sealed class IntercepteurChangements(BusChangements bus, IHttpContextAccessor http) : SaveChangesInterceptor
{
    private readonly ConditionalWeakTable<DbContext, HashSet<string>> enCours = new();

    /// <summary>Nom court du sujet d'une entité, d'après son type.</summary>
    private static readonly Dictionary<string, string> Noms = new()
    {
        ["Projet"] = "projet", ["Dalle"] = "dalle", ["DevisEntete"] = "devis", ["Partenaire"] = "client",
    };
    private static readonly (string Propriete, string Sujet)[] Rattachements = [("ProjetId", "projet"), ("DalleId", "dalle"), ("DevisId", "devis"), ("ClientId", "client"), ("CibleId", "cible")];

    internal static IEnumerable<string> Sujets(EntityEntry e)
    {
        var type = e.Metadata.ClrType.Name;
        yield return $"type:{type}";
        string? Valeur(string nom) => e.Metadata.FindProperty(nom) is { } p && e.Property(nom).CurrentValue is Guid g && g != Guid.Empty ? g.ToString() : null;
        if (Valeur("Id") is { } id) yield return $"{Noms.GetValueOrDefault(type, type)}:{id}";
        foreach (var (propriete, sujet) in Rattachements)
            if (Valeur(propriete) is { } v) yield return $"{sujet}:{v}";
    }

    private void Relever(DbContext? db)
    {
        if (db is null) return;
        var sujets = enCours.GetOrCreateValue(db);
        foreach (var e in db.ChangeTracker.Entries())
            if (e.Entity is not IDonneeReservee { Reservee: true } && (e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted) && !e.Metadata.IsOwned())
                foreach (var s in Sujets(e)) sujets.Add(s);
    }

    private void Publier(DbContext? db)
    {
        if (db is null || !enCours.TryGetValue(db, out var sujets) || sujets.Count == 0) return;
        enCours.Remove(db);
        var requete = http.HttpContext;
        bus.Publier(new Changement([.. sujets], requete?.User.FindFirstValue(ClaimTypes.NameIdentifier), requete?.Request.Headers["X-Progix-Fenetre"].FirstOrDefault()));
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Relever(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        Relever(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Publier(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken ct = default)
    {
        Publier(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is { } db) enCours.Remove(db);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken ct = default)
    {
        if (eventData.Context is { } db) enCours.Remove(db);
        return Task.CompletedTask;
    }
}

public static class ChangementsEndpoints
{
    /// <summary>
    /// Flux d'événements (Server-Sent Events) des modifications, pour tout utilisateur connecté. Un commentaire part toutes les 20 s
    /// pour garder la connexion ouverte à travers le proxy ; le navigateur se reconnecte seul en cas de coupure.
    /// </summary>
    public static void MapChangements(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/evenements", async (HttpContext http, BusChangements bus) =>
        {
            http.Response.Headers.ContentType = "text/event-stream";
            http.Response.Headers.CacheControl = "no-cache, no-transform";
            http.Response.Headers["X-Accel-Buffering"] = "no";
            var (id, lecteur) = bus.Abonner(http.User.UserId());
            var ct = http.RequestAborted;
            try
            {
                await http.Response.WriteAsync(": connecte\n\n", ct);
                await http.Response.Body.FlushAsync(ct);
                while (!ct.IsCancellationRequested)
                {
                    using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    delai.CancelAfter(TimeSpan.FromSeconds(20));
                    try
                    {
                        var c = await lecteur.ReadAsync(delai.Token);
                        await http.Response.WriteAsync($"data: {JsonSerializer.Serialize(new { sujets = c.Sujets, auteur = c.Auteur, origine = c.Origine })}\n\n", ct);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        await http.Response.WriteAsync(": ok\n\n", ct);
                    }
                    await http.Response.Body.FlushAsync(ct);
                }
            }
            catch (OperationCanceledException) { }
            finally { bus.Desabonner(id); }
        }).WithTags("Système").RequireAuthorization().ExcludeFromDescription();
    }
}
