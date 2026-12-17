using Progix.Modules.Facturation.Endpoints;

namespace Progix.Modules.Facturation.Domain;

/// <summary>Contrôles d'un réajustement de la surface à la facturation (2026-12-17), sans base de données.</summary>
public static class Reajustements
{
    /// <summary>Surface réajustée la plus grande acceptée, en m² (garde-fou de saisie).</summary>
    public const decimal SurfaceMax = 1_000_000m;

    /// <summary>Message de refus, ou null si les réajustements sont recevables pour les dalles des bons facturés.</summary>
    public static string? Verifier(IReadOnlyCollection<ReajustementInput>? reajustements, IReadOnlySet<Guid> dallesFacturees)
    {
        if (reajustements is null || reajustements.Count == 0) return null;
        if (reajustements.GroupBy(r => r.DalleId).Any(g => g.Count() > 1)) return "Une dalle ne reçoit qu'un réajustement de surface par facture.";
        foreach (var r in reajustements)
        {
            if (!dallesFacturees.Contains(r.DalleId)) return "Un réajustement porte sur une dalle absente des bons facturés.";
            if (string.IsNullOrWhiteSpace(r.Type) || !TypesReajustement.Libelles.ContainsKey(r.Type))
                return $"Type de réajustement inconnu. Choisissez parmi : {string.Join(", ", TypesReajustement.Libelles.Values)}.";
            if (string.IsNullOrWhiteSpace(r.Motif)) return "Le motif du réajustement de surface est obligatoire.";
            if (r.Motif.Trim().Length > 500) return "Le motif du réajustement compte au plus 500 caractères.";
            if (r.Surface <= 0) return "La surface réajustée doit être supérieure à zéro.";
            if (r.Surface > SurfaceMax) return "La surface réajustée est trop grande.";
        }
        return null;
    }
}
