using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Filtres par colonne des listes de dalles de travail (études, plans d'exécution, chantier), décidés le 2026-12-17.
/// Ils s'appliquent aux deux sources de la jointure dalle-projet, avant elle, pour rester en SQL.
/// </summary>
public sealed class FiltresDalles
{
    /// <summary>Code ou libellé du projet (clé distincte de « projet », qui ouvre une dalle depuis le tableau de bord).</summary>
    public string? NomProjet { get; init; }
    public string? Ville { get; init; }
    /// <summary>Sociétés (choix multiple).</summary>
    public string? Societe { get; init; }
    /// <summary>Bloc, immeuble ou détail de la dalle.</summary>
    public string? Zone { get; init; }
    public int? NiveauMin { get; init; }
    public int? NiveauMax { get; init; }
    public decimal? SurfaceMin { get; init; }
    public decimal? SurfaceMax { get; init; }

    public IQueryable<Dalle> Dalles(IQueryable<Dalle> q)
    {
        if (!string.IsNullOrWhiteSpace(Zone))
        {
            var m = FiltresListe.Contient(Zone);
            q = q.Where(d => EF.Functions.ILike(d.Bloc ?? "", m) || EF.Functions.ILike(d.Immeuble ?? "", m) || EF.Functions.ILike(d.Detail ?? "", m));
        }
        if (NiveauMin is int nmin) q = q.Where(d => d.Niveau >= nmin);
        if (NiveauMax is int nmax) q = q.Where(d => d.Niveau <= nmax);
        if (SurfaceMin is decimal smin) q = q.Where(d => d.Surface >= smin);
        if (SurfaceMax is decimal smax) q = q.Where(d => d.Surface <= smax);
        return q;
    }

    public IQueryable<Projet> Projets(IQueryable<Projet> q)
    {
        if (!string.IsNullOrWhiteSpace(NomProjet)) { var m = FiltresListe.Contient(NomProjet); q = q.Where(p => EF.Functions.ILike(p.Code, m) || EF.Functions.ILike(p.Libelle, m)); }
        if (!string.IsNullOrWhiteSpace(Ville)) { var m = FiltresListe.Contient(Ville); q = q.Where(p => EF.Functions.ILike(p.Ville ?? "", m)); }
        if (FiltresListe.Valeurs(Societe) is { Length: > 0 } ents) q = q.Where(p => ents.Contains(p.Entite));
        return q;
    }
}
