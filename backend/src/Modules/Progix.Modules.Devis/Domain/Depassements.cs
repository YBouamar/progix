using Progix.SharedKernel;

namespace Progix.Modules.Devis.Domain;

/// <summary>
/// Accord donné sur une dalle dont la pré-exécution coûte plus cher que le devis (décidé le 2026-12-25) : qui (<see cref="ValidePar"/>),
/// quand (<see cref="Entity.CreatedAt"/>), et les deux montants, seuls pour lesquels il vaut. Un accord ne se modifie ni ne s'efface.
/// </summary>
public class AccordDepassement : Entity
{
    public Guid ProjetId { get; set; }
    public Guid DalleId { get; set; }
    public decimal MontantDevis { get; set; }
    public decimal MontantPreExecution { get; set; }
    public Guid ValideParId { get; set; }
    public string ValidePar { get; set; } = "";
    public string? Commentaire { get; set; }
}

/// <summary>Dalle plus chère que le devis : « À valider » par le responsable administratif ou le chef de projet avant l'exécution.</summary>
public static class Depassements
{
    /// <summary>Dernier accord de la dalle, s'il porte sur ces montants : un montant qui change en demande un nouveau.</summary>
    public static AccordDepassement? Valable(IEnumerable<AccordDepassement> accords, Guid dalleId, decimal montantDevis, decimal montantPreExecution) =>
        accords.Where(a => a.DalleId == dalleId).MaxBy(a => a.CreatedAt) is { } a && a.MontantDevis == Centime(montantDevis) && a.MontantPreExecution == Centime(montantPreExecution) ? a : null;

    public static AccordDepassement? Valable(IEnumerable<AccordDepassement> accords, ComparaisonDalle d) =>
        d.Comparable ? Valable(accords, d.DalleId, d.Devis!.MontantHT, d.PreExecution!.MontantHT) : null;

    public static IReadOnlySet<Guid> AValider(ComparaisonProjet c, IReadOnlyCollection<AccordDepassement> accords) =>
        c.Dalles.Where(d => d.Hausse && Valable(accords, d) is null).Select(d => d.DalleId).ToHashSet();

    /// <summary>Refus d'un accord, ou null : les montants vus à l'écran doivent être ceux du moment. Aucun montant dans le message.</summary>
    public static string? RefusValider(ComparaisonDalle? d, decimal montantDevisVu, decimal montantPreExecutionVu)
    {
        if (d is not { Comparable: true }) return "Une dalle n'est plus comparée au devis : relisez la comparaison avant de valider.";
        var nom = NomDalle.Citer(d.Reference, d.Emplacement);
        if (!d.Hausse) return $"{nom} : la pré-exécution ne dépasse pas le devis, rien à valider.";
        return Centime(d.Devis!.MontantHT) == Centime(montantDevisVu) && Centime(d.PreExecution!.MontantHT) == Centime(montantPreExecutionVu) ? null
            : $"{nom} : les montants ont changé depuis l'affichage. Relisez-les avant de valider.";
    }

    private static decimal Centime(decimal v) => Math.Round(v, 2);
}
