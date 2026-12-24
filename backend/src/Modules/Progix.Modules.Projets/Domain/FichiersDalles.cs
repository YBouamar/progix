namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Validation des fichiers d'une dalle dans la pré-exécution (2026-12-24), à ne pas confondre avec celle du chiffrage de la pré-exécution du projet.
/// Elle n'empêche pas de commencer les plans ; elle fige les fichiers jusqu'à leur reprise.
/// </summary>
public static class FichiersDalles
{
    public const string Figes = "Les fichiers de cette dalle sont validés pour les plans d'exécution : reprenez-les dans l'onglet Pré-exécution avant de les changer.";

    /// <summary>Validés par une personne : les fichiers ne changent plus. Une dalle reprise à la mise en service n'est pas figée.</summary>
    public static bool Fige(Dalle d) => d.FichiersValidesLe is not null && !d.FichiersRepris;

    /// <summary>Validation attendue : tant que le bureau de contrôle n'a pas validé les plans, que ces fichiers servent à faire.</summary>
    public static bool Attendue(Dalle d) => d.FichiersValidesLe is null && d.EtapesFaites < Etapes.ValidationBct;

    public static string? RefusValider(Dalle d, int fichiers) =>
        Fige(d) ? "Les fichiers de cette dalle sont déjà validés."
        : fichiers == 0 ? "Ajoutez au moins un fichier à la dalle avant de valider."
        : null;

    public static string? RefusReprendre(Dalle d) => d.FichiersValidesLe is null ? "Les fichiers de cette dalle ne sont pas validés." : null;

    public static void Valider(Dalle d, string par)
    {
        d.FichiersValidesLe = d.UpdatedAt = DateTime.UtcNow;
        d.FichiersValidesPar = par;
        d.FichiersRepris = false;
    }

    public static void Reprendre(Dalle d)
    {
        d.FichiersValidesLe = null;
        d.FichiersValidesPar = null;
        d.FichiersRepris = false;
        d.UpdatedAt = DateTime.UtcNow;
    }
}
