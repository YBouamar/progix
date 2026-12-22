using Progix.SharedKernel;
using System.Text.Json.Nodes;

namespace Progix.IntegrationTests.Infrastructure;

/// <summary>
/// Aides de mise en place : client, projet, dalles, devis validé, bon de livraison, facture. Tout passe par l'API, sauf l'avancement des étapes
/// et les commandes usine (voir <see cref="BaseDeTest.FixerEtapesAsync"/> et <see cref="BaseDeTest.CommandeUsineAsync"/>).
/// </summary>
public sealed class Preparation(BaseDeTest bd, Session dir)
{
    public static DateOnly Aujourdhui => HeureMaroc.Aujourdhui;

    private static readonly Random Hasard = new();

    public static string Lettres(int n = 6) => new(Enumerable.Range(0, n).Select(_ => (char)('a' + Hasard.Next(26))).ToArray());

    private static string Chiffres(int n) => new(Enumerable.Range(0, n).Select(_ => (char)('0' + Hasard.Next(10))).ToArray());

    /// <summary>Client personne morale à fiche complète (ICE, RC, IF, patente, adresse), facturable.</summary>
    public async Task<Guid> ClientAsync(string? nom = null) =>
        (await dir.PostOk("/api/partenaires", new
        {
            type = "client_final", exonereTva = false, nature = "morale", raisonSociale = nom ?? $"Client {Lettres()} SARL",
            ice = Chiffres(15), rc = Chiffres(6), identifiantFiscal = Chiffres(8), patente = Chiffres(8),
            adresse = "27, boulevard Zerktouni", ville = "Casablanca", telephone = "0522481560", email = $"{Lettres()}@client.example", contacts = Array.Empty<object>(),
        })).Id();

    public async Task<JsonNode> ProjetAsync(Guid clientId, string entite, string type = "immeuble") =>
        await dir.PostOk("/api/projets", new
        {
            libelle = $"Projet {Lettres()}", clientId, entite, typeConstruction = type, description = (string?)null,
            adresse = "Lot 12", ville = "Casablanca", dateCreation = Aujourdhui, commercialId = (Guid?)null,
        });

    public async Task<Guid> DalleAsync(Guid projetId, decimal surface = 300) =>
        (await dir.PostOk($"/api/projets/{projetId}/dalles", new { bloc = "A", immeuble = (string?)null, niveau = 1, detail = (string?)null, surface })).Id();

    /// <summary>Devis créé, relu, envoyé et validé, au prix du forfait par défaut.</summary>
    public async Task<JsonNode> DevisValideAsync(Guid projetId)
    {
        var id = (await dir.PostOk("/api/devis", new { projetId })).Id();
        await dir.PostOk($"/api/devis/{id}/relecture", new { valide = true });
        await dir.PostOk($"/api/devis/{id}/envoyer");
        return await dir.PostOk($"/api/devis/{id}/valider");
    }

    /// <summary>Projet avec ses dalles, un devis validé et des dalles livrables (commande usine préparée).</summary>
    public async Task<(JsonNode Projet, Guid ClientId, List<Guid> Dalles)> ProjetLivrableAsync(string entite, Guid? clientId = null, int dalles = 1, decimal surface = 300)
    {
        var client = clientId ?? await ClientAsync();
        var p = await ProjetAsync(client, entite);
        var ids = new List<Guid>();
        for (var i = 0; i < dalles; i++) ids.Add(await DalleAsync(p.Id(), surface));
        await DevisValideAsync(p.Id());
        await bd.FixerEtapesAsync(p.Id(), 4);
        return (p, client, ids);
    }

    public async Task<JsonNode> BonLivraisonAsync(Guid projetId, IEnumerable<Guid> dalleIds, DateOnly? date = null) =>
        await dir.PostOk("/api/livraisons", new { projetId, dateLivraison = date ?? Aujourdhui, dalleIds });

    public Task<HttpResponseMessage> CreerFactureAsync(Session s, Guid projetId, IEnumerable<Guid> bonIds, DateOnly? date = null, string mode = "virement", object? reajustements = null)
    {
        var d = date ?? Aujourdhui;
        return s.PostAsync("/api/factures", new { projetId, type = "livraison", bonIds, dateFacture = d, echeance = d.AddDays(30), modeReglement = mode, reajustements });
    }

    /// <summary>Projet livrable, bon de livraison et facture : la facture créée.</summary>
    public async Task<JsonNode> FactureAsync(string entite, Guid? clientId = null)
    {
        var (p, _, dalles) = await ProjetLivrableAsync(entite, clientId);
        var bl = await BonLivraisonAsync(p.Id(), dalles);
        var r = await CreerFactureAsync(dir, p.Id(), [bl.Id()]);
        await Session.Verifier(r, System.Net.HttpStatusCode.OK, "création de la facture");
        return JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
    }

    /// <summary>Compte créé par le directeur ; renvoie son identifiant de connexion.</summary>
    public async Task<string> UtilisateurAsync(string fonction)
    {
        var nom = Lettres(8);
        var u = await dir.PostOk("/api/users", new { prenom = "Test", nom, email = $"{nom}@progix.example", role = fonction, password = BaseDeTest.MotDePasse });
        return u.Texte("login");
    }
}
