using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Endpoints;

/// <summary>Filtres par colonne de la liste des prospects (décidé le 2026-12-17), en plus de la recherche, de la source, du statut et du commercial.</summary>
public sealed class FiltresProspects
{
    public string? RaisonSociale { get; init; }
    public string? Ville { get; init; }
    /// <summary>Nom ou fonction du contact.</summary>
    public string? Contact { get; init; }
    /// <summary>Produits d'intérêt (codes, choix multiple) : au moins un en commun.</summary>
    public string? Produit { get; init; }
    public DateOnly? CreeLeDu { get; init; }
    public DateOnly? CreeLeAu { get; init; }

    public IQueryable<FicheCommerciale> Appliquer(IQueryable<FicheCommerciale> q)
    {
        if (!string.IsNullOrWhiteSpace(RaisonSociale)) { var m = FiltresListe.Contient(RaisonSociale); q = q.Where(f => EF.Functions.ILike(f.RaisonSociale, m)); }
        if (!string.IsNullOrWhiteSpace(Ville)) { var m = FiltresListe.Contient(Ville); q = q.Where(f => EF.Functions.ILike(f.Ville ?? "", m)); }
        if (!string.IsNullOrWhiteSpace(Contact)) { var m = FiltresListe.Contient(Contact); q = q.Where(f => EF.Functions.ILike(f.ContactNom ?? "", m) || EF.Functions.ILike(f.ContactFonction ?? "", m)); }
        if (FiltresListe.Valeurs(Produit) is { Length: > 0 } produits) q = q.Where(f => f.ProduitsInteret.Any(p => produits.Contains(p)));
        if (CreeLeDu is DateOnly du) { var d = du.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); q = q.Where(f => f.CreatedAt >= d); }
        if (CreeLeAu is DateOnly au) { var d = au.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); q = q.Where(f => f.CreatedAt < d); }
        return q;
    }
}
