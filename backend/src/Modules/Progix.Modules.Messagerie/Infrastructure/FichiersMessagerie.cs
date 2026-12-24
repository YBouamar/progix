using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Modules.Messagerie.Infrastructure;

/// <summary>
/// Fichiers joints aux messages. La cible est un dépôt en préparation, visible de son seul auteur, puis le message envoyé, visible de qui peut le
/// lire. Un message envoyé ne gagne ni ne perd de fichier : il se supprime en entier.
/// </summary>
public class FichiersMessagerie(MessagerieDbContext db) : IContexteFichiers
{
    private const string Fige = "Un message envoyé ne change plus : supprimez-le pour retirer ses fichiers.";

    public string Contexte => ContextesReserves.Messagerie;
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) => true;

    public async Task<bool> VisibleAsync(ClaimsPrincipal user, Guid cibleId, CancellationToken ct = default) =>
        await DepotAsync(user, cibleId, ct) || await db.MessagesVisibles(user.UserId()).AnyAsync(m => m.Id == cibleId && m.SupprimeLe == null, ct);

    public Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default) => Task.FromResult<string?>(Fige);

    public async Task<string?> RefusPourAsync(ClaimsPrincipal user, Guid cibleId, string? categorie, CancellationToken ct = default) =>
        await DepotAsync(user, cibleId, ct) ? null : Fige;

    private Task<bool> DepotAsync(ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var moi = user.UserId();
        return db.Depots.AnyAsync(d => d.Id == id && d.AuteurId == moi, ct);
    }
}
