using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Avis de la cloche (service transverse, gelé après le lot 0). Les destinataires se désignent par personne ou par droit (« toutes les personnes
/// qui ont le droit X », à la place des rôles d'Accroch') ; un compte limité à une société n'est pas prévenu pour l'autre société.
/// </summary>
public class ServiceAvis(CommercialDbContext db, IUtilisateursLookup utilisateurs)
{
    /// <param name="entite">Société de la pièce concernée ; null : avis sans société.</param>
    public async Task AvertirAsync(IEnumerable<Guid> destinataires, string genre, string titre, string texte, string lien, string? entite, string? par, CancellationToken ct = default)
    {
        var ids = destinataires.Distinct().ToList();
        if (ids.Count == 0) return;
        if (entite is not null)
        {
            var imposees = await utilisateurs.EntitesImposeesAsync(ids, ct);
            ids = ids.Where(id => imposees.GetValueOrDefault(id) is not { } e || e == entite).ToList();
        }
        db.Avis.AddRange(ids.Select(id => new AvisCommercial { UserId = id, Genre = genre, Titre = titre, Texte = texte, Lien = lien, Par = par }));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Avis à toutes les personnes actives dont la fonction a la fonctionnalité au niveau demandé.</summary>
    public async Task AvertirDetenteursAsync(string fonctionnalite, string genre, string titre, string texte, string lien, string? entite, string? par,
        int niveau = Droits.Consultation, CancellationToken ct = default) =>
        await AvertirAsync((await utilisateurs.AvecDroitAsync(fonctionnalite, niveau, ct)).Select(u => u.Id), genre, titre, texte, lien, entite, par, ct);

    /// <summary>Efface les avis plus anciens que la durée de conservation (paramètre en mois).</summary>
    public async Task<int> PurgerAsync(CancellationToken ct = default)
    {
        var valeur = await db.Parametres.Where(p => p.Cle == ClesParametre.MoisAvis).Select(p => p.Valeur).FirstOrDefaultAsync(ct);
        var mois = int.TryParse(valeur, out var m) && m > 0 ? m : 6;
        var limite = DateTime.UtcNow.AddMonths(-mois);
        return await db.Avis.Where(a => a.CreatedAt < limite).ExecuteDeleteAsync(ct);
    }
}
