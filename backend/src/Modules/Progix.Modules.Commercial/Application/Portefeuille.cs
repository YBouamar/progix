using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;

namespace Progix.Modules.Commercial.Application;

/// <summary>
/// Portefeuille (lot 5, décision D13) : le commercial titulaire d'une fiche se tient par société (table <c>conditions_societe</c>), et chaque
/// changement est historisé (table <c>historique_portefeuille</c>) pour attribuer le CA d'une facture au titulaire de sa date (décision D2).
/// Une ligne d'historique couvre les jours de <c>Du</c> à <c>Au</c> inclus ; la ligne du titulaire actuel n'a pas de fin.
/// </summary>
public static class Portefeuille
{
    /// <summary>
    /// Met l'historique à jour pour un nouveau titulaire à partir de <paramref name="date"/> : la ligne ouverte est close la veille (ou supprimée
    /// si elle commençait le même jour), puis une ligne est ouverte pour le nouveau titulaire. Sans titulaire (désaffectation), rien n'est ouvert.
    /// Rend les lignes à ajouter et à supprimer ; ne fait rien si le titulaire ne change pas.
    /// </summary>
    public static (List<HistoriquePortefeuille> Ajouts, List<HistoriquePortefeuille> Suppressions) Historiser(
        IReadOnlyList<HistoriquePortefeuille> lignes, Guid ficheId, string entite, Guid? commercialId, string? nom, DateOnly date)
    {
        var ajouts = new List<HistoriquePortefeuille>();
        var suppressions = new List<HistoriquePortefeuille>();
        var ouverte = lignes.Where(l => l.Au is null).OrderByDescending(l => l.Du).FirstOrDefault();
        if (ouverte?.CommercialId == commercialId && commercialId is not null) return (ajouts, suppressions);
        if (ouverte is null && commercialId is null) return (ajouts, suppressions);
        if (ouverte is not null)
        {
            if (ouverte.Du >= date) suppressions.Add(ouverte);
            else ouverte.Au = date.AddDays(-1);
        }
        if (commercialId is { } id)
            ajouts.Add(new HistoriquePortefeuille { FicheId = ficheId, Entite = entite, CommercialId = id, CommercialNom = nom ?? "", Du = date });
        return (ajouts, suppressions);
    }

    /// <summary>Titulaire à une date (attribution du CA, décision D2) : la ligne qui couvre ce jour, ou null.</summary>
    public static HistoriquePortefeuille? TitulaireA(IEnumerable<HistoriquePortefeuille> lignes, DateOnly date) =>
        lignes.Where(l => l.Du <= date && (l.Au is null || l.Au >= date)).OrderByDescending(l => l.Du).FirstOrDefault();

    /// <summary>
    /// Affecte (ou désaffecte, <paramref name="commercialId"/> nul) la fiche chez une société, à partir d'une date, sans enregistrer. La ligne de
    /// conditions est créée au besoin. La région commerciale du membre de l'équipe se recopie sur une fiche qui n'en a pas (règle d'Accroch').
    /// Rend vrai si le titulaire change.
    /// </summary>
    public static async Task<bool> AffecterAsync(CommercialDbContext db, Guid ficheId, string entite, Guid? commercialId, string? nom, DateOnly date,
        CancellationToken ct = default)
    {
        var conditions = await db.Conditions.FirstOrDefaultAsync(c => c.FicheId == ficheId && c.Entite == entite, ct)
            ?? db.Conditions.Local.FirstOrDefault(c => c.FicheId == ficheId && c.Entite == entite);
        if (conditions is null)
        {
            if (commercialId is null) return false;
            conditions = new ConditionsSociete { FicheId = ficheId, Entite = entite };
            db.Conditions.Add(conditions);
        }
        var change = conditions.CommercialId != commercialId;
        conditions.CommercialId = commercialId;
        conditions.CommercialNom = commercialId is null ? null : nom;
        if (commercialId is { } id && conditions.RegionId is null)
            conditions.RegionId = await db.Equipe.Where(m => m.UserId == id).Select(m => m.RegionId).FirstOrDefaultAsync(ct);
        conditions.UpdatedAt = DateTime.UtcNow;

        var lignes = await db.Portefeuille.Where(h => h.FicheId == ficheId && h.Entite == entite).ToListAsync(ct);
        var (ajouts, suppressions) = Historiser(lignes, ficheId, entite, commercialId, nom, date);
        db.Portefeuille.RemoveRange(suppressions);
        db.Portefeuille.AddRange(ajouts);
        return change;
    }
}
