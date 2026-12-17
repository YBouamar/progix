using Microsoft.EntityFrameworkCore;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Projets.Endpoints;

/// <summary>
/// Filtres par colonne de la liste des projets (décidé le 2026-12-17), traduits en SQL. Clés de la barre de filtres de l'écran :
/// texte « contient », choix séparés par des virgules, dates `xxxDu` / `xxxAu`, nombres `xxxMin` / `xxxMax`, « oui » / « non ».
/// </summary>
public sealed class FiltresProjets
{
    public string? Code { get; init; }
    public string? Libelle { get; init; }
    public string? Client { get; init; }
    public string? Ville { get; init; }
    /// <summary>Types de construction (codes).</summary>
    public string? Type { get; init; }
    /// <summary>Nom d'un ingénieur en cours d'affectation (devis ou exécution).</summary>
    public string? Ingenieur { get; init; }
    public DateOnly? DateCreationDu { get; init; }
    public DateOnly? DateCreationAu { get; init; }
    public string? Bloque { get; init; }
    public int? DallesMin { get; init; }
    public int? DallesMax { get; init; }
    public decimal? SurfaceMin { get; init; }
    public decimal? SurfaceMax { get; init; }

    public async Task<IQueryable<Projet>> AppliquerAsync(IQueryable<Projet> q, ProjetsDbContext db, IPartenairesLookup partenaires)
    {
        if (!string.IsNullOrWhiteSpace(Code)) { var m = FiltresListe.Contient(Code); q = q.Where(p => EF.Functions.ILike(p.Code, m)); }
        if (!string.IsNullOrWhiteSpace(Libelle)) { var m = FiltresListe.Contient(Libelle); q = q.Where(p => EF.Functions.ILike(p.Libelle, m)); }
        if (!string.IsNullOrWhiteSpace(Ville)) { var m = FiltresListe.Contient(Ville); q = q.Where(p => EF.Functions.ILike(p.Ville ?? "", m)); }
        if (!string.IsNullOrWhiteSpace(Client)) { var ids = (await partenaires.RechercherAsync(Client.Trim())).ToList(); q = q.Where(p => ids.Contains(p.ClientId)); }
        if (FiltresListe.Valeurs(Type) is { Length: > 0 } types) q = q.Where(p => types.Contains(p.TypeConstruction));
        if (!string.IsNullOrWhiteSpace(Ingenieur))
        {
            var m = FiltresListe.Contient(Ingenieur);
            q = q.Where(p => db.Affectations.Any(a => a.ProjetId == p.Id && a.Fin == null && Fonctions.Ingenieurs.Contains(a.Fonction) && EF.Functions.ILike(a.UserNom, m)));
        }
        if (DateCreationDu is DateOnly du) q = q.Where(p => p.DateCreation >= du);
        if (DateCreationAu is DateOnly au) q = q.Where(p => p.DateCreation <= au);
        if (FiltresListe.OuiNon(Bloque) is bool b) q = q.Where(p => p.Bloque == b);
        if (DallesMin is int dmin) q = q.Where(p => db.Dalles.Count(d => d.ProjetId == p.Id) >= dmin);
        if (DallesMax is int dmax) q = q.Where(p => db.Dalles.Count(d => d.ProjetId == p.Id) <= dmax);
        if (SurfaceMin is decimal smin) q = q.Where(p => db.Dalles.Where(d => d.ProjetId == p.Id).Sum(d => (decimal?)d.Surface) >= smin);
        if (SurfaceMax is decimal smax) q = q.Where(p => (db.Dalles.Where(d => d.ProjetId == p.Id).Sum(d => (decimal?)d.Surface) ?? 0) <= smax);
        return q;
    }
}
