namespace Progix.Modules.Commercial.Application;

/// <summary>Tâche de fond hebdomadaire : photo de la balance âgée du jour, par client et par société (décision D14). Lot 0 : vide ; lot 10.</summary>
public class PhotoBalanceHebdo
{
    public Task ExecuterAsync() => Task.CompletedTask;
}
