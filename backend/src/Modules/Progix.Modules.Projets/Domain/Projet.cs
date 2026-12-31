using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

public static class StatutsProjet
{
    public const string Cree = "cree";
    public const string EnEtude = "etude";
    public const string EnRealisation = "realisation";
    public const string Termine = "termine";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [Cree] = "Créé",
        [EnEtude] = "En étude",
        [EnRealisation] = "En réalisation",
        [Termine] = "Terminé",
    };

    /// <summary>
    /// Statut d'un projet : terminé quand toutes ses dalles sont réalisées ; en réalisation avec un contrat non annulé (décidé le 2026-12-22)
    /// ou dès la réception d'un coffrage ; sinon en étude s'il est démarré (devis validé ou démarrage forcé), créé à défaut.
    /// </summary>
    /// <param name="etapesFaites">Étapes faites de chaque dalle du projet.</param>
    public static string Calculer(bool demarre, bool contratActif, IReadOnlyCollection<int> etapesFaites) =>
        etapesFaites.Count > 0 && etapesFaites.All(f => f >= Etapes.Total) ? Termine
        : contratActif || ChantierCommence(etapesFaites) ? EnRealisation
        : demarre ? EnEtude : Cree;

    /// <summary>Le chantier commence à la réception d'un coffrage : le statut ne le dit plus, un contrat suffit à passer « En réalisation ».</summary>
    public static bool ChantierCommence(IEnumerable<int> etapesFaites) => etapesFaites.Any(f => f >= Etapes.ReceptionCoffrage);
}

/// <summary>
/// Type de construction proposé à la création d'un projet, paramétrable. Le projet garde le code, qui ne change jamais ;
/// un type porté par un projet ne se supprime pas, il se désactive. Le forfait ne dépend plus du type (grille unique du devis).
/// </summary>
public class TypeConstructionParam : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;

    /// <summary>Forfait en DH/m² propre au type, identique quelle que soit la surface (hangar, par exemple). Vide : la grille par surface s'applique.</summary>
    public decimal? ForfaitFixe { get; set; }

    /// <summary>Types créés au premier démarrage : ceux proposés jusqu'ici.</summary>
    public static readonly (string Code, string Libelle)[] ParDefaut = [("immeuble", "Immeuble"), ("villa", "Villa"), ("radier", "Radier"), ("dallage", "Dallage")];
}

/// <summary>Libellés des types de construction en mémoire, chargés au démarrage du module et rechargés à chaque enregistrement du paramétrage.</summary>
public static class TypesConstruction
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Libelles = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, decimal> Forfaits = new();

    /// <summary>Forfait fixe du type en DH/m², ou null s'il suit la grille.</summary>
    public static decimal? Forfait(string code) => Forfaits.TryGetValue(code, out var f) ? f : null;

    public static string Libelle(string code) =>
        Libelles.TryGetValue(code, out var l) ? l : TypeConstructionParam.ParDefaut.FirstOrDefault(t => t.Code == code).Libelle ?? code;

    public static void Charger(IEnumerable<TypeConstructionParam> types)
    {
        var liste = types.ToList();
        foreach (var t in liste) Libelles[t.Code] = t.Libelle;
        Forfaits.Clear();
        foreach (var t in liste.Where(t => t.ForfaitFixe is > 0)) Forfaits[t.Code] = t.ForfaitFixe!.Value;
        foreach (var c in Libelles.Keys.Except(liste.Select(t => t.Code))) Libelles.TryRemove(c, out _);
    }
}

public class Projet : Entity
{
    /// <summary>Code attribué à la création, par entité et par an : APT-2026-00018.</summary>
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string Entite { get; set; } = Entites.Apt;
    public Guid ClientId { get; set; }

    /// <summary>Propriétaire : un client de la liste, ou un nom saisi librement.</summary>
    public Guid? ProprietaireId { get; set; }
    public string? ProprietaireLibre { get; set; }

    public string? Adresse { get; set; }
    public string? Ville { get; set; }

    /// <summary>Date de création du projet, saisie à la création : son année figure dans le code.</summary>
    public DateOnly DateCreation { get; set; } = HeureMaroc.Aujourdhui;

    public string TypeConstruction { get; set; } = "immeuble";
    /// <summary>Dalles ou poutres en post-tension (<see cref="TypesOuvrage"/>) ; figé dès qu'un prix est calculé.</summary>
    public string TypeOuvrage { get; set; } = TypesOuvrage.PostTension;
    public string? Description { get; set; }

    /// <summary>Agent commercial du projet, facultatif, choisi à la création. Les devis du projet le reprennent.</summary>
    public Guid? CommercialId { get; set; }
    public string? CommercialNom { get; set; }
    /// <summary>Vrai une fois le commercial choisi ou repris des anciens devis : la reprise ne repasse pas sur un choix fait depuis.</summary>
    public bool CommercialRepris { get; set; }

    /// <summary>
    /// Forfait en DH/m² propre au projet. S'il est renseigné, il remplace la grille des forfaits pour tous les devis du projet ;
    /// vide, la grille par surface s'applique. Un devis émis garde le forfait de son calcul.
    /// </summary>
    public decimal? ForfaitPropre { get; set; }
    public string Statut { get; set; } = StatutsProjet.Cree;

    // « Bloqué » est un marqueur en plus du statut.
    public bool Bloque { get; set; }
    public string? BlocageMotif { get; set; }
    public string? BlocagePar { get; set; }
    public DateTime? BlocageLe { get; set; }

    // Suppression logique, restaurable.
    public bool Supprime { get; set; }
    public string? SuppressionMotif { get; set; }
    public string? SuppressionPar { get; set; }
    public DateTime? SuppressionLe { get; set; }

    public string CreePar { get; set; } = "";
    /// <summary>Compte qui a créé le projet : il y reste rattaché. Absent d'un projet importé.</summary>
    public Guid? CreeParId { get; set; }

    /// <summary>Date de livraison de l'étude (2026-12-26), avec le moment, l'auteur et l'étape pour laquelle elle a été fixée (voir <see cref="DateEtude"/>).</summary>
    public DateOnly? DateEtude { get; set; }
    public DateTime? DateEtudeFixeeLe { get; set; }
    public string? DateEtudeFixeePar { get; set; }
    public string? DateEtudePhase { get; set; }
    /// <summary>Avance à chaque changement d'ingénieur d'étude ou de date : une saisie faite sur une version dépassée est refusée.</summary>
    public int EtudeVersion { get; set; } = 1;

    /// <summary>
    /// Démarrage forcé (décidé le 2026-12-17) : le projet passe de « Créé » à « En étude » sans devis validé, pour ouvrir le suivi de ses dalles.
    /// Motif obligatoire, tracé ; la dernière trace est gardée ici, chaque forçage est aussi noté dans la messagerie du projet.
    /// </summary>
    public DateTime? DemarrageForceLe { get; set; }
    public string? DemarrageForcePar { get; set; }
    public string? DemarrageForceMotif { get; set; }
}

/// <summary>Dernier numéro attribué par entité et par an.</summary>
public class Compteur
{
    public string Cle { get; set; } = "";
    public int Valeur { get; set; }
}
