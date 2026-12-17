using Microsoft.EntityFrameworkCore;
using Progix.Modules.Devis.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Devis.Endpoints;

/// <summary>
/// Filtres par colonne de la liste des devis (décidé le 2026-12-17), en plus des filtres d'origine (état, ingénieur, commercial, projet, période).
/// Clés de la barre de filtres de l'écran : texte « contient », dates `xxxDu` / `xxxAu`, nombres `xxxMin` / `xxxMax`.
/// </summary>
public sealed class FiltresDevis
{
    public string? Numero { get; init; }
    /// <summary>Code ou libellé du projet.</summary>
    public string? Projet { get; init; }
    public string? Client { get; init; }
    public string? IngenieurNom { get; init; }
    public string? CommercialNom { get; init; }
    public DateOnly? EcheanceDu { get; init; }
    public DateOnly? EcheanceAu { get; init; }
    public decimal? MontantMin { get; init; }
    public decimal? MontantMax { get; init; }

    public async Task<IQueryable<DevisEntete>> AppliquerAsync(IQueryable<DevisEntete> q, IProjetsLookup projets, IPartenairesLookup partenaires)
    {
        if (!string.IsNullOrWhiteSpace(Numero)) { var m = FiltresListe.Contient(Numero); q = q.Where(d => EF.Functions.ILike(d.Numero, m)); }
        if (!string.IsNullOrWhiteSpace(IngenieurNom)) { var m = FiltresListe.Contient(IngenieurNom); q = q.Where(d => EF.Functions.ILike(d.IngenieurNom ?? "", m)); }
        if (!string.IsNullOrWhiteSpace(CommercialNom)) { var m = FiltresListe.Contient(CommercialNom); q = q.Where(d => EF.Functions.ILike(d.CommercialNom ?? "", m)); }
        if (!string.IsNullOrWhiteSpace(Projet)) { var ids = (await projets.RechercherAsync(Projet)).ToList(); q = q.Where(d => ids.Contains(d.ProjetId)); }
        if (!string.IsNullOrWhiteSpace(Client))
        {
            var ids = (await projets.DesClientsAsync([.. await partenaires.RechercherAsync(Client.Trim())])).ToList();
            q = q.Where(d => ids.Contains(d.ProjetId));
        }
        // Échéance = date du devis + durée de validité, calculée en SQL.
        if (EcheanceDu is DateOnly du) q = q.Where(d => d.DateDevis.AddDays(d.DureeValidite) >= du);
        if (EcheanceAu is DateOnly au) q = q.Where(d => d.DateDevis.AddDays(d.DureeValidite) <= au);
        if (MontantMin is decimal min) q = q.Where(d => d.TotalTTC >= min);
        if (MontantMax is decimal max) q = q.Where(d => d.TotalTTC <= max);
        return q;
    }
}
