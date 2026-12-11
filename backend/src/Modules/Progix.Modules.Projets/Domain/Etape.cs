using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>Les 11 étapes du suivi de chantier d'une dalle, dans l'ordre strict.</summary>
public static class Etapes
{
    /// <param name="ValidationAvant">Vrai quand les deux validations précèdent la saisie (mise en tension, injection) ;
    /// faux quand elles suivent la réalisation (commande usine).</param>
    /// <param name="ValidationChantier">Vrai quand le responsable des chantiers valide aussi, en plus des validations technique et administrative (mise en tension, injection).</param>
    /// <remarks>Qui réalise chaque étape se règle sur les fonctions (fonctionnalité « Étape n », voir Droits.Etape).</remarks>
    public sealed record Definition(int Numero, string Label, bool DoubleValidation, bool ValidationAvant = false, bool ValidationChantier = false);

    public const int Total = 11;
    public const int ValidationBct = 2;
    public const int ReceptionCoffrage = 3;
    public const int CommandeUsine = 4;
    public const int MiseEnTension = 9;
    public const int Injection = 10;

    // Le chef de projet a le contrôle de toutes les étapes, comme le directeur.
    public static readonly IReadOnlyList<Definition> All =
    [
        new(1, "Plans d'exécution", false),
        new(2, "Validation BCT", false),
        new(3, "Réception du coffrage", false),
        new(4, "Commande usine", true),
        new(5, "Pose de la précontrainte", false),
        new(6, "Réception de dalle", false),
        new(7, "Coulage du béton", false),
        new(8, "Rapport d'écrasement", false),
        new(9, "Mise en tension", true, ValidationAvant: true, ValidationChantier: true),
        new(10, "Injection", true, ValidationAvant: true, ValidationChantier: true),
        new(11, "Réception finale", false),
    ];

    public static Definition Get(int numero) => All[numero - 1];
}

/// <summary>Réalisation d'une étape pour une dalle.</summary>
public class EtapeDalle : Entity
{
    public Guid DalleId { get; set; }
    public int Numero { get; set; }
    public string? FaitPar { get; set; }
    public DateTime? FaitLe { get; set; }
    public string? Remarque { get; set; }

    // Commande usine, mise en tension et injection : validation technique (chef de projet) et administrative (responsable administratif).
    public string? ValidationTechniquePar { get; set; }
    public DateTime? ValidationTechniqueLe { get; set; }
    public string? ValidationAdministrativePar { get; set; }
    public DateTime? ValidationAdministrativeLe { get; set; }

    // Mise en tension et injection : le responsable des chantiers valide aussi.
    public string? ValidationChantierPar { get; set; }
    public DateTime? ValidationChantierLe { get; set; }

    public bool Validee => ValidationTechniqueLe != null && ValidationAdministrativeLe != null
                           && (!Etapes.Get(Numero).ValidationChantier || ValidationChantierLe != null);
    public bool Terminee => FaitLe != null && (!Etapes.Get(Numero).DoubleValidation || Validee);
}

/// <summary>Trace des déverrouillages d'étape, réservés au directeur et au chef de projet.</summary>
public class EtapeTrace : Entity
{
    public Guid DalleId { get; set; }
    public int Numero { get; set; }
    public string Motif { get; set; } = "";
    public string Par { get; set; } = "";
}
