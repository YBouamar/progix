using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Progix.IntegrationTests.Infrastructure;

/// <summary>Client HTTP d'une personne connectée (cookie HttpOnly), avec des aides de lecture JSON.</summary>
public sealed class Session(HttpClient client, string login)
{
    public string Login { get; } = login;
    public HttpClient Client { get; } = client;

    public async Task ConnecterAsync(string motDePasse)
    {
        var r = await Client.PostAsJsonAsync("/api/auth/login", new { login = Login, password = motDePasse });
        await Verifier(r, HttpStatusCode.OK, $"connexion de {Login}");
    }

    public Task<HttpResponseMessage> GetAsync(string chemin) => Client.GetAsync(chemin);
    public Task<HttpResponseMessage> PostAsync(string chemin, object? corps = null) => Client.PostAsJsonAsync(chemin, corps ?? new { });
    public Task<HttpResponseMessage> DeleteAsync(string chemin) => Client.DeleteAsync(chemin);

    public Task<HttpResponseMessage> PutAsync(string chemin, object corps) => Client.PutAsJsonAsync(chemin, corps);

    /// <summary>Requête qui doit réussir (2xx) ; renvoie le corps JSON.</summary>
    public async Task<JsonNode> GetOk(string chemin) => await Lire(await GetAsync(chemin), $"GET {chemin}");
    public async Task<JsonNode> PostOk(string chemin, object? corps = null) => await Lire(await PostAsync(chemin, corps), $"POST {chemin}");
    public async Task<JsonNode> PutOk(string chemin, object corps) => await Lire(await PutAsync(chemin, corps), $"PUT {chemin}");

    private static async Task<JsonNode> Lire(HttpResponseMessage r, string quoi)
    {
        var texte = await r.Content.ReadAsStringAsync();
        if (!r.IsSuccessStatusCode) throw new Xunit.Sdk.XunitException($"{quoi} : {(int)r.StatusCode} {texte}");
        return string.IsNullOrWhiteSpace(texte) ? new JsonObject() : JsonNode.Parse(texte)!;
    }

    public static async Task Verifier(HttpResponseMessage r, HttpStatusCode attendu, string quoi)
    {
        if (r.StatusCode != attendu)
            throw new Xunit.Sdk.XunitException($"{quoi} : {(int)attendu} attendu, {(int)r.StatusCode} reçu. {await r.Content.ReadAsStringAsync()}");
    }

    /// <summary>Message d'une erreur métier ({ message }).</summary>
    public static async Task<string> Message(HttpResponseMessage r)
    {
        var texte = await r.Content.ReadAsStringAsync();
        return JsonDocument.Parse(texte).RootElement.GetProperty("message").GetString() ?? "";
    }
}

public static class JsonExt
{
    public static Guid Id(this JsonNode n) => n["id"]!.GetValue<Guid>();
    public static string Texte(this JsonNode n, string cle) => n[cle]!.GetValue<string>();
    public static decimal Nombre(this JsonNode n, string cle) => n[cle]!.GetValue<decimal>();
}
