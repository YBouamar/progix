using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Fiche commerciale d'un partenaire déjà présent dans PROGIX (service transverse, gelé après le lot 0) : créée à la première utilisation
/// (réclamation, affaire, portefeuille), au statut client, sans commercial ni code tant que personne ne les renseigne. Pas de reprise massive.
/// </summary>
public class Fiches(CommercialDbContext db, IPartenairesLookup partenaires)
{
    /// <summary>Fiche du partenaire, créée si besoin ; null si le partenaire n'existe pas.</summary>
    public async Task<FicheCommerciale?> PourPartenaireAsync(Guid partenaireId, CancellationToken ct = default)
    {
        var fiche = await db.Fiches.FirstOrDefaultAsync(f => f.PartenaireId == partenaireId, ct);
        if (fiche is not null) return fiche;
        var noms = await partenaires.NomsAsync([partenaireId], ct);
        if (!noms.TryGetValue(partenaireId, out var nom)) return null;
        fiche = new FicheCommerciale
        {
            PartenaireId = partenaireId, RaisonSociale = nom, CleDoublon = Cle(nom), Statut = StatutsTiers.Client,
            StatutProspect = StatutsProspect.Qualifie, Source = "autre",
        };
        db.Fiches.Add(fiche);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Création simultanée de la même fiche : l'index unique sur le partenaire a parlé, on relit.
            db.Entry(fiche).State = EntityState.Detached;
            fiche = await db.Fiches.FirstAsync(f => f.PartenaireId == partenaireId, ct);
        }
        return fiche;
    }

    /// <summary>Nom normalisé pour le contrôle des doublons : sans accents, casse ni ponctuation.</summary>
    public static string Cle(string nom)
    {
        var d = nom.Normalize(System.Text.NormalizationForm.FormD);
        var s = new string(d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        return string.Join(' ', new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
