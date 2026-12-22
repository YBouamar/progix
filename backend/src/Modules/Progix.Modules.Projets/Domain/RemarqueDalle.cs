using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Remarque sur une dalle à un niveau du projet : devis, pré-exécution ou exécution (décidé le 2026-12-22).
/// Signée et datée, elle ne se modifie ni ne se supprime.
/// </summary>
public class RemarqueDalle : Entity
{
    public const int TexteMax = 2000;

    public Guid DalleId { get; set; }
    public string Niveau { get; set; } = NiveauxRemarque.Devis;
    public Guid AuteurId { get; set; }
    public string AuteurNom { get; set; } = "";
    public string AuteurRole { get; set; } = "";
    public string Texte { get; set; } = "";
}

public static class NiveauxRemarque
{
    public const string Devis = "devis";
    public const string PreExecution = "pre_execution";
    public const string Execution = "execution";

    public static readonly IReadOnlyList<string> Tous = [Devis, PreExecution, Execution];

    /// <summary>
    /// Fonctionnalité à consulter pour voir les remarques d'un niveau : celles du devis et de la pré-exécution suivent l'accès à leurs onglets,
    /// celles de l'exécution l'accès au projet.
    /// </summary>
    public static string Fonctionnalite(string niveau) => niveau switch { Devis => Droits.Devis, PreExecution => Droits.PreExecution, _ => Droits.Projets };
}
