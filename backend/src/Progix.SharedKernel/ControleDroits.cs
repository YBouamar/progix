using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Progix.SharedKernel;

/// <summary>
/// Contrôle des accès par fonctionnalité : chaque requête de l'API relève d'une fonctionnalité du catalogue,
/// d'après son chemin et sa méthode, et la fonction de la personne doit y avoir le niveau requis.
/// Les actions ponctuelles (valider, annuler, affecter...) sont en plus contrôlées par leur propre point d'accès.
/// </summary>
public static class ControleDroits
{
    private const string Guid36 = "[0-9a-fA-F-]{36}";

    /// <param name="EcrituresSeulement">En lecture, la règle est ignorée : la liste se lit partout (formulaires), seule sa modification dépend de la fonctionnalité.</param>
    private sealed record Regle(Regex Chemin, string Fonctionnalite, bool EcrituresSeulement = false);

    private static Regle R(string motif, string fonctionnalite, bool ecrituresSeulement = false) =>
        new(new Regex(motif, RegexOptions.Compiled), fonctionnalite, ecrituresSeulement);

    // Du plus précis au plus général. Les familles absentes (authentification, fichiers, tableaux de bord, documents signés par
    // identifiant) ne dépendent pas d'une fonctionnalité : leurs propres règles s'appliquent.
    private static readonly Regle[] Regles =
    [
        R($@"^/api/projets(/{Guid36})?/?$", Droits.ProjetsFiche, true),
        R($@"^/api/projets/{Guid36}/dalles(/{Guid36}|/niveaux)?/?$", Droits.Dalles, true),
        R($@"^/api/(projets/{Guid36}/contrats|contrats)(/|$)", Droits.Contrats),
        R($@"^/api/(projets/{Guid36}/courriers|courriers)(/|$)", Droits.Courriers),
        R($@"^/api/projets/{Guid36}/(paiements|remboursements|especes)(/|$)", Droits.Paiements),
        R($@"^/api/projets/{Guid36}/depenses(/|$)", Droits.Depenses),
        R(@"^/api/parametres/types-construction(/|$)", Droits.TypesConstruction, true),
        R($@"^/api/(parametres/forfaits|projets/{Guid36}/forfait)(/|$)", Droits.Forfaits, true),
        R(@"^/api/commerciaux(/|$)", Droits.Commerciaux, true),
        R(@"^/api/pre-execution(/|$)", Droits.PreExecution),
        // Ventes directes, achats et stock : du plus précis au plus général.
        R($@"^/api/negoce/achats/{Guid36}/receptions(/|$)", Droits.NegoceReceptions),
        R($@"^/api/negoce/achats/{Guid36}/(paiements|factures)(/|$)", Droits.NegocePaiementsFournisseurs),
        R(@"^/api/negoce/prix-achat(/|$)", Droits.NegocePrixAchat),
        R(@"^/api/negoce/(articles|categories|unites)(/|$)", Droits.NegoceArticles),
        R(@"^/api/negoce/groupes(/|$)", Droits.NegoceGroupes),
        R(@"^/api/negoce/(devis|commandes)(/|$)", Droits.NegoceDevis),
        R(@"^/api/negoce/livraisons(/|$)", Droits.NegoceLivraisons),
        R(@"^/api/negoce/(factures|avoirs|encaissements)(/|$)", Droits.NegoceFactures),
        R(@"^/api/negoce/fournisseurs(/|$)", Droits.NegoceFournisseurs),
        R(@"^/api/negoce/achats(/|$)", Droits.NegoceAchats),
        R(@"^/api/negoce/(stock|mouvements)(/|$)", Droits.NegoceStock),
        R(@"^/api/negoce/production/lignes(/|$)", Droits.ProductionLignes, true),
        R(@"^/api/negoce/production/types-essais(/|$)", Droits.ProductionTypesEssais, true),
        R($@"^/api/negoce/production/(declarations/{Guid36}/)?essais(/|$)", Droits.ProductionEssais),
        R(@"^/api/negoce/production(/|$)", Droits.ProductionDeclarations),
        // Tout autre point d'accès du négoce (tableau de bord compris) reste fermé aux fonctions sans accès au catalogue.
        R(@"^/api/negoce(/|$)", Droits.NegoceArticles),
        R(@"^/api/planning(/|$)", Droits.Planning),
        R(@"^/api/devis(/|$)", Droits.Devis),
        R(@"^/api/partenaires(/|$)", Droits.Clients),
        R(@"^/api/livraisons(/|$)", Droits.Livraisons),
        R(@"^/api/(factures|avoirs)(/|$)", Droits.Factures),
        R(@"^/api/encaissements(/|$)", Droits.Paiements),
        R(@"^/api/tresorerie(/|$)", Droits.Tresorerie),
        R(@"^/api/etudes(/|$)", Droits.Etudes),
        R(@"^/api/execution(/|$)", Droits.Execution),
        R(@"^/api/chantier(/|$)", Droits.Chantier),
        R(@"^/api/logistique(/|$)", Droits.Logistique),
        R(@"^/api/repartition/ingenieurs(/|$)", Droits.ChargeIngenieurs),
        R(@"^/api/statistiques/performance/dessinateurs(/|$)", Droits.PerformanceDessinateurs),
        R(@"^/api/statistiques/performance/ingenieurs(/|$)", Droits.PerformanceIngenieurs),
        R(@"^/api/parametres/niveaux(/|$)", Droits.Niveaux, true),
        R(@"^/api/parametres/tension(/|$)", Droits.ParametresTension, true),
        R(@"^/api/parametres/entites(/|$)", Droits.Entites, true),
        R(@"^/api/parametres/devis(/|$)", Droits.DevisParametres, true),
        R(@"^/api/parametres/activites(/|$)", Droits.Activites, true),
        R(@"^/api/parametres(/|$)", Droits.Parametrage, true),
        R(@"^/api/projets(/|$)", Droits.Projets),
        // Synthèse (décidée le 2026-12-17) : états de consultation et d'impression.
        R(@"^/api/synthese(/|$)", Droits.Synthese),
    ];

    /// <summary>Niveau qu'exige une méthode HTTP, ramené au plus haut niveau de la fonctionnalité.</summary>
    public static int Requis(string methode, string fonctionnalite)
    {
        var demande = HttpMethods.IsGet(methode) || HttpMethods.IsHead(methode) || HttpMethods.IsOptions(methode) ? Droits.Consultation
            : HttpMethods.IsDelete(methode) ? Droits.Suppression : Droits.Modification;
        return Math.Min(demande, Droits.Trouver(fonctionnalite)?.Maximum ?? Droits.Consultation);
    }

    /// <summary>Fonctionnalité et niveau exigés par une requête, ou null si la requête ne dépend d'aucune fonctionnalité.</summary>
    public static (string Fonctionnalite, int Requis)? Resoudre(string methode, string chemin)
    {
        var lecture = HttpMethods.IsGet(methode) || HttpMethods.IsHead(methode) || HttpMethods.IsOptions(methode);
        foreach (var r in Regles)
        {
            if (!r.Chemin.IsMatch(chemin)) continue;
            if (lecture && r.EcrituresSeulement) continue;
            return (r.Fonctionnalite, Requis(methode, r.Fonctionnalite));
        }
        return null;
    }

    // Suivi d'une dalle : ces points d'accès du projet servent aussi le suivi des chantiers.
    private static readonly Regex SuiviDeChantier = new(
        @"^/api/projets/[0-9a-fA-F-]{36}/dalles/[0-9a-fA-F-]{36}/(etapes|tension|commandes?|injection|auto-controle|rapports-ecrasement|versions)(/|$)", RegexOptions.Compiled);

    // Fabrication des zones des autres activités (lot 4) : la production y accède sans avoir les projets, ordre de fabrication imprimable compris.
    private static readonly Regex SuiviFabrication = new(
        @"^/api/projets/[0-9a-fA-F-]{36}/suivi-activite(/lots-disponibles|/zones/[0-9a-fA-F-]{36}/(besoins|pdf|lots(/[0-9a-fA-F-]{36})?))?/?$", RegexOptions.Compiled);

    /// <summary>Vrai si la production ouvre cette requête du projet (fabrication des zones) à qui n'a pas les projets.</summary>
    public static bool EstSuiviFabrication(string chemin) => SuiviFabrication.IsMatch(chemin);

    private static readonly Regex DansUnProjet = new(@"^/api/(projets|messagerie)/(?<projet>[0-9a-fA-F-]{36})(/|$)", RegexOptions.Compiled);

    /// <summary>Vrai si le suivi des chantiers ouvre cette requête du projet à qui n'a pas les projets.</summary>
    public static bool EstSuiviDeChantier(string chemin) => SuiviDeChantier.IsMatch(chemin);

    /// <summary>Projet visé par une requête de l'API, s'il y en a un dans le chemin (fiche du projet, ou lecture de sa messagerie).</summary>
    public static Guid? ProjetVise(string chemin) =>
        DansUnProjet.Match(chemin) is { Success: true } m && Guid.TryParse(m.Groups["projet"].Value, out var id) ? id : null;

    // Pièce ouverte par son identifiant : la famille est faite des segments qui précèdent le premier identifiant du chemin
    // (« /api/factures/{id}/pdf » : factures ; « /api/negoce/achats/{id}/paiements » : negoce/achats).
    private static readonly Regex DansUnePiece = new(@"^/api/(?<famille>[a-z-]+(?:/[a-z-]+)*?)/(?<id>[0-9a-fA-F-]{36})(/|$)", RegexOptions.Compiled);

    /// <summary>Famille de chemins et identifiant de la pièce visée par une requête de l'API, s'il y en a une dans le chemin.</summary>
    public static (string Famille, Guid Id)? PieceVisee(string chemin) =>
        DansUnePiece.Match(chemin) is { Success: true } m && Guid.TryParse(m.Groups["id"].Value, out var id) ? (m.Groups["famille"].Value, id) : null;

    /// <summary>Projet désigné par le paramètre « projetId » de la requête (situation, préparation de facture, dalles à livrer...).</summary>
    public static Guid? ProjetDemande(IQueryCollection parametres) =>
        parametres.TryGetValue("projetId", out var v) && Guid.TryParse(v.ToString(), out var id) ? id : null;

    /// <summary>
    /// Vrai si la pièce doit rester cachée à la personne : elle est limitée à une société et la pièce est de l'autre.
    /// Une pièce introuvable (société inconnue) n'est pas cachée : le point d'accès répond lui-même qu'elle n'existe pas.
    /// </summary>
    public static bool PieceCachee(ClaimsPrincipal user, string? entitePiece) => entitePiece is not null && !user.VoitEntite(entitePiece);

    /// <summary>Message du refus, prêt à afficher.</summary>
    public static string Refus(string fonctionnalite, int niveau, int requis)
    {
        var label = Droits.Trouver(fonctionnalite)?.Label ?? fonctionnalite;
        return niveau == Droits.Aucun ? $"Votre fonction n'a pas accès à « {label} »."
            : requis >= Droits.Suppression ? $"Votre fonction ne permet pas de supprimer dans « {label} »."
            : $"Votre fonction permet seulement de consulter « {label} ».";
    }

    private static Task Refuser(HttpContext http, string message)
    {
        http.Response.StatusCode = StatusCodes.Status403Forbidden;
        return http.Response.WriteAsJsonAsync(new { message }, http.RequestAborted);
    }

    /// <summary>Refus d'une écriture dans un projet par un commercial limité à son portefeuille (décidé le 2026-12-14).</summary>
    public const string RefusEcritureCommercial = "En tant que commercial, vous consultez les projets qui vous concernent sans pouvoir les modifier.";

    /// <summary>Refus d'un projet qui ne concerne pas le commercial (ni son commercial, ni un client de son portefeuille).</summary>
    public const string RefusProjetCommercial = "Ce projet ne vous concerne pas : vous n'en êtes pas le commercial et son client n'est pas dans votre portefeuille.";

    // Projets, chantier et technique : familles qu'un commercial limité à son portefeuille ne fait que consulter (décidé le 2026-12-14).
    // Les fichiers des projets sont contrôlés par leur point d'accès, qui connaît le projet de la cible.
    private static readonly Regex FamillesProjet = new(
        @"^/api/(projets|chantier|interventions|etudes|execution|pre-execution|repartition|charge|fabrication|logistique)(/|$)", RegexOptions.Compiled);

    /// <summary>Vrai si la requête touche aux projets, au chantier ou à la technique (familles fermées en écriture au commercial limité).</summary>
    public static bool EstFamilleProjet(string chemin) => FamillesProjet.IsMatch(chemin);

    // Lien de saisie d'un client (décidé le 2026-12-23) : ces deux points d'accès ignorent toute session et se protègent eux-mêmes. Rien d'autre sous
    // /api/public n'échappe au contrôle.
    private static readonly Regex SaisieAnonyme = new(@"\A/api/public/informations/(ouvrir|envoyer)/?\z", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Vrai pour les deux points d'accès anonymes du lien de saisie : la fonction, la société et le portefeuille d'une session ouverte n'y comptent pas.</summary>
    public static bool EstSaisieAnonyme(string chemin) => SaisieAnonyme.IsMatch(chemin);

    /// <summary>Contrôle chaque requête authentifiée de l'API.</summary>
    public static IApplicationBuilder UseControleDroits(this IApplicationBuilder app) => app.Use(async (http, suite) =>
    {
        var user = http.User;
        var chemin = http.Request.Path.Value ?? "";
        if (EstSaisieAnonyme(chemin)) { await suite(); return; }
        // Commercial limité à son portefeuille (décidé le 2026-12-14) : les projets en consultation seulement, quel que soit le réglage de sa fonction.
        if (user.Identity?.IsAuthenticated == true && user.CommercialLimite() && EstFamilleProjet(chemin)
            && !(HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || HttpMethods.IsOptions(http.Request.Method)))
        {
            await Refuser(http, RefusEcritureCommercial);
            return;
        }
        if (user.Identity?.IsAuthenticated == true && Resoudre(http.Request.Method, chemin) is { } r && !user.Peut(r.Fonctionnalite, r.Requis))
        {
            // Le suivi des chantiers ouvre le suivi des dalles à qui n'a pas les projets.
            var requisChantier = Requis(http.Request.Method, Droits.Chantier);
            var requisProduction = Requis(http.Request.Method, Droits.ProductionDeclarations);
            if (!(r.Fonctionnalite == Droits.Projets && EstSuiviDeChantier(chemin) && user.Peut(Droits.Chantier, requisChantier))
                && !(r.Fonctionnalite == Droits.Projets && EstSuiviFabrication(chemin) && user.Peut(Droits.ProductionDeclarations, requisProduction)))
            {
                await Refuser(http, Refus(r.Fonctionnalite, user.Niveau(r.Fonctionnalite), r.Requis));
                return;
            }
        }
        // Personne d'une seule société (décidé le 2026-12-12) : toute liste filtrée par société ne montre que la sienne,
        // et un projet de l'autre société lui est fermé.
        if (user.Identity?.IsAuthenticated == true && user.EntiteImposee() is { } entite)
        {
            var parametres = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(http.Request.QueryString.Value);
            parametres["entite"] = entite;
            http.Request.QueryString = Microsoft.AspNetCore.Http.QueryString.Create(parametres);
            if ((ProjetVise(chemin) ?? ProjetDemande(http.Request.Query)) is { } pid
                && await http.RequestServices.GetRequiredService<IProjetsLookup>().ProjetAsync(pid, ct: http.RequestAborted) is { } p && p.Entite != entite)
            {
                await Refuser(http, RefusEntite.MessageProjet(p.Entite, entite));
                return;
            }
            // Une pièce de l'autre société ouverte par son identifiant (fiche, PDF, modification, action) répond comme une pièce inexistante,
            // comme le refus de créer un devis sur un projet de l'autre société.
            if (PieceVisee(chemin) is { } piece)
                foreach (var source in http.RequestServices.GetServices<IEntitesPieces>())
                {
                    if (await source.EntiteAsync(piece.Famille, piece.Id, http.RequestAborted) is not { } entitePiece) continue;
                    if (PieceCachee(user, entitePiece))
                    {
                        http.Response.StatusCode = StatusCodes.Status404NotFound;
                        return;
                    }
                    break;
                }
        }
        // Un commercial limité à son portefeuille n'entre que dans les projets qui le concernent (décidé le 2026-12-14).
        if (user.Identity?.IsAuthenticated == true && user.CommercialLimite())
        {
            var vise = ProjetVise(chemin) ?? (EstFamilleProjet(chemin) ? ProjetDemande(http.Request.Query) : null);
            if (vise is { } pid && !await http.RequestServices.GetRequiredService<IProjetsLookup>().ConcerneCommercialAsync(pid, user.UserId(), http.RequestAborted))
            {
                await Refuser(http, RefusProjetCommercial);
                return;
            }
        }
        // Sans les projets, une personne limitée à ses affectations n'entre dans un projet que si elle y suit le chantier.
        else if (user.Identity?.IsAuthenticated == true && !user.Peut(Droits.Projets) && user.SeulementAffectations() && ProjetVise(chemin) is { } projet
            && !await http.RequestServices.GetRequiredService<IProjetsLookup>().AccesChantierAsync(projet, user.UserId(), http.RequestAborted))
        {
            await Refuser(http, "Vous n'êtes pas affecté à ce chantier.");
            return;
        }
        await suite();
    });

    /// <summary>Message d'un refus sans explication (politique, rôle ou refus direct d'un point d'accès).</summary>
    public const string RefusParDefaut = "Votre fonction ne permet pas d'effectuer cette action.";

    /// <summary>
    /// Tout refus 403 de l'API porte un corps { message } prêt à afficher : les refus par politique ou par rôle d'ASP.NET
    /// et les « Forbid » des points d'accès n'écrivent rien ; les refus qui ont déjà leur message (contrôle des droits,
    /// société imposée) sont laissés tels quels. À placer avant l'authentification pour couvrir toute la chaîne.
    /// </summary>
    public static IApplicationBuilder UseRefusAvecMessage(this IApplicationBuilder app) => app.Use(async (http, suite) =>
    {
        await suite();
        if (http.Response.StatusCode == StatusCodes.Status403Forbidden && !http.Response.HasStarted && http.Response.ContentLength is null or 0
            && string.IsNullOrEmpty(http.Response.ContentType) && http.Request.Path.StartsWithSegments("/api"))
            await http.Response.WriteAsJsonAsync(new { message = RefusParDefaut }, http.RequestAborted);
    });

    /// <summary>Point d'accès réservé à un niveau sur une fonctionnalité (en plus du contrôle par chemin).</summary>
    public static TBuilder Exige<TBuilder>(this TBuilder b, string fonctionnalite, int niveau = Droits.Consultation) where TBuilder : IEndpointConventionBuilder =>
        b.AddEndpointFilter(async (ctx, suite) =>
        {
            var u = ctx.HttpContext.User;
            return u.Peut(fonctionnalite, niveau) ? await suite(ctx)
                : Results.Json(new { message = Refus(fonctionnalite, u.Niveau(fonctionnalite), niveau) }, statusCode: StatusCodes.Status403Forbidden);
        });

    /// <summary>Point d'accès ouvert à qui remplit la condition (plusieurs fonctionnalités possibles).</summary>
    public static TBuilder Exige<TBuilder>(this TBuilder b, Func<ClaimsPrincipal, bool> condition, string message) where TBuilder : IEndpointConventionBuilder =>
        b.AddEndpointFilter(async (ctx, suite) => condition(ctx.HttpContext.User) ? await suite(ctx)
            : Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden));
}
