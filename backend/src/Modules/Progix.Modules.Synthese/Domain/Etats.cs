using Progix.SharedKernel;

namespace Progix.Modules.Synthese.Domain;

/// <summary>Types de colonne d'un état : ils règlent l'alignement, le format à l'écran, dans le PDF et dans Excel.</summary>
public static class TypesColonne
{
    public const string Texte = "texte", Montant = "montant", Nombre = "nombre", Entier = "entier", Surface = "surface", Date = "date",
        Pourcentage = "pourcentage", Jours = "jours", Entite = "entite";

    public static bool Numerique(string type) => type is Montant or Nombre or Entier or Surface or Pourcentage or Jours;
}

/// <param name="Largeur">Largeur relative dans le PDF.</param>
/// <param name="Total">La colonne a sa somme dans la ligne de total.</param>
public sealed record ColonneEtat(string Cle, string Titre, string Type = TypesColonne.Texte, double Largeur = 1, bool Total = false);

/// <param name="Valeurs">Valeur de chaque colonne : texte, decimal, int, DateOnly ou null.</param>
/// <param name="Lien">Page de PROGIX ouverte depuis la ligne (fiche projet...), facultative.</param>
/// <param name="Entite">Société de la ligne, pour son liseré.</param>
public sealed record LigneEtat(IReadOnlyDictionary<string, object?> Valeurs, string? Lien = null, string? Entite = null);

public sealed record SectionEtat(string? Titre, IReadOnlyList<ColonneEtat> Colonnes, IReadOnlyList<LigneEtat> Lignes, string Vide = "Aucune ligne.")
{
    /// <summary>Somme des colonnes à total, sur toutes les lignes.</summary>
    public IReadOnlyDictionary<string, decimal> Totaux => Colonnes.Where(c => c.Total)
        .ToDictionary(c => c.Cle, c => Lignes.Sum(l => Calculs.EnDecimal(l.Valeurs.GetValueOrDefault(c.Cle))));
}

/// <param name="Type">Type de colonne de la valeur (montant, entier, pourcentage...).</param>
/// <param name="Alerte">Valeur à signaler (retard, impayé).</param>
public sealed record IndicateurEtat(string Libelle, string Type, decimal? Valeur, bool Alerte = false);

/// <summary>État calculé, prêt pour l'écran, le PDF et Excel.</summary>
/// <param name="Filtres">Filtres appliqués, en clair (« Société : BECOMAR », « Du 01/01/2026 au 17/12/2026 »).</param>
public sealed record EtatSynthese(string Code, string Titre, string Theme, string? Entite, IReadOnlyList<string> Filtres, bool Paysage,
    IReadOnlyList<IndicateurEtat> Indicateurs, IReadOnlyList<SectionEtat> Sections);

/// <summary>Liste de choix propre à un état (statut, mode, regroupement...), passée dans le paramètre « choix ».</summary>
public sealed record ChoixFiltre(string Libelle, IReadOnlyList<KeyValuePair<string, string>> Options, string? Defaut = null);

/// <param name="Filtres">Filtres communs proposés : periode, entite, client, projet, commercial.</param>
/// <param name="Requis">Filtre sans lequel l'état ne se calcule pas (client ou projet d'une fiche).</param>
public sealed record DefinitionEtat(string Code, string Theme, string Titre, string Description, string[] Filtres, bool Paysage = false, ChoixFiltre? Choix = null,
    string? Requis = null);

/// <summary>Filtres demandés pour un état (paramètres de la requête).</summary>
public sealed record FiltresEtat(DateOnly? Du = null, DateOnly? Au = null, string? Entite = null, Guid? Client = null, Guid? Projet = null,
    Guid? Commercial = null, string? Choix = null, string? Tri = null, bool Desc = false);

/// <summary>Catalogue des états de synthèse, rangés par thème (décidé le 2026-12-17).</summary>
public static class CatalogueEtats
{
    public const string ThemeClients = "Clients et projets", ThemeFacturation = "Facturation et règlements", ThemeCommercial = "Commercial",
        ThemeExecution = "Exécution";

    public static readonly string[] Themes = [ThemeClients, ThemeFacturation, ThemeCommercial, ThemeExecution];

    private const string P = "periode", E = "entite", C = "client", Pr = "projet", Co = "commercial";

    private static KeyValuePair<string, string> O(string code, string libelle) => new(code, libelle);

    private static readonly ChoixFiltre Statuts = new("Statut", [O("cree", "Créé"), O("etude", "En étude"), O("realisation", "En réalisation"), O("termine", "Terminé")]);

    public static readonly IReadOnlyList<DefinitionEtat> Tous =
    [
        new("fiche-client", ThemeClients, "Fiche de synthèse d'un client",
            "Tout ce qui concerne un client sur une page : projets, situation financière, factures non réglées, livré non facturé, règlements, impayés et devis.",
            [C, E], Paysage: true, Requis: C),
        new("fiche-projet", ThemeClients, "Fiche de synthèse d'un projet",
            "Un projet en entier : informations, avancement de chaque dalle, devis, situation financière, factures, bons non facturés, règlements, impayés et dépenses.",
            [Pr], Paysage: true, Requis: Pr),
        new("projets", ThemeClients, "Projets d'un client",
            "Projets avec leur statut, société et surface, le montant des devis validés, le facturé, l'encaissé et le reste dû.",
            [E, C, Co], Paysage: true, Choix: Statuts),
        new("clients", ThemeClients, "Situation des clients",
            "Par client : nombre de projets, commandé, facturé, encaissé, reste dû, factures non réglées, livré non facturé et impayés.",
            [E, C, Co], Paysage: true),
        new("reglements", ThemeFacturation, "Règlements reçus",
            "Encaissements des clients sur une période, par client, projet, société et mode de paiement ; les remboursements viennent en déduction.",
            [P, E, C, Pr, Co], Paysage: true, Choix: new("Mode", [O("virement", "Virement"), O("cheque", "Chèque"), O("especes", "Espèces"), O("effet", "Effet")])),
        new("factures-non-reglees", ThemeFacturation, "Factures non réglées",
            "Factures au reste dû positif, avec leur échéance et leur retard ; les effets non échus restent dus et sont montrés à part.",
            [E, C, Pr, Co], Paysage: true, Choix: new("Échéance", [O("echues", "Échues"), O("non_echues", "Non échues")])),
        new("effets-a-echoir", ThemeFacturation, "Effets à échoir",
            "Effets reçus des clients dont l'échéance n'est pas arrivée : ils ne comptent dans l'encaissé qu'à leur date d'échéance.",
            [E, C, Pr], Paysage: true),
        new("impayes", ThemeFacturation, "Impayés : chèques et effets retournés",
            "Chèques et effets retournés impayés par la banque sur la période : le règlement est annulé et la dalle redevient due.",
            [P, E, C, Pr], Paysage: true),
        new("balance-agee", ThemeFacturation, "Balance âgée",
            "Reste dû des factures par client et par société, en tranches d'âge depuis la date de facture, avec l'échu et les bons non facturés.",
            [E, C, Co], Paysage: true),
        new("livres-non-factures", ThemeFacturation, "Projets livrés non facturés",
            "Bons de livraison pas encore facturés, valorisés au prix net des devis validés, comme leur future facture.",
            [E, C, Pr, Co], Paysage: true),
        new("depenses-tresorerie", ThemeFacturation, "Dépenses et trésorerie",
            "Encaissé, dépenses générales et de dalle sur une période, par catégorie et par projet, et le solde.",
            [P, E, Pr], Paysage: true),
        new("chiffre-affaires", ThemeCommercial, "Chiffre d'affaires",
            "Factures moins avoirs de la période, en hors taxes et TTC, par pièce ou regroupé par mois, client, société ou commercial.",
            [P, E, C, Co], Paysage: true,
            Choix: new("Regroupement", [O("piece", "Par pièce"), O("mois", "Par mois"), O("client", "Par client"), O("entite", "Par société"), O("commercial", "Par commercial")], "piece")),
        new("carnet", ThemeCommercial, "Carnet de commandes",
            "Commandé (devis validés), livré et facturé en hors taxes, par projet : reste à livrer et reste à facturer.",
            [E, C, Co], Paysage: true, Choix: new("Lignes", [O("en_cours", "En cours (reste à livrer ou à facturer)"), O("tous", "Toutes")], "en_cours")),
        new("devis", ThemeCommercial, "Devis et taux de transformation",
            "Devis en cours, validés ou rejetés sur la période, et taux de transformation (validés sur devis remis au client).",
            [P, E, C, Co], Paysage: true,
            Choix: new("État", [O("en_cours", "En cours ou en attente"), O("valide", "Validés"), O("annule", "Rejetés"), O("tous", "Tous")], "en_cours")),
        new("non-livres", ThemeExecution, "Projets non livrés",
            "Projets dont des dalles commandées (devis validés) ne sont sur aucun bon de livraison, avec le reste à livrer.",
            [E, C, Co], Paysage: true),
        new("avancement", ThemeExecution, "Avancement des projets par étape",
            "Dalles commencées et terminées de chaque projet, étapes faites, et nombre de dalles à chaque étape du suivi.",
            [E, C, Co], Paysage: true, Choix: Statuts),
    ];

    public static DefinitionEtat? Trouver(string code) => Tous.FirstOrDefault(e => e.Code == code);

    public static string LibelleEntite(string? code) => code is null ? "" : Entites.Labels.GetValueOrDefault(code, code);
}
