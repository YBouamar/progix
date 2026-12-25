namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Dalle retenue avant l'exécution (décidé le 2026-12-25) : sa pré-exécution coûte plus cher que le devis et personne n'a encore donné son accord.
/// Le module Devis dit quelles dalles dépassent ; ici, lesquelles ne sont pas encore engagées dans l'exécution.
/// </summary>
public static class DalleRetenue
{
    /// <summary>Affiché à toutes les fonctions, dessinateurs compris : jamais de montant.</summary>
    public const string Motif = "Cette dalle dépasse le devis : elle attend l'accord du responsable administratif ou du chef de projet avant de passer à l'exécution.";

    /// <summary>Déjà engagée : un dossier de plans ouvert ou l'étape 1 faite. Un dépassement apparu ensuite se valide sans arrêter les plans.</summary>
    public static bool Engagee(Dalle d, bool aUnDossier) => aUnDossier || d.EtapesFaites >= 1;
}
