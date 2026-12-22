using Progix.SharedKernel;
using System.Text.Json.Nodes;

namespace Progix.IntegrationTests.Infrastructure;

/// <summary>
/// Aides de mise en place, dans l'ordre des appels de scripts/donnees-demo.py : client, projet, dalles, devis validé, bon, facture,
/// comptes, articles et stock du négoce. Tout passe par l'API, sauf l'avancement des étapes (voir <see cref="BaseDeTest.FixerEtapesAsync"/>).
/// </summary>
public sealed class Preparation(BaseDeTest bd, Session dir)
{
    public static DateOnly Aujourdhui => HeureMaroc.Aujourdhui;

    private static readonly Random Hasard = new();

    /// <summary>Suffixe de lettres seules : les identifiants de connexion se forment du prénom et du nom.</summary>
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

    public async Task<JsonNode> ProjetAsync(Guid clientId, string entite, string? activite = null, string type = "immeuble") =>
        await dir.PostOk("/api/projets", new
        {
            libelle = $"Projet {Lettres()}", clientId, entite, typeConstruction = type, activite, description = (string?)null,
            adresse = "Lot 12", ville = "Casablanca", dateCreation = Aujourdhui, commercialId = (Guid?)null,
        });

    public async Task<Guid> DalleAsync(Guid projetId, decimal surface = 300, string? detail = null) =>
        (await dir.PostOk($"/api/projets/{projetId}/dalles", new { bloc = "A", immeuble = (string?)null, niveau = 1, detail, surface })).Id();

    /// <summary>
    /// Devis créé, relu, envoyé et validé. Post-tension : prix du forfait par défaut. Prix libre (autres activités, services) :
    /// chaque ligne reçoit <paramref name="prixLibre"/> (au m², ou forfaitaire si <paramref name="forfait"/>).
    /// </summary>
    public async Task<JsonNode> DevisValideAsync(Guid projetId, decimal? prixLibre = null, bool forfait = false)
    {
        var dv = await dir.PostOk("/api/devis", new { projetId });
        var id = dv.Id();
        if (prixLibre is decimal prix)
        {
            await dir.PutOk($"/api/devis/{id}", new
            {
                dateDevis = Aujourdhui, dureeValidite = 30, ingenieurId = (Guid?)null, remiseM2 = 0, remiseMotif = (string?)null,
                echeances = dv["echeances"], modalitesContrat = (string?)null,
                lignes = dv["lignes"]!.AsArray().Select(l => new
                {
                    id = l!.Id(), surface = l!.Nombre("surface"), ratioActif = 0, ratioPassif = 0, systemes = Array.Empty<object>(),
                    unite = forfait ? "forfait" : "m2", quantite = forfait ? 1m : (decimal?)null, prixM2 = prix,
                }),
            });
        }
        await dir.PostOk($"/api/devis/{id}/relecture", new { valide = true });
        await dir.PostOk($"/api/devis/{id}/envoyer");
        return await dir.PostOk($"/api/devis/{id}/valider");
    }

    /// <summary>Projet de post-tension avec ses dalles, un devis validé et des dalles livrables (commande usine préparée).</summary>
    public async Task<(JsonNode Projet, Guid ClientId, List<Guid> Dalles)> ProjetLivrableAsync(string entite, Guid? clientId = null, int dalles = 1)
    {
        var client = clientId ?? await ClientAsync();
        var p = await ProjetAsync(client, entite);
        var ids = new List<Guid>();
        for (var i = 0; i < dalles; i++) ids.Add(await DalleAsync(p.Id()));
        await DevisValideAsync(p.Id());
        await bd.FixerEtapesAsync(p.Id(), 4);
        return (p, client, ids);
    }

    public async Task<JsonNode> BonLivraisonAsync(Guid projetId, IEnumerable<Guid> dalleIds, DateOnly? date = null) =>
        await dir.PostOk("/api/livraisons", new { projetId, dateLivraison = date ?? Aujourdhui, dalleIds });

    public Task<HttpResponseMessage> CreerFactureAsync(Session s, Guid projetId, IEnumerable<Guid> bonIds, DateOnly? date = null, string mode = "virement")
    {
        var d = date ?? Aujourdhui;
        return s.PostAsync("/api/factures", new { projetId, type = "livraison", bonIds, dateFacture = d, echeance = d.AddDays(30), modeReglement = mode });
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

    /// <summary>Compte créé par le directeur, éventuellement limité à une société ; renvoie son identifiant de connexion.</summary>
    public async Task<string> UtilisateurAsync(string fonction, string? entite = null)
    {
        var nom = Lettres(8);
        var u = await dir.PostOk("/api/users", new { prenom = "Test", nom, email = $"{nom}@progix.example", role = fonction, password = BaseDeTest.MotDePasse, entite });
        return u.Texte("login");
    }

    // ----- négoce

    public async Task<Guid> ArticleAsync(string origine = "produit", decimal prixBbr = 380, decimal prixApt = 420)
    {
        var categorie = (await dir.GetOk("/api/negoce/categories")).AsArray()[0]!.Id();
        var unite = (await dir.GetOk("/api/negoce/unites")).AsArray().First(u => u!.Texte("symbole") == "m²")!.Id();
        return (await dir.PostOk("/api/negoce/articles", new
        {
            code = $"T-{Lettres(5).ToUpperInvariant()}", designation = $"Article de test {Lettres()}", categorieId = categorie, uniteId = unite,
            prixVente = prixApt, origine, coutMoyen = 200, seuilAlerte = 0,
            entites = new[]
            {
                new { entite = "BBR", seuilAlerte = 0m, coutMoyen = 200m, prixVente = prixBbr },
                new { entite = "APT", seuilAlerte = 0m, coutMoyen = 210m, prixVente = prixApt },
            },
        })).Id();
    }

    public Task<HttpResponseMessage> MouvementAsync(Guid articleId, string entite, string type, decimal quantite) =>
        dir.PostAsync("/api/negoce/mouvements", new { articleId, entite, type, quantite, coutUnitaire = 200m, motif = "Test d'intégration" });

    public async Task<decimal> StockAsync(string entite, Guid articleId)
    {
        var a = (await dir.GetOk($"/api/negoce/stock?entite={entite}"))["articles"]!.AsArray().FirstOrDefault(x => x!.Id() == articleId);
        return a is null ? 0 : a.Nombre("stock");
    }

    public async Task<Guid> FournisseurAsync() =>
        (await dir.PostOk("/api/negoce/fournisseurs", new { nom = $"Fournisseur {Lettres()}", telephone = "0522000000" })).Id();

    /// <summary>Déclaration de production (stock de BECOMAR) avec un essai conforme : le lot devient rattachable à une zone.</summary>
    public async Task<JsonNode> LotConformeAsync(Guid articleId, decimal quantite)
    {
        var ligne = (await dir.PostOk("/api/negoce/production/lignes", new { nom = $"Ligne {Lettres()}" })).Id();
        var decl = await dir.PostOk("/api/negoce/production/declarations", new
        {
            date = Aujourdhui, ligneId = ligne, articleId, quantiteBonne = quantite, quantiteRebut = 0m, notes = (string?)null,
        });
        var essai = (await dir.GetOk("/api/negoce/production/types-essais")).AsArray()
            .First(t => t!.Texte("nom").StartsWith("Compression sur éprouvette à 7", StringComparison.Ordinal))!.Id();
        await dir.PostOk($"/api/negoce/production/declarations/{decl.Id()}/essais", new { typeEssaiId = essai, date = Aujourdhui, valeur = 30m, conforme = (bool?)null, notes = (string?)null });
        return decl;
    }

    /// <summary>
    /// Paramétrage des activités pour les tests : l'article lié à l'activité et aucun document exigé aux étapes
    /// (le dépôt d'un document passe par le stockage S3, absent ici).
    /// </summary>
    public async Task ActiviteSansDocumentsAsync(string code, Guid? articleId = null)
    {
        var v = await dir.GetOk("/api/parametres/activites");
        var activites = v["activites"]!.AsArray().Select(a =>
        {
            var copie = a!.DeepClone();
            if (copie.Texte("code") != code) return copie;
            foreach (var e in copie["etapes"]!.AsArray()) e!["documentExige"] = null;
            if (articleId is Guid art)
            {
                var ids = copie["articleIds"]!.AsArray();
                if (!ids.Any(x => x!.GetValue<Guid>() == art)) ids.Add(art);
            }
            return copie;
        }).ToList();
        await dir.PutOk("/api/parametres/activites", new { activites });
    }

    /// <summary>Fait, dans l'ordre, les étapes simples d'une zone d'un projet d'activité, jusqu'à la première étape d'une autre nature.</summary>
    public async Task FaireEtapesSimplesAsync(Guid projetId, int zone = 0)
    {
        for (var i = 0; i < 20; i++)
        {
            var s = await dir.GetOk($"/api/projets/{projetId}/suivi-activite");
            var z = s["zones"]!.AsArray()[zone]!;
            var courante = z["etapes"]!.AsArray().FirstOrDefault(e => e!["courante"]!.GetValue<bool>());
            if (courante is null) return;
            var etape = s["etapes"]!.AsArray().First(e => e!.Id() == courante["etapeId"]!.GetValue<Guid>())!;
            if (etape.Texte("nature") != "simple") return;
            await dir.PostOk($"/api/projets/{projetId}/suivi-activite/{courante["etapeZoneId"]!.GetValue<Guid>()}/faire", new { remarque = (string?)null });
        }
    }

    /// <summary>Numéro d'ordre d'un numéro de pièce « PRE-00012-2026 » : 12.</summary>
    public static int Rang(string numero) => int.Parse(numero.Split('-')[1]);
}
