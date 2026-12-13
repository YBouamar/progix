using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Infrastructure;

/// <summary>Un projet réaffecté à l'autre société emmène ses affaires liées et ses réclamations (le code de l'affaire ne change pas).</summary>
public class ReaffectationCommercial(CommercialDbContext db) : IReaffectationEntite
{
    public async Task ReaffecterAsync(ProjetResume projet, string ancienneEntite, string par, CancellationToken ct = default)
    {
        var affaires = await db.Liens.Where(l => l.Type == TypesPiece.Projet && l.CibleId == projet.Id).Select(l => l.AffaireId).ToListAsync(ct);
        foreach (var a in await db.Affaires.Where(a => affaires.Contains(a.Id) && a.Entite != projet.Entite).ToListAsync(ct))
        {
            a.Entite = projet.Entite;
            db.Activites.Add(new ActiviteCommerciale
            {
                Type = TypesActivite.Note, AffaireId = a.Id, AuteurNom = par,
                Contenu = $"Projet {projet.Code} réaffecté à {Entites.Labels.GetValueOrDefault(projet.Entite, projet.Entite)} : l'affaire le suit.",
            });
        }
        foreach (var r in await db.Reclamations.Where(r => r.ProjetId == projet.Id && r.Entite != projet.Entite).ToListAsync(ct))
            r.Entite = projet.Entite;
        await db.SaveChangesAsync(ct);
    }
}
