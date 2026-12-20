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
/// <param name="Total">La colonne a sa somme dans la ligne de total (et dans les sous-totaux).</param>
public sealed record ColonneEtat(string Cle, string Titre, string Type = TypesColonne.Texte, double Largeur = 1, bool Total = false);

/// <summary>Genres de ligne : une ligne ordinaire n'en a pas.</summary>
public static class GenresLigne
{
    /// <summary>Sous-total d'un groupe (groupage par client ou par produit) : exclu du total de la section.</summary>
    public const string SousTotal = "sous-total";
}

/// <param name="Valeurs">Valeur de chaque colonne : texte, decimal, int, DateOnly ou null.</param>
/// <param name="Lien">Page de PROGIX ouverte depuis la ligne (fiche projet...), facultative.</param>
/// <param name="Entite">Société de la ligne, pour son liseré.</param>
/// <param name="Genre">Null pour une ligne ordinaire, <see cref="GenresLigne.SousTotal"/> pour un sous-total.</param>
public sealed record LigneEtat(IReadOnlyDictionary<string, object?> Valeurs, string? Lien = null, string? Entite = null, string? Genre = null)
{
    public bool Ordinaire => Genre is null;
}

public sealed record SectionEtat(string? Titre, IReadOnlyList<ColonneEtat> Colonnes, IReadOnlyList<LigneEtat> Lignes, string Vide = "Aucune ligne.")
{
    /// <summary>Somme des colonnes à total, sur les lignes ordinaires (les sous-totaux ne comptent pas deux fois).</summary>
    public IReadOnlyDictionary<string, decimal> Totaux => Colonnes.Where(c => c.Total)
        .ToDictionary(c => c.Cle, c => Lignes.Where(l => l.Ordinaire).Sum(l => Calculs.EnDecimal(l.Valeurs.GetValueOrDefault(c.Cle))));

    /// <summary>Nombre de lignes ordinaires.</summary>
    public int Nombre => Lignes.Count(l => l.Ordinaire);
}

/// <param name="Type">Type de colonne de la valeur (montant, entier, pourcentage...).</param>
/// <param name="Alerte">Valeur à signaler (retard, impayé).</param>
public sealed record IndicateurEtat(string Libelle, string Type, decimal? Valeur, bool Alerte = false);

/// <summary>État calculé, prêt pour l'écran, le PDF et Excel.</summary>
/// <param name="Theme">Partie de la liste des états : <see cref="CatalogueEtats.PartieListe"/> ou <see cref="CatalogueEtats.PartieAutres"/>.</param>
/// <param name="Filtres">Rappel des critères (« Client : ABC », « Date du : 01/01/2026 Au : 17/12/2026 »).</param>
/// <param name="Statistique">Colonne du montant réparti par la vue « Statistique » (par client, mois, commercial).</param>
public sealed record EtatSynthese(string Code, string Titre, string Theme, string? Entite, IReadOnlyList<string> Filtres, bool Paysage,
    IReadOnlyList<IndicateurEtat> Indicateurs, IReadOnlyList<SectionEtat> Sections, string? Statistique = null);

/// <summary>Liste de choix propre à un état (statut, échéance, regroupement...), passée dans le paramètre « choix ».</summary>
public sealed record ChoixFiltre(string Libelle, IReadOnlyList<KeyValuePair<string, string>> Options, string? Defaut = null);

/// <summary>
/// Critères du panneau commun du Centre d'infos (2026-12-20), ceux de l'ancien logiciel plus la société et l'activité. Chaque état déclare ceux qu'il
/// prend en compte (affichés en rouge) ; les autres restent visibles, inactifs, et sont ignorés par le calcul.
/// </summary>
public static class Criteres
{
    public const string Detail = "detail", TriLivraison = "triLivraison", Groupage = "groupage", Periode = "periode", Livraison = "livraison",
        DetailBl = "detailBl", DevisSurface = "devisSurface", Client = "client", Projet = "projet", Commercial = "commercial", Activite = "activite", Mode = "mode",
        EtatReglement = "etatReglement", DateRemise = "dateRemise", DateValeur = "dateValeur", Famille = "famille", Produit = "produit", Mesure = "mesure",
        Solde = "solde", Camion = "camion", DevisConfirme = "devisConfirme", Facture = "facture", Tva = "tva", NonAffecte = "nonAffecte",
        GroupeProduit = "groupeProduit", Entite = "entite";

    /// <summary>Critères de l'ancien logiciel sans donnée correspondante dans PROGIX : toujours inactifs (signalés dans BUSINESS_RULES 16).</summary>
    public static readonly string[] SansDonnee = [DetailBl, DateRemise, DateValeur, Camion, NonAffecte];

    /// <summary>Tous les critères, dans l'ordre du panneau.</summary>
    public static readonly string[] Tous =
    [
        Detail, TriLivraison, Groupage, Periode, Livraison, DetailBl, DevisSurface, Entite, Client, Projet, Commercial, Activite, Mode, EtatReglement, DateRemise,
        DateValeur, Famille, Produit, Mesure, Solde, Camion, DevisConfirme, Facture, Tva, NonAffecte, GroupeProduit,
    ];
}

/// <param name="Theme">Partie de la liste : <see cref="CatalogueEtats.PartieListe"/> (états de l'ancien logiciel) ou <see cref="CatalogueEtats.PartieAutres"/>.</param>
/// <param name="Criteres">Critères pris en compte (<see cref="Domain.Criteres"/>), mis en évidence dans le panneau.</param>
/// <param name="Requis">Critère sans lequel l'état ne se calcule pas (client ou projet d'une fiche).</param>
/// <param name="Statistique">Colonne du montant réparti par la vue « Statistique ».</param>
/// <param name="Periode">Date sur laquelle portent « Date du / Au » (date de la facture, du règlement...).</param>
public sealed record DefinitionEtat(string Code, string Theme, string Titre, string Description, string[] Criteres, bool Paysage = true,
    ChoixFiltre? Choix = null, string? Requis = null, string? Statistique = null, string? Periode = null)
{
    public bool Prend(string critere) => Criteres.Contains(critere);

    /// <summary>Filtres communs proposés (periode, entite, client, projet, activite, commercial), comme avant le Centre d'infos.</summary>
    public string[] Filtres => Criteres.Where(c => c is Domain.Criteres.Periode or Domain.Criteres.Entite or Domain.Criteres.Client
        or Domain.Criteres.Projet or Domain.Criteres.Activite or Domain.Criteres.Commercial).ToArray();
}

/// <summary>
/// Critères demandés pour un état (paramètres de la requête). Les filtres d'origine sont positionnels ; ceux du Centre d'infos (2026-12-20) sont
/// des propriétés facultatives.
/// </summary>
public sealed record FiltresEtat(DateOnly? Du = null, DateOnly? Au = null, string? Entite = null, Guid? Client = null, Guid? Projet = null, string? Activite = null,
    Guid? Commercial = null, string? Choix = null, string? Tri = null, bool Desc = false)
{
    /// <summary>
    /// Société imposée à un compte limité (claim « entite ») : elle reste appliquée même aux états sans critère Société, pour qu'un tel compte ne voie
    /// jamais l'autre société.
    /// </summary>
    public string? EntiteImposee { get; init; }
    public DateOnly? LivDu { get; init; }
    public DateOnly? LivAu { get; init; }
    /// <summary>Mode de règlement : virement, cheque, especes, effet.</summary>
    public string? Mode { get; init; }
    /// <summary>État du règlement : encaisse, non_echu, remboursement, retourne, annule.</summary>
    public string? EtatReglement { get; init; }
    /// <summary>Famille produit : catégorie d'article du négoce.</summary>
    public string? Famille { get; init; }
    /// <summary>Nom du produit : texte cherché dans la référence et l'emplacement de la dalle ou de la zone, le code et la désignation de l'article.</summary>
    public string? Produit { get; init; }
    /// <summary>Mesure : unité de la quantité (m², ml, u, t...).</summary>
    public string? Mesure { get; init; }
    /// <summary>Montant solde supérieur ou égal.</summary>
    public decimal? Solde { get; init; }
    /// <summary>Devis confirmé : oui (validé ou accepté), non, ou null pour tout.</summary>
    public bool? Confirme { get; init; }
    /// <summary>Numéro de facture cherché (contient).</summary>
    public string? Facture { get; init; }
    public decimal? Tva { get; init; }
    public bool Detail { get; init; }
    public bool TriLivraison { get; init; }
    public bool Groupage { get; init; }
    public bool GroupeProduit { get; init; }
    /// <summary>Liste des devis avec total surface.</summary>
    public bool AvecSurface { get; init; }

    /// <summary>
    /// Seuls les critères de l'état sont pris en compte (« Uniquement les éléments en rouge sont pris en compte pour l'état en cours ») :
    /// les autres sont remis à vide.
    /// </summary>
    public FiltresEtat Restreindre(DefinitionEtat def)
    {
        bool P(string c) => def.Prend(c);
        return new FiltresEtat(P(Criteres.Periode) ? Du : null, P(Criteres.Periode) ? Au : null, EntiteImposee ?? (P(Criteres.Entite) ? Entite : null),
            P(Criteres.Client) ? Client : null, P(Criteres.Projet) ? Projet : null, P(Criteres.Activite) ? Activite : null,
            P(Criteres.Commercial) ? Commercial : null, def.Choix is null ? null : Choix, Tri, Desc)
        {
            EntiteImposee = EntiteImposee,
            LivDu = P(Criteres.Livraison) ? LivDu : null, LivAu = P(Criteres.Livraison) ? LivAu : null,
            Mode = P(Criteres.Mode) ? Mode : null, EtatReglement = P(Criteres.EtatReglement) ? EtatReglement : null,
            Famille = P(Criteres.Famille) ? Famille : null, Produit = P(Criteres.Produit) ? Produit : null, Mesure = P(Criteres.Mesure) ? Mesure : null,
            Solde = P(Criteres.Solde) ? Solde : null,
            Confirme = P(Criteres.DevisConfirme) ? Confirme : null, Facture = P(Criteres.Facture) ? Facture : null, Tva = P(Criteres.Tva) ? Tva : null,
            Detail = P(Criteres.Detail) && Detail, TriLivraison = P(Criteres.TriLivraison) && TriLivraison, Groupage = P(Criteres.Groupage) && Groupage,
            GroupeProduit = P(Criteres.GroupeProduit) && GroupeProduit, AvecSurface = P(Criteres.DevisSurface) && AvecSurface,
        };
    }
}

/// <summary>
/// Catalogue des états du Centre d'infos (2026-12-20) : d'abord ceux de l'ancien logiciel, dans son ordre et sous ses noms, adaptés à PROGIX
/// (le produit est la dalle post-tension, la zone d'une autre activité ou l'article du négoce ; la quantité la surface en m², la quantité du devis
/// ou celle de l'article ; l'article la référence ou le code ; le projet attaché le projet) ; puis les autres états de la synthèse du 2026-12-17.
/// </summary>
public static class CatalogueEtats
{
    public const string PartieListe = "Liste des états", PartieAutres = "Autres états";

    public static readonly string[] Themes = [PartieListe, PartieAutres];

    private const string D = Criteres.Detail, TL = Criteres.TriLivraison, G = Criteres.Groupage, P = Criteres.Periode, Lv = Criteres.Livraison,
        DS = Criteres.DevisSurface, E = Criteres.Entite, C = Criteres.Client, Pr = Criteres.Projet, Co = Criteres.Commercial, A = Criteres.Activite,
        M = Criteres.Mode, ER = Criteres.EtatReglement, Fa = Criteres.Famille, Pd = Criteres.Produit, Me = Criteres.Mesure, S = Criteres.Solde,
        Cf = Criteres.DevisConfirme, F = Criteres.Facture, Tv = Criteres.Tva, GP = Criteres.GroupeProduit;

    private static KeyValuePair<string, string> O(string code, string libelle) => new(code, libelle);

    /// <summary>Code d'activité des ventes directes, tel que le portent les lignes de chiffre d'affaires du négoce.</summary>
    public const string VenteDirecte = "vente_directe";

    private static readonly ChoixFiltre Statuts = new("Statut", [O("cree", "Créé"), O("etude", "En étude"), O("realisation", "En réalisation"), O("termine", "Terminé")]);

    public static readonly IReadOnlyList<DefinitionEtat> Tous =
    [
        // ------------------------------------------------ Liste des états (ancien logiciel)
        new("liste-projets", PartieListe, "Liste des projets",
            "Projets avec leur client, commercial, activité, statut et surface, les devis validés, le facturé, l'encaissé et le reste dû.",
            [P, E, C, Pr, Co, A, Cf, G], Choix: Statuts, Statistique: "commande", Periode: "date de création du projet"),
        new("liste-factures", PartieListe, "Liste des factures",
            "Factures émises (post-tension, autres activités et ventes directes) avec leur montant, avoirs, réglé et solde dû ; avec détail, une ligne par produit facturé.",
            [P, E, C, Pr, Co, A, F, Tv, D, G], Statistique: "ttc", Periode: "date de la facture"),
        new("factures-reglements", PartieListe, "État des factures / règlements",
            "Par projet : facturé, avoirs, encaissé, effets non échus et reste sur factures (situation financière de la fiche projet).",
            [E, C, Pr, Co, A, S, G], Statistique: "solde"),
        new("factures-non-soldees", PartieListe, "Liste des factures non soldées",
            "Factures au solde dû différent de zéro, trop-perçus compris, en négatif : montant, avoirs, réglé, effets non échus, solde, TVA et commercial.",
            [P, E, C, Pr, Co, A, S, F, Tv, G], Choix: new("Échéance", [O("echues", "Échues"), O("non_echues", "Non échues")]), Statistique: "solde",
            Periode: "date de la facture"),
        new("liste-reglements", PartieListe, "Liste des règlements",
            "Règlements reçus et remboursements (post-tension, autres activités et ventes directes), avec leur mode, référence, banque, échéance de l'effet et état.",
            [P, E, C, Pr, Co, A, M, ER, G], Statistique: "montant", Periode: "date du règlement"),
        new("liste-produits", PartieListe, "Liste des produits",
            "Articles actifs du catalogue du négoce, par société : famille, unité, prix de vente, coût moyen et stock.",
            [E, Fa, Pd, Me], Statistique: "valeur"),
        new("produits-rupture", PartieListe, "Liste des produits en rupture de stock",
            "Articles actifs dont le stock est nul ou négatif dans une société, ou passé sous le seuil d'alerte.",
            [E, Fa, Pd, Me], Choix: new("Rupture", [O("rupture", "Stock nul ou négatif"), O("sous_seuil", "Sous le seuil d'alerte")], "rupture")),
        new("produits-commandes", PartieListe, "Liste des produits commandés",
            "Lignes des commandes d'achat aux fournisseurs (annulées exclues) : quantité commandée, reçue, reste à recevoir et montant HT.",
            [P, E, Fa, Pd, Me, GP], Statistique: "ht", Periode: "date de la commande d'achat"),
        new("produits-commandes-non-soldes", PartieListe, "Liste des produits commandés non soldés",
            "Lignes des commandes d'achat pas entièrement reçues : reste à recevoir et sa valeur HT.",
            [P, E, Fa, Pd, Me, GP], Statistique: "resteHt", Periode: "date de la commande d'achat"),
        new("produits-livres", PartieListe, "Liste des produits livrés",
            "Une ligne par produit livré (dalle, zone ou article) : bon de livraison, projet attaché, article, quantité livrée et montant HT.",
            [Lv, E, C, Pr, Co, A, Fa, Pd, Me, TL, G, GP], Statistique: "ht"),
        new("liste-bl", PartieListe, "Liste des BL",
            "Bons de livraison et d'intervention émis : quantité, valeur HT et TTC, facture qui les porte ; avec détail, une ligne par produit.",
            [Lv, E, C, Pr, Co, A, F, D, TL, G], Statistique: "ht"),
        new("bl-non-factures", PartieListe, "Liste des BL non facturés",
            "Bons sans facture (ou pas entièrement facturés en vente directe), valorisés comme leur future facture.",
            [Lv, E, C, Pr, Co, A, D, TL, G], Statistique: "ht"),
        new("bl-factures-non-regles", PartieListe, "Liste des BL facturés non réglés",
            "Bons de livraison dont la facture n'est pas soldée, avec la facture et son solde dû.",
            [Lv, E, C, Pr, Co, A, S, F, TL, G], Statistique: "ht"),
        new("entrees-stock", PartieListe, "Liste des entrées stock",
            "Entrées en stock du négoce : réceptions des achats, entrées saisies et production déclarée, avec leur coût.",
            [P, E, Fa, Pd, Me, GP], Statistique: "valeur", Periode: "date du mouvement"),
        new("sorties-hors-ventes", PartieListe, "Liste des sorties hors-ventes",
            "Sorties de stock qui ne sont pas des livraisons : sorties saisies (motif) et consommations des commandes usine de la post-tension.",
            [P, E, Fa, Pd, Me, GP], Statistique: "valeur", Periode: "date du mouvement"),
        new("liste-devis", PartieListe, "Liste des devis",
            "Devis des projets (versions remplacées exclues) et des ventes directes avec leur état, dates de remise et de validation et montants ; avec ou sans total surface.",
            [P, E, C, Pr, Co, A, Cf, DS, G], Statistique: "ht", Periode: "date du devis"),
        new("detail-reglements-factures", PartieListe, "Détail règlements / factures",
            "Chaque règlement avec les factures qui portent les dalles ou les zones qu'il règle (la facture payée en vente directe).",
            [P, E, C, Pr, Co, A, M, ER, F, G], Statistique: "montant", Periode: "date du règlement"),
        new("liste-avoirs", PartieListe, "Liste des avoirs",
            "Avoirs non annulés avec leur facture, leur type (total ou partiel) et leurs montants.",
            [P, E, C, Pr, Co, A, F, Tv, G], Statistique: "ttc", Periode: "date de l'avoir"),
        new("commandes-non-soldees", PartieListe, "Liste des commandés non soldés",
            "Projets aux devis validés et commandes de vente directe pas entièrement livrés ou facturés : commandé, livré, reste à livrer, facturé, reste à facturer ; avec détail, les dalles ou zones commandées non livrées.",
            [P, E, C, Pr, Co, A, D, G], Statistique: "commande", Periode: "date de la commande (première validation d'un devis)"),
        new("produits-factures", PartieListe, "Liste des produits facturés",
            "Une ligne par produit facturé (factures non annulées) : facture, projet attaché, article, quantité, prix unitaire et montant HT avant déduction d'acompte.",
            [P, E, C, Pr, Co, A, Fa, Pd, Me, F, Tv, G, GP], Statistique: "ht", Periode: "date de la facture"),
        new("produits-stock", PartieListe, "Liste des produits en stock",
            "Articles actifs ayant du stock, par société : quantité, coût moyen et valeur du stock.",
            [E, Fa, Pd, Me], Statistique: "valeur"),
        new("releve-clients", PartieListe, "Relevé clients",
            "Par client : factures au débit, avoirs et règlements encaissés au crédit, solde progressif ; solde antérieur si une date de début est donnée.",
            [P, E, C, Pr, Co, A, S], Statistique: "debit", Periode: "date des pièces"),

        // ------------------------------------------------ Autres états (synthèse du 2026-12-17)
        new("fiche-client", PartieAutres, "Fiche de synthèse d'un client",
            "Tout ce qui concerne un client sur une page : projets, situation financière, factures non réglées, règlements, impayés, devis, réclamations et demandes de devis.",
            [C, E], Requis: C),
        new("fiche-projet", PartieAutres, "Fiche de synthèse d'un projet",
            "Un projet en entier : informations, avancement de chaque zone, devis, situation financière, factures, bons non facturés, règlements, impayés et réclamations.",
            [Pr], Requis: Pr),
        new("clients", PartieAutres, "Situation des clients",
            "Par client : nombre de projets, commandé, facturé, encaissé, reste dû, factures non réglées et impayés.",
            [E, C, A, Co], Statistique: "reste"),
        new("impayes", PartieAutres, "Impayés : chèques et effets retournés",
            "Chèques et effets retournés impayés, leur régularisation et le suivi des relances.",
            [P, E, C, Pr], Choix: new("Régularisation", [O("non_regularises", "Non régularisés"), O("regularises", "Régularisés")]), Statistique: "montant",
            Periode: "date du retour"),
        new("balance-agee", PartieAutres, "Balance âgée",
            "Reste dû par client et par société, en tranches d'âge depuis la date de facture, avec l'échu et les bons non facturés.",
            [E, C, A, Co], Statistique: "total"),
        new("depenses-tresorerie", PartieAutres, "Dépenses et trésorerie",
            "Encaissé, dépenses générales et de dalle sur une période, par catégorie et par projet.",
            [P, E, Pr], Statistique: "montant", Periode: "date de la dépense"),
        new("chiffre-affaires", PartieAutres, "Chiffre d'affaires",
            "Factures moins avoirs de la période, en hors taxes et TTC, par pièce ou regroupé par mois, client, activité, société ou commercial.",
            [P, E, C, A, Co],
            Choix: new("Regroupement", [O("piece", "Par pièce"), O("mois", "Par mois"), O("client", "Par client"), O("activite", "Par activité"), O("entite", "Par société"), O("commercial", "Par commercial")], "piece"),
            Statistique: "ht", Periode: "date de la pièce"),
        new("devis", PartieAutres, "Devis et taux de transformation",
            "Devis des projets en cours, validés ou rejetés, et taux de transformation (validés sur devis remis au client).",
            [P, E, C, A, Co],
            Choix: new("État", [O("en_cours", "En cours ou en attente"), O("valide", "Validés"), O("annule", "Rejetés"), O("tous", "Tous")], "en_cours"),
            Statistique: "ht", Periode: "date de remise du devis"),
        new("demandes-devis", PartieAutres, "Demandes de devis et délai de réponse",
            "Demandes de devis des commerciaux, leur décision et le délai de réponse du chef de projet.",
            [P, E, Co], Choix: new("Statut", [O("en_attente", "En attente"), O("validee", "Validées"), O("annulee", "Annulées")]), Statistique: "estimation",
            Periode: "date de la demande"),
        new("reclamations", PartieAutres, "Réclamations",
            "Réclamations des clients, leur étape, leur responsable, leur échéance et leurs relances.",
            [P, E, C], Choix: new("Étape", [O("ouvertes", "Ouvertes"), O("cloturees", "Clôturées")]), Periode: "date de réception"),
        new("non-livres", PartieAutres, "Projets non livrés",
            "Projets dont des zones commandées (devis validés) ne sont sur aucun bon de livraison, et commandes de vente pas entièrement livrées.",
            [E, C, A, Co], Statistique: "reste"),
        new("avancement", PartieAutres, "Avancement des projets par étape",
            "Zones commencées et terminées de chaque projet, étapes faites, et nombre de zones à chaque étape.",
            [E, C, A, Co], Choix: Statuts, Statistique: "surface"),
        new("ventes-directes", PartieAutres, "Ventes directes",
            "Commandes de vente directe de la période : commandé, livré, facturé, reste à livrer et à facturer.",
            [P, E, C], Choix: new("Commandes", [O("en_cours", "En cours"), O("livrees", "Entièrement livrées"), O("annulees", "Annulées")]), Statistique: "commande",
            Periode: "date de la commande"),
        new("achats", PartieAutres, "Achats",
            "Commandes d'achat de la période : fournisseur, état de la réception, montant, payé et reste à payer.",
            [P, E], Choix: new("État", [O("en_attente", "En attente"), O("partielle", "Partiellement reçues"), O("recue", "Reçues"), O("annulee", "Annulées")]),
            Statistique: "total", Periode: "date de la commande d'achat"),
    ];

    /// <summary>Codes de la synthèse du 2026-12-17 remplacés par un état de la liste : les anciens liens y mènent.</summary>
    public static readonly IReadOnlyDictionary<string, string> Remplaces = new Dictionary<string, string>
    {
        ["projets"] = "liste-projets", ["reglements"] = "liste-reglements", ["factures-non-reglees"] = "factures-non-soldees",
        ["livres-non-factures"] = "bl-non-factures", ["carnet"] = "commandes-non-soldees", ["stock"] = "produits-stock",
    };

    public static DefinitionEtat? Trouver(string code) =>
        Tous.FirstOrDefault(e => e.Code == (Remplaces.TryGetValue(code, out var nouveau) ? nouveau : code));

    public static string LibelleEntite(string? code) => code is null ? "" : Entites.Labels.GetValueOrDefault(code, code);
}
