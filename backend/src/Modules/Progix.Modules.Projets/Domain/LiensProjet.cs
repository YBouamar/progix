namespace Progix.Modules.Projets.Domain;

/// <summary>Liens vers la fiche du projet, ouverte sur le bon onglet et la bonne dalle.</summary>
public static class LiensProjet
{
    /// <summary>Étapes 1 et 2 (plans, validation du BCT) : onglet Exécution ; étapes 3 à 11 : onglet Chantier.</summary>
    public static string Dalle(Guid projetId, Guid dalleId, int etape) =>
        $"/projets/{projetId}?suivi={dalleId}#{(etape < Etapes.ReceptionCoffrage ? "execution" : "chantier")}";
}
