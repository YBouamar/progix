using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>Les 11 étapes du suivi de chantier d'une dalle, dans l'ordre strict.</summary>
public static class Etapes
{
    /// <param name="ValidationAvant">Vrai quand les deux validations précèdent la saisie (mise en tension, injection) ;
    /// faux quand elles suivent la réalisation (commande usine).</param>
    /// <param name="ValidationChantier">Vrai quand le responsable des chantiers valide aussi, en plus des validations technique et administrative (mise en tension, injection).</param>
    public sealed record Definition(int Numero, string Label, bool DoubleValidation, string[] Roles, bool ValidationAvant = false, bool ValidationChantier = false);

    private static readonly string[] Dessin = [Roles.DessinateurChef, Roles.Dessinateur];
    private static readonly string[] Ingenierie = [Roles.IngenieurChef, Roles.Ingenieur];
    private static readonly string[] Administration = [Roles.ResponsableAdministratif, Roles.Administrateur];
    // Le chef de région a les mêmes étapes que le chef de chantier, sur les chantiers de sa région.
    private static readonly string[] Chantier = [Roles.ResponsableChantier, Roles.ChefChantier, Roles.ChefRegion];
    private static readonly string[] Logistique = [Roles.ResponsableLogistique];

    public const int Total = 11;
    public const int ValidationBct = 2;
    public const int ReceptionCoffrage = 3;
    public const int CommandeUsine = 4;
    public const int MiseEnTension = 9;
    public const int Injection = 10;

    // Le chef de projet a le contrôle de toutes les étapes, comme le directeur.
    public static readonly IReadOnlyList<Definition> All =
    [
        new(1, "Plans d'exécution", false, Dessin),
        new(2, "Validation BCT", false, [.. Ingenierie, .. Administration]),
        // Le responsable logistique réceptionne aussi le coffrage (décidé le 2026-12-25) ; il n'a aucune autre étape du chantier.
        new(3, "Réception du coffrage", false, [.. Chantier, .. Logistique]),
        new(4, "Commande usine", true, Logistique),
        new(5, "Pose de la précontrainte", false, Chantier),
        new(6, "Réception de dalle", false, Chantier),
        new(7, "Coulage du béton", false, Chantier),
        new(8, "Rapport d'écrasement", false, [.. Chantier, .. Ingenierie]),
        new(9, "Mise en tension", true, Chantier, ValidationAvant: true, ValidationChantier: true),
        new(10, "Injection", true, Chantier, ValidationAvant: true, ValidationChantier: true),
        new(11, "Réception finale", false, [.. Chantier, Roles.ResponsableAdministratif]),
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

    // Étape forcée (décidé le 2026-12-17) : passée sans ses préalables (photos, fiches, commande, validations), avec un motif tracé.
    public DateTime? ForceeLe { get; set; }
    public string? ForceePar { get; set; }
    public string? MotifForcage { get; set; }
    /// <summary>Rapport du bureau de contrôle joint au forçage de l'étape 2 (2026-12-31) ; hors forçage, il est sur l'envoi.</summary>
    public Guid? RapportId { get; set; }
    public bool Forcee => ForceeLe != null;

    public bool Validee => ValidationTechniqueLe != null && ValidationAdministrativeLe != null
                           && (!Etapes.Get(Numero).ValidationChantier || ValidationChantierLe != null);
    /// <summary>Faite, et validée si l'étape l'exige ; une étape forcée est terminée sans ses validations.</summary>
    public bool Terminee => FaitLe != null && (Forcee || !Etapes.Get(Numero).DoubleValidation || Validee);
}

/// <summary>Règles du forçage d'une étape (décidé le 2026-12-17), testables sans base.</summary>
public static class ForcageEtape
{
    public const int MotifMax = 500;
    /// <summary>Contexte de dépôt du rapport du bureau de contrôle joint au forçage, rattaché à la dalle.</summary>
    public const string ContexteRapport = "rapport_bct_forcage";

    /// <summary>Refus de forcer l'étape n d'une dalle, ou null : seule l'étape en cours se force, avec un motif.</summary>
    public static string? Refus(int n, int etapesFaites, string? motif)
    {
        if (string.IsNullOrWhiteSpace(motif)) return "Le motif est obligatoire pour forcer une étape.";
        if (motif.Trim().Length > MotifMax) return $"Le motif ne dépasse pas {MotifMax} caractères.";
        if (etapesFaites >= Etapes.Total) return "Toutes les étapes de cette dalle sont faites.";
        if (n != etapesFaites + 1) return "Seule l'étape en cours se force : les étapes restent dans l'ordre.";
        return null;
    }

    /// <summary>Marque l'étape faite et forcée : la réalisation et les validations manquantes ne sont plus attendues.</summary>
    public static void Forcer(EtapeDalle e, string par, string motif, DateTime maintenant)
    {
        e.FaitLe ??= maintenant;
        e.FaitPar ??= par;
        e.ForceeLe = maintenant;
        e.ForceePar = par;
        e.MotifForcage = motif.Trim();
    }
}

/// <summary>Trace des déverrouillages d'étape (directeur et chef de projet) et, depuis le 2026-12-17, des étapes forcées : historique de l'étape.</summary>
public class EtapeTrace : Entity
{
    public const string Deverrouillage = "deverrouillage";
    public const string Forcage = "forcage";

    public Guid DalleId { get; set; }
    public int Numero { get; set; }
    public string Motif { get; set; } = "";
    public string Par { get; set; } = "";
    public string Nature { get; set; } = Deverrouillage;
}
