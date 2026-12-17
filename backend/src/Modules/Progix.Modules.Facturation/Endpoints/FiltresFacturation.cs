using Microsoft.EntityFrameworkCore;
using Progix.Modules.Facturation.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Facturation.Endpoints;

/// <summary>
/// Filtres par colonne de la liste des factures (décidé le 2026-12-17). Clés de la barre de filtres de l'écran :
/// texte « contient », choix séparés par des virgules, dates `xxxDu` / `xxxAu`, nombres `xxxMin` / `xxxMax`.
/// Le réglé et le reste dépendent de l'imputation des encaissements : ils se filtrent après elle, en mémoire.
/// </summary>
public sealed class FiltresFactures
{
    public string? Numero { get; init; }
    public string? Projet { get; init; }
    public string? Client { get; init; }
    public string? Origine { get; init; }
    public DateOnly? DateFactureDu { get; init; }
    public DateOnly? DateFactureAu { get; init; }
    public DateOnly? EcheanceDu { get; init; }
    public DateOnly? EcheanceAu { get; init; }
    public decimal? MontantMin { get; init; }
    public decimal? MontantMax { get; init; }
    public decimal? RegleMin { get; init; }
    public decimal? RegleMax { get; init; }
    public decimal? ResteMin { get; init; }
    public decimal? ResteMax { get; init; }

    public IQueryable<Facture> Appliquer(IQueryable<Facture> q)
    {
        if (!string.IsNullOrWhiteSpace(Numero)) { var m = FiltresListe.Contient(Numero); q = q.Where(f => EF.Functions.ILike(f.Numero, m)); }
        if (!string.IsNullOrWhiteSpace(Projet)) { var m = FiltresListe.Contient(Projet); q = q.Where(f => EF.Functions.ILike(f.ProjetCode, m) || EF.Functions.ILike(f.ProjetLibelle, m)); }
        if (!string.IsNullOrWhiteSpace(Client)) { var m = FiltresListe.Contient(Client); q = q.Where(f => EF.Functions.ILike(f.ClientNom, m)); }
        if (!string.IsNullOrWhiteSpace(Origine)) { var m = FiltresListe.Contient(Origine); q = q.Where(f => EF.Functions.ILike(f.Origine, m)); }
        if (DateFactureDu is DateOnly d1) q = q.Where(f => f.DateFacture >= d1);
        if (DateFactureAu is DateOnly d2) q = q.Where(f => f.DateFacture <= d2);
        if (EcheanceDu is DateOnly e1) q = q.Where(f => f.Echeance >= e1);
        if (EcheanceAu is DateOnly e2) q = q.Where(f => f.Echeance <= e2);
        if (MontantMin is decimal min) q = q.Where(f => f.TotalTTC >= min);
        if (MontantMax is decimal max) q = q.Where(f => f.TotalTTC <= max);
        return q;
    }

    /// <summary>Filtres posés sur les montants imputés (réglé, reste), après le calcul de l'imputation.</summary>
    public bool Garde(Facture f) =>
        (RegleMin is not decimal rmin || f.Regle >= rmin) && (RegleMax is not decimal rmax || f.Regle <= rmax)
        && (ResteMin is not decimal smin || f.Reste >= smin) && (ResteMax is not decimal smax || f.Reste <= smax);
}

/// <summary>Filtres par colonne de la liste des bons de livraison (décidé le 2026-12-17).</summary>
public sealed class FiltresLivraisons
{
    public string? Numero { get; init; }
    public string? Projet { get; init; }
    public string? Client { get; init; }
    public DateOnly? DateLivraisonDu { get; init; }
    public DateOnly? DateLivraisonAu { get; init; }
    public decimal? SurfaceMin { get; init; }
    public decimal? SurfaceMax { get; init; }
    /// <summary>« oui » : bon déjà facturé ; « non » : à facturer.</summary>
    public string? Facture { get; init; }
    /// <summary>« oui » : bons d'intervention seulement ; « non » : bons de livraison seulement.</summary>
    public string? Intervention { get; init; }

    public async Task<IQueryable<BonLivraison>> AppliquerAsync(IQueryable<BonLivraison> q, IProjetsLookup projets, IPartenairesLookup partenaires)
    {
        if (!string.IsNullOrWhiteSpace(Numero)) { var m = FiltresListe.Contient(Numero); q = q.Where(b => EF.Functions.ILike(b.Numero, m)); }
        if (!string.IsNullOrWhiteSpace(Projet)) { var ids = (await projets.RechercherAsync(Projet)).ToList(); q = q.Where(b => ids.Contains(b.ProjetId)); }
        if (!string.IsNullOrWhiteSpace(Client))
        {
            var ids = (await projets.DesClientsAsync([.. await partenaires.RechercherAsync(Client.Trim())])).ToList();
            q = q.Where(b => ids.Contains(b.ProjetId));
        }
        if (DateLivraisonDu is DateOnly du) q = q.Where(b => b.DateLivraison >= du);
        if (DateLivraisonAu is DateOnly au) q = q.Where(b => b.DateLivraison <= au);
        if (SurfaceMin is decimal min) q = q.Where(b => b.Surface >= min);
        if (SurfaceMax is decimal max) q = q.Where(b => b.Surface <= max);
        if (FiltresListe.OuiNon(Facture) is bool fa) q = q.Where(b => (b.FactureId != null) == fa);
        if (FiltresListe.OuiNon(Intervention) is bool bi) q = q.Where(b => b.Intervention == bi);
        return q;
    }
}
