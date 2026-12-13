namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Tâche de fond quotidienne : recalcul de l'état des affaires d'après leurs pièces liées (lot 6) et purge des anciens avis (lot 0).
/// </summary>
public class RecalculAffaires(ServiceAvis avis)
{
    public async Task ExecuterAsync() => await avis.PurgerAsync();
}
