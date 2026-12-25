using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Dalle d'un projet. Référence : code du projet, numéro d'ordre, lettre de version (APT-2026-00018-01A).
/// La lettre vaut A à la création et s'incrémente à chaque nouvelle version des plans d'exécution.
/// </summary>
public class Dalle : Entity
{
    public const string Produit = "Dalle en Post-Tension";

    public Guid ProjetId { get; set; }
    public int Numero { get; set; }
    public char Version { get; set; } = 'A';
    public string? Bloc { get; set; }
    public string? Immeuble { get; set; }

    /// <summary>Niveau : négatif pour les sous-sols, 0 pour le rez-de-chaussée, positif pour les étages.</summary>
    public int Niveau { get; set; }
    public string? Detail { get; set; }

    /// <summary>Date d'intervention prévue sur la zone d'un projet de service (lot 5), facultative.</summary>
    public DateOnly? DatePrevue { get; set; }
    /// <summary>Surface en m² ; 0 tant qu'elle reste à renseigner (dalle créée par niveaux, en attente des fichiers ADAPT).</summary>
    public decimal Surface { get; set; }

    /// <summary>Dernier import des exports ADAPT : ratios et câbles repris par les devis.</summary>
    public AdaptDalle? Adapt { get; set; }

    /// <summary>
    /// Exports ADAPT de la pré-exécution (plans d'étude refaits après le devis validé), gardés à part :
    /// ils ne remplacent pas ceux du devis, que la pré-exécution compare aux siens.
    /// </summary>
    public AdaptDalle? AdaptPreExecution { get; set; }

    /// <summary>
    /// Case « Doubler les ancrages » (décidé le 2026-12-17, retour de l'équipe) : décochée par défaut, 1 ancrage par tendon ;
    /// cochée, 2 par tendon, partout où l'on propose un nombre d'ancrages (lecture ADAPT, plans de câblage, import de tendons).
    /// </summary>
    public bool DoublerAncrages { get; set; }

    /// <summary>Ancrages proposés par tendon pour cette dalle.</summary>
    public int AncragesParTendon => AncragesDalle.ParTendon(DoublerAncrages);

    /// <summary>Premier dessinateur affecté à l'exécution de la dalle, et les noms de tous (voir AffectationExecution).</summary>
    public Guid? DessinateurId { get; set; }
    public string? DessinateurNom { get; set; }

    /// <summary>Nombre d'étapes terminées, de 0 à 11. La dalle est réalisée à 11.</summary>
    public int EtapesFaites { get; set; }

    /// <summary>Date à laquelle l'étude (plans d'exécution) est planifiée.</summary>
    public DateOnly? EtudePlanifiee { get; set; }

    // Fichiers de la dalle prêts pour les plans d'exécution (2026-12-24) : validés dans l'onglet Pré-exécution, le bureau de dessin est prévenu à ce moment-là.
    public DateTime? FichiersValidesLe { get; set; }
    public string? FichiersValidesPar { get; set; }
    /// <summary>Dalle déjà engagée à la mise en service : considérée comme validée, sans avis ni fichiers figés.</summary>
    public bool FichiersRepris { get; set; }

    /// <summary>Clôture de l'étude de la dalle par un ingénieur affecté. Null tant que l'étude est ouverte.</summary>
    public DateTime? EtudeTermineeLe { get; set; }
    public string? EtudeTermineePar { get; set; }

    // Avis de conformité, donné une fois les 11 étapes faites. Seule une dalle conforme peut figurer sur une attestation.
    public bool? Conforme { get; set; }
    public string? ConformiteRemarque { get; set; }
    public string? ConformitePar { get; set; }
    public DateTime? ConformiteLe { get; set; }

    /// <summary>Où se trouve la dalle : bloc, immeuble, puis niveau (« A · 1er étage »).</summary>
    public string Emplacement => NomDalle.Emplacement(Bloc, Immeuble, NiveauLabel(Niveau));

    /// <summary>La dalle dans une phrase : « 1er étage · A (APT-2026-00018-01A) ».</summary>
    public string Citer(string codeProjet) => NomDalle.Citer($"{codeProjet}-{Suffixe}", Emplacement);

    public string Suffixe => $"{Numero:00}{Version}";

    /// <summary>Libellé du niveau, tel que paramétré ; à défaut, libellé calculé.</summary>
    public static string NiveauLabel(int n) => NiveauxDalle.Libelle(n);

    /// <summary>Libellé calculé : sert à créer la liste des niveaux au premier démarrage.</summary>
    public static string NiveauParDefaut(int n) => n switch
    {
        0 => "Rez-de-chaussée",
        -1 => "1er sous-sol",
        < -1 => $"{-n}ème sous-sol",
        1 => "1er étage",
        _ => $"{n}ème étage",
    };
}
