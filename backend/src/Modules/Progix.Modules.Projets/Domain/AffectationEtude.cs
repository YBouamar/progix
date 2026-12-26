using Progix.SharedKernel;

namespace Progix.Modules.Projets.Domain;

/// <summary>
/// Ancienne affectation d'un ingénieur à l'étude d'une dalle (du 2026-11-11 au 2026-12-26). Gardée en base pour l'historique, elle ne sert plus :
/// l'ingénieur d'étude est celui du projet (voir <see cref="EtudeProjet"/>).
/// </summary>
public class AffectationEtude : Entity
{
    public Guid DalleId { get; set; }
    public Guid UserId { get; set; }
    public string UserNom { get; set; } = "";
    public string AffectePar { get; set; } = "";
    public DateOnly Debut { get; set; }
    public DateOnly? Fin { get; set; }
    public string? RetirePar { get; set; }
}
