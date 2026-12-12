using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Infrastructure;

/// <summary>
/// Fichiers d'étude de la pré-exécution, rattachés au projet : ce sont ceux que les dessinateurs reprennent pour les plans d'exécution.
/// Déposés et retirés par ceux qui saisissent la pré-exécution, tant qu'elle n'est pas validée.
/// </summary>
public class FichiersPreExecution(DevisDbContext db) : IContexteFichiers
{
    public const string Code = "pre_execution";
    public string Contexte => Code;
    public string? FamillePiece => IContexteFichiers.FamilleProjet;
    public IReadOnlyList<string> Categories => [];
    public bool PeutDeposer(ClaimsPrincipal user) => Endpoints.PreExecutionEndpoints.PeutModifier(user);

    public async Task<string?> RefusAsync(Guid cibleId, string? categorie, CancellationToken ct = default) =>
        await db.PreExecutions.AsNoTracking().Where(p => p.ProjetId == cibleId).Select(p => p.Etat).FirstOrDefaultAsync(ct) switch
        {
            null => "Commencez la pré-exécution avant d'y joindre des fichiers d'étude.",
            EtatsPreExecution.Validee => "Pré-exécution validée : rouvrez-la pour changer ses fichiers d'étude.",
            _ => null,
        };
}
