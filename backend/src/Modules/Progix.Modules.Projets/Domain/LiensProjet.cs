namespace Progix.Modules.Projets.Domain;

/// <summary>Liens vers la fiche du projet, ouverte sur le bon onglet et la bonne dalle.</summary>
public static class LiensProjet
{
    /// <summary>Étapes 1 et 2 (plans, validation du BCT) : onglet Exécution ; étapes 3 à 11 : onglet Chantier.</summary>
    public static string Dalle(Guid projetId, Guid dalleId, int etape) =>
        $"/projets/{projetId}?suivi={dalleId}#{(etape < Etapes.ReceptionCoffrage ? "execution" : "chantier")}";

    /// <summary>Zone d'un projet d'une autre activité : l'onglet où se suit son étape en cours.</summary>
    public static string Zone(Guid projetId, Guid dalleId, bool chantier) => $"/projets/{projetId}?suivi={dalleId}#{(chantier ? "chantier" : "execution")}";

    /// <summary>Coffrage à réceptionner (2026-12-25) : la page Logistique, saisie ouverte.</summary>
    public static string Reception(Guid dalleId) => $"/logistique?reception={dalleId}";

    /// <summary>Remarque sur une dalle : l'onglet où elle se lit (2026-12-25).</summary>
    public static string Remarque(Guid projetId, Guid dalleId, string niveau) =>
        niveau == NiveauxRemarque.PreExecution ? $"/projets/{projetId}?suivi={dalleId}#preexecution" : Dalle(projetId, dalleId, 1);
}
