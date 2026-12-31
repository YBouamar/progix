using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Progix.SharedKernel;

/// <summary>Chaque module dit à quoi se rattachent ses pièces, pour remonter de l'une d'elles à son projet.</summary>
public interface ILienProjet
{
    /// <summary>Genres de pièces que ce module sait remonter ; un contexte de fichiers est un genre, sa cible la pièce.</summary>
    IReadOnlyCollection<string> Genres { get; }

    /// <summary>Pièce au-dessus de celle-ci, jusqu'au genre <see cref="PerimetreIngenieur.Projet"/> ; null si elle n'existe pas ou ne tient à aucun projet.</summary>
    Task<(string Genre, Guid Id)?> RemonterAsync(string genre, Guid id, CancellationToken ct = default);
}

/// <summary>Rattachement d'un ingénieur à un projet, tenu par le module Projets.</summary>
public interface IRattachementProjet
{
    /// <summary>Ingénieur d'étude ou d'exécution en cours, commercial du projet, ou personne qui l'a créé.</summary>
    Task<bool> RattacheAsync(Guid userId, Guid projetId, CancellationToken ct = default);
}

/// <summary>
/// Un ingénieur consulte tout projet, mais ne modifie que les siens (décidé le 2026-12-31). Le contrôle est unique, placé devant toutes les routes :
/// chaque route d'écriture est inscrite ici, soit avec ce qui désigne son projet, soit comme libre avec sa raison. Une route absente lui est refusée.
/// </summary>
public class PerimetreIngenieur(IEnumerable<ILienProjet> liens, IRattachementProjet rattachement)
{
    public const string Refus = "Ce projet est suivi par un autre ingénieur : vous pouvez le consulter, pas le modifier.";

    public const string Projet = "projet";

    /// <summary>Ingénieur et rien d'autre : une autre fonction donne ses propres droits, plus larges. Une fonction créée suit sa fonction de référence.</summary>
    public static bool Restreint(ClaimsPrincipal user) => user.IsInRole(Roles.Ingenieur) && !Roles.All.Any(r => r.Code != Roles.Ingenieur && user.IsInRole(r.Code));

    public async Task<Guid?> ProjetAsync(string genre, Guid id, CancellationToken ct = default)
    {
        // La plus longue chaîne : fichier, rapport, envoi au bureau de contrôle, dalle, projet.
        for (var i = 0; i < 6; i++)
        {
            if (genre == Projet) return id;
            if (liens.FirstOrDefault(l => l.Genres.Contains(genre)) is not { } lien || await lien.RemonterAsync(genre, id, ct) is not { } dessus) return null;
            (genre, id) = dessus;
        }
        return null;
    }

    /// <summary>La personne peut-elle modifier cette pièce ? Une pièce sans projet ne relève pas de cette règle.</summary>
    public async Task<bool> PeutModifierAsync(ClaimsPrincipal user, string genre, Guid id, CancellationToken ct = default) =>
        !Restreint(user) || await ProjetAsync(genre, id, ct) is not Guid projet || await rattachement.RattacheAsync(user.UserId(), projet, ct);
}

/// <summary>Où lire la pièce visée par une route.</summary>
/// <param name="Genre">Genre de la pièce ; null : le corps le donne, dans « contexte ».</param>
/// <param name="Nom">Paramètre de la route, ou propriété du corps JSON.</param>
public sealed record Cible(string? Genre, string Nom, bool Corps = false);

public static partial class RoutesEcriture
{
    private const string P = PerimetreIngenieur.Projet;
    private static Cible[] Projet(string nom = "id") => [new(P, nom)];
    private static Cible[] Dalle(string nom = "did") => [new(P, "id"), new("dalle", nom)];
    private static Cible[] Piece(string genre, string nom = "id") => [new(genre, nom)];
    private static Cible[] Corps(string? genre, string nom) => [new(genre, nom, true)];

    /// <summary>Routes liées à un projet : tous les identifiants cités doivent mener à un projet de l'ingénieur.</summary>
    public static readonly IReadOnlyDictionary<string, Cible[]> Controlees = Table(
        // Fiche du projet
        ("PUT /api/projets/{id}", Projet()), ("PUT /api/projets/{id}/forfait", Projet()), ("PUT /api/projets/{id}/partenaires/{role}", Projet()),
        ("POST /api/projets/{id}/reaffecter", Projet()), ("POST /api/projets/{id}/extraire", Projet()), ("POST /api/projets/{id}/supprimer", Projet()),
        ("POST /api/projets/{id}/restaurer", Projet()), ("POST /api/projets/{id}/bloquer", Projet()), ("POST /api/projets/{id}/debloquer", Projet()),
        ("POST /api/projets/{id}/equipe", Projet()), ("POST /api/projets/{id}/equipe/{aid}/retirer", Projet()),
        ("PUT /api/etudes/projets/{id}/date", Projet()), ("PUT /api/etudes/projets/{id}/ingenieur", Projet()),
        ("POST /api/chantier/projets/{projetId}/chefs", Projet("projetId")), ("POST /api/chantier/projets/{projetId}/chefs/{userId}/retirer", Projet("projetId")),

        // Dalles, ADAPT, fichiers des dalles, remarques
        ("POST /api/projets/{id}/dalles", Projet()), ("POST /api/projets/{id}/dalles/niveaux", Projet()), ("POST /api/projets/{id}/dalles/adapt", Projet()),
        ("PUT /api/projets/{id}/dalles/{did}", Dalle()), ("DELETE /api/projets/{id}/dalles/{did}", Dalle()),
        ("PUT /api/projets/{id}/dalles/{did}/doubler-ancrages", Dalle()), ("POST /api/projets/{id}/dalles/{did}/adapt", Dalle()),
        ("PUT /api/projets/{id}/dalles/{did}/dessinateur", Dalle()), ("PUT /api/projets/{id}/dalles/{did}/conformite", Dalle()),
        ("POST /api/projets/{id}/dalles/{did}/fichiers/valider", Dalle()),
        ("POST /api/projets/{id}/dalles/{did}/fichiers/reprendre", Dalle()), ("POST /api/projets/{id}/dalles/{did}/remarques", Dalle()),

        // Suivi du chantier
        ("POST /api/projets/{id}/forcer-demarrage", Projet()),
        ("POST /api/projets/{id}/dalles/{did}/etapes/{n}/realiser", Dalle()), ("POST /api/projets/{id}/dalles/{did}/etapes/{n}/valider", Dalle()),
        ("POST /api/projets/{id}/dalles/{did}/etapes/{n}/deverrouiller", Dalle()), ("POST /api/projets/{id}/dalles/{did}/etapes/{n}/forcer", Dalle()),
        ("PUT /api/projets/{id}/dalles/{did}/tension", Dalle()), ("PUT /api/projets/{id}/dalles/{did}/injection", Dalle()),
        ("PUT /api/projets/{id}/dalles/{did}/auto-controle", Dalle()), ("POST /api/projets/{id}/dalles/{did}/rapports-ecrasement", Dalle()),
        ("POST /api/projets/{id}/dalles/{did}/versions", Dalle()),
        ("PUT /api/projets/{id}/dalles/{did}/commande", Dalle()), ("POST /api/projets/{id}/dalles/{did}/commande/import", Dalle()),
        ("POST /api/projets/{id}/dalles/{did}/commandes", Dalle()), ("POST /api/projets/{id}/dalles/{did}/commandes/import", Dalle()),
        ("PUT /api/projets/{id}/dalles/{did}/commandes/surface-dalle", Dalle()),
        ("PUT /api/projets/{id}/dalles/{did}/commandes/{cid}", [.. Dalle(), new("commande_usine", "cid")]),
        ("POST /api/projets/{id}/dalles/{did}/commandes/{cid}/etat", [.. Dalle(), new("commande_usine", "cid")]),
        ("POST /api/logistique/receptions/{dalleId}", Piece("dalle", "dalleId")), ("POST /api/logistique/commandes/{commandeId}/etat", Piece("commande_usine", "commandeId")),
        ("POST /api/dalles/{did}/fiches/{type}/signer", Piece("dalle", "did")),

        // Exécution et bureau de contrôle
        ("POST /api/execution/{dalleId}/dessinateurs", Piece("dalle", "dalleId")), ("POST /api/execution/{dalleId}/dessinateurs/{userId}/retirer", Piece("dalle", "dalleId")),
        ("PUT /api/execution/{dalleId}/prevue", Piece("dalle", "dalleId")), ("POST /api/execution/{dalleId}/dossiers", Piece("dalle", "dalleId")),
        ("POST /api/execution/dossiers/{id}/terminer", Piece("plan_execution")), ("POST /api/execution/dossiers/{id}/rouvrir", Piece("plan_execution")),
        ("POST /api/execution/dossiers/{id}/arreter", Piece("plan_execution")), ("POST /api/execution/dossiers/{id}/reprendre", Piece("plan_execution")),
        ("POST /api/projets/{id}/plans/approuver", Projet()), ("POST /api/projets/{id}/plans/valider", Projet()), ("POST /api/projets/{id}/plans/renvoyer", Projet()),
        ("POST /api/projets/{id}/envois-bct", Projet()), ("POST /api/projets/{id}/envois-bct/reponse", Projet()),
        ("POST /api/projets/{id}/envois-bct/{eid}/annuler", [.. Projet(), new("envoi_bct", "eid")]),
        ("POST /api/projets/{id}/bordereau-bct", Projet()), ("POST /api/projets/{id}/bordereau-bct/{cid}/signer", [.. Projet(), new("courrier", "cid")]),

        // Devis et pré-exécution
        ("POST /api/devis", Corps(P, "projetId")),
        ("PUT /api/devis/{id}", Piece("devis")), ("DELETE /api/devis/{id}", Piece("devis")), ("POST /api/devis/{id}/adapt", Piece("devis")), ("POST /api/devis/{id}/pttotal", Piece("devis")),
        ("POST /api/devis/{id}/import", Piece("devis")), ("POST /api/devis/{id}/signer", Piece("devis")), ("POST /api/devis/{id}/envoyer", Piece("devis")),
        ("POST /api/devis/{id}/relecture", Piece("devis")), ("POST /api/devis/{id}/valider", Piece("devis")), ("POST /api/devis/{id}/annuler", Piece("devis")),
        ("POST /api/devis/{id}/dupliquer", Piece("devis")), ("POST /api/devis/{id}/nouvelle-version", Piece("devis")),
        ("POST /api/devis/projet/{projetId}/comparaison/motifs", Projet("projetId")), ("POST /api/devis/projet/{projetId}/comparaison/depassements/valider", Projet("projetId")),
        ("POST /api/devis/projet/{projetId}/pre-execution", Projet("projetId")), ("PUT /api/devis/projet/{projetId}/pre-execution", Projet("projetId")),
        ("POST /api/devis/projet/{projetId}/pre-execution/adapt", Projet("projetId")), ("POST /api/devis/projet/{projetId}/pre-execution/pttotal", Projet("projetId")), ("POST /api/devis/projet/{projetId}/pre-execution/import", Projet("projetId")),
        ("POST /api/devis/projet/{projetId}/pre-execution/valider", Projet("projetId")), ("POST /api/devis/projet/{projetId}/pre-execution/rouvrir", Projet("projetId")),

        // Contrats, courriers, livraisons, factures, encaissements, dépenses du projet
        ("POST /api/projets/{id}/contrats", Projet()), ("POST /api/contrats/{id}/signer", Piece("contrat")), ("POST /api/contrats/{id}/annuler", Piece("contrat")),
        ("POST /api/contrats/{id}/statut", Piece("contrat")),
        ("POST /api/projets/{id}/courriers", Projet()), ("POST /api/courriers/{id}/signer", Piece("courrier")), ("POST /api/courriers/{id}/annuler", Piece("courrier")),
        ("POST /api/livraisons", Corps(P, "projetId")), ("POST /api/livraisons/{id}/signer", Piece("livraison")),
        ("POST /api/factures", Corps(P, "projetId")), ("POST /api/factures/{id}/numeroter", Piece("facture")), ("POST /api/factures/{id}/signer", Piece("facture")),
        ("POST /api/factures/{id}/avoirs", Piece("facture")), ("POST /api/avoirs/{id}/annuler", Piece("avoir")), ("POST /api/avoirs/{id}/numeroter", Piece("avoir")),
        ("POST /api/avoirs/{id}/signer", Piece("avoir")),
        ("POST /api/projets/{id}/paiements", Projet()), ("POST /api/projets/{id}/remboursements", Projet()),
        ("POST /api/encaissements/{id}/annuler", Piece("encaissement")), ("POST /api/encaissements/{id}/retour-impaye", Piece("encaissement")),
        ("POST /api/projets/{id}/depenses", Projet()), ("POST /api/depenses/{id}/annuler", Piece("depense")),

        // Fichiers : dépôt, suite d'un dépôt et retrait
        ("POST /api/fichiers/envois", Corps(null, "cibleId")), ("PUT /api/fichiers/envois/{id}/morceaux/{numero}", Piece("fichier")),
        ("POST /api/fichiers/envois/{id}/terminer", Piece("fichier")), ("DELETE /api/fichiers/{id}", Piece("fichier")));

    private const string Compte = "Compte de la personne ou administration : aucun projet.";
    private const string Fiches = "Fiche de client ou de partenaire : aucun projet.";
    private const string Messages = "Messagerie, lecture et marquage lu : ouverts à tous.";
    private const string Taches = "Tâches : ouvertes à tous.";
    private const string Planning = "Planning des demandes : ses propres règles.";
    private const string Parametres = "Réglage de l'application ou liste commune : aucun projet.";

    /// <summary>Routes d'écriture laissées à l'ingénieur quel que soit le projet, avec la raison.</summary>
    public static readonly IReadOnlyDictionary<string, string> Libres = new Dictionary<string, string[]>
    {
        ["Créer un projet : son créateur en devient rattaché."] = ["POST /api/projets"],
        [Compte] = ["POST /api/auth/login", "POST /api/auth/logout", "POST /api/auth/change-password", "PUT /api/auth/me", "POST /api/users", "PUT /api/users/{id}",
            "POST /api/users/{id}/reset-password", "POST /api/users/{id}/restaurer", "POST /api/habilitations", "PUT /api/habilitations/{code}", "DELETE /api/habilitations/{code}",
            "POST /api/personnel", "POST /api/commerciaux", "PUT /api/commerciaux/{id}", "DELETE /api/commerciaux/{id}"],
        [Fiches] = ["POST /api/partenaires", "PUT /api/partenaires/{id}", "POST /api/partenaires/{id}/archive", "POST /api/partenaires/{id}/supprimer",
            "POST /api/partenaires/{id}/restaurer", "POST /api/partenaires/{id}/verifier", "POST /api/partenaires/import", "POST /api/partenaires/import-word",
            "POST /api/partenaires/import-word/enregistrer", "POST /api/partenaires/informations/liens", "POST /api/partenaires/informations/liens/{id}/annuler",
            "POST /api/partenaires/informations/receptions/{id}/ecarter", "POST /api/partenaires/informations/receptions/{id}/propositions/{proposition}",
            "POST /api/partenaires/informations/receptions/{id}/rattacher", "POST /api/public/informations/ouvrir", "POST /api/public/informations/envoyer"],
        [Messages] = ["POST /api/projets/{id}/remarques", "PUT /api/projets/{id}/remarques/{rid}", "DELETE /api/projets/{id}/remarques/{rid}", "POST /api/messagerie/{id}/lu",
            "POST /api/conversations", "POST /api/conversations/depots", "POST /api/conversations/directes/{userId}/messages", "POST /api/conversations/{id}/messages",
            "DELETE /api/conversations/{id}/messages/{mid}", "POST /api/conversations/{id}/lue", "PUT /api/conversations/{id}/sourdine", "PUT /api/conversations/{id}/nom",
            "POST /api/conversations/{id}/participants", "DELETE /api/conversations/{id}/participants/{userId}", "POST /api/conversations/{id}/quitter"],
        [Taches] = ["POST /api/taches", "PUT /api/taches/{id}", "POST /api/taches/{id}/etat", "POST /api/taches/{id}/annuler-realisation",
            "POST /api/taches/{id}/commentaires", "POST /api/taches/{id}/lue"],
        [Planning] = ["POST /api/planning", "PUT /api/planning/{id}", "PUT /api/planning/{id}/affectation", "PUT /api/planning/{id}/date-limite", "POST /api/planning/{id}/annuler",
            "POST /api/planning/{id}/retablir", "POST /api/planning/{id}/commencer", "POST /api/planning/{id}/envoyer", "POST /api/planning/{id}/annuler-envoi",
            "POST /api/planning/{id}/valider", "POST /api/planning/{id}/annuler-validation", "POST /api/planning/{id}/projet", "POST /api/planning/etiquettes",
            "PUT /api/planning/etiquettes/{id}", "DELETE /api/planning/etiquettes/{id}", "PUT /api/planning/{id}/etiquettes/{etiquetteId}",
            "DELETE /api/planning/{id}/etiquettes/{etiquetteId}"],
        [Parametres] = ["PUT /api/parametres/accessoires", "PUT /api/parametres/categories-depense", "PUT /api/parametres/coulis", "PUT /api/parametres/devis",
            "PUT /api/parametres/forfaits", "PUT /api/parametres/niveaux", "PUT /api/parametres/tension", "PUT /api/parametres/types-construction",
            "DELETE /api/parametres/types-construction/{code}", "PUT /api/parametres/entites/{code}", "POST /api/parametres/entites/{code}/logo",
            "DELETE /api/parametres/entites/{code}/logo", "PUT /api/statistiques/performance/dessinateurs/evaluation/parametres",
            "POST /api/chantier/regions", "PUT /api/chantier/regions/{rid}", "PUT /api/chantier/regions/{rid}/membres", "DELETE /api/chantier/regions/{rid}"],
        ["Dépense de l'entité et stock de l'usine : aucun projet."] = ["POST /api/depenses", "PUT /api/logistique/stock/articles", "POST /api/logistique/stock/mouvements"],
    }.SelectMany(g => g.Value.Select(route => (route, g.Key))).ToDictionary(x => x.route, x => x.Key);

    private static Dictionary<string, Cible[]> Table(params (string Route, Cible[] Cibles)[] routes) => routes.ToDictionary(r => r.Route, r => r.Cibles);

    [GeneratedRegex(@":\w+")]
    private static partial Regex Contrainte();

    /// <summary>Clé d'une route : méthode et chemin, sans contrainte de type ni barre finale.</summary>
    public static string Cle(string methode, string chemin) => $"{methode} {Contrainte().Replace(chemin, "").TrimEnd('/')}";
}

public static class PerimetreIngenieurMiddleware
{
    /// <summary>Contrôle unique des écritures d'un ingénieur, après l'authentification.</summary>
    public static IApplicationBuilder UsePerimetreIngenieur(this IApplicationBuilder app) => app.Use(async (http, suite) =>
    {
        var m = http.Request.Method;
        if (!(HttpMethods.IsGet(m) || HttpMethods.IsHead(m) || HttpMethods.IsOptions(m))
            && http.User.Identity?.IsAuthenticated == true && PerimetreIngenieur.Restreint(http.User)
            && http.GetEndpoint() is RouteEndpoint route && !await AutoriseAsync(http, RoutesEcriture.Cle(m, route.RoutePattern.RawText!)))
        {
            http.Response.StatusCode = StatusCodes.Status403Forbidden;
            await http.Response.WriteAsJsonAsync(new { message = PerimetreIngenieur.Refus }, http.RequestAborted);
            return;
        }
        await suite();
    });

    private static async Task<bool> AutoriseAsync(HttpContext http, string cle)
    {
        if (RoutesEcriture.Libres.ContainsKey(cle)) return true;
        // Route inscrite nulle part : refusée, pour qu'un oubli ne laisse rien ouvert.
        if (!RoutesEcriture.Controlees.TryGetValue(cle, out var cibles)) return false;
        var perimetre = http.RequestServices.GetRequiredService<PerimetreIngenieur>();
        JsonElement? corps = cibles.Any(c => c.Corps) ? await CorpsAsync(http) : null;
        foreach (var c in cibles)
        {
            // Une propriété répétée, sous n'importe quelle casse : toutes les valeurs sont vérifiées, la lecture de la route n'en retient qu'une.
            var genres = c.Genre is null ? Textes(corps, "contexte") : [c.Genre];
            var ids = c.Corps ? Textes(corps, c.Nom) : [http.Request.RouteValues[c.Nom]?.ToString() ?? ""];
            foreach (var genre in genres)
                foreach (var texte in ids)
                    if (Guid.TryParse(texte, out var id) && !await perimetre.PeutModifierAsync(http.User, genre, id, http.RequestAborted)) return false;
        }
        return true;
    }

    private static async Task<JsonElement?> CorpsAsync(HttpContext http)
    {
        if (!http.Request.HasJsonContentType()) return null;
        http.Request.EnableBuffering();
        try { return await http.Request.ReadFromJsonAsync<JsonElement>(http.RequestAborted); }
        // Corps illisible : la route le refusera elle-même.
        catch (JsonException) { return null; }
        finally { http.Request.Body.Position = 0; }
    }

    private static string[] Textes(JsonElement? corps, string nom) =>
        corps is { ValueKind: JsonValueKind.Object } objet
            ? objet.EnumerateObject().Where(p => p.NameEquals(nom) || string.Equals(p.Name, nom, StringComparison.OrdinalIgnoreCase))
                .Where(p => p.Value.ValueKind == JsonValueKind.String).Select(p => p.Value.GetString()!).ToArray()
            : [];
}
