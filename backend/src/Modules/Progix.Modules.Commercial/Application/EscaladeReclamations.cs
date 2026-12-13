namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Tâche de fond, toutes les 15 minutes : escalade au directeur commercial et au responsable des réclamations dont l'échéance de traitement
/// est dépassée, une seule fois par échéance. Lot 0 : enregistrée, vide ; le lot 8 la remplit.
/// </summary>
public class EscaladeReclamations
{
    public Task ExecuterAsync() => Task.CompletedTask;
}
