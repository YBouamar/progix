using Microsoft.EntityFrameworkCore;
using Progix.Modules.Partenaires.Domain;
using Progix.SharedKernel;

namespace Progix.Modules.Partenaires.Endpoints;

/// <summary>Filtres par colonne de la liste des clients et partenaires (décidé le 2026-12-17), traduits en SQL.</summary>
public sealed class FiltresPartenaires
{
    /// <summary>Raison sociale, nom ou prénom.</summary>
    public string? Nom { get; init; }
    /// <summary>Catégorie : personne morale, physique ou autre (choix multiple).</summary>
    public string? Nature { get; init; }
    public string? Ville { get; init; }
    public string? Telephone { get; init; }
    /// <summary>ICE ou CIN.</summary>
    public string? Identifiant { get; init; }
    public int? ContactsMin { get; init; }
    public int? ContactsMax { get; init; }

    public IQueryable<Partenaire> Appliquer(IQueryable<Partenaire> q)
    {
        if (!string.IsNullOrWhiteSpace(Nom))
        {
            var m = FiltresListe.Contient(Nom);
            q = q.Where(p => EF.Functions.ILike(p.RaisonSociale ?? "", m) || EF.Functions.ILike(p.Nom ?? "", m) || EF.Functions.ILike(p.Prenom ?? "", m));
        }
        if (FiltresListe.Valeurs(Nature) is { Length: > 0 } natures) q = q.Where(p => natures.Contains(p.Nature));
        if (!string.IsNullOrWhiteSpace(Ville)) { var m = FiltresListe.Contient(Ville); q = q.Where(p => EF.Functions.ILike(p.Ville ?? "", m)); }
        if (!string.IsNullOrWhiteSpace(Telephone)) { var m = FiltresListe.Contient(Telephone); q = q.Where(p => EF.Functions.ILike(p.Telephone ?? "", m)); }
        if (!string.IsNullOrWhiteSpace(Identifiant)) { var m = FiltresListe.Contient(Identifiant); q = q.Where(p => EF.Functions.ILike(p.Ice ?? "", m) || EF.Functions.ILike(p.Cin ?? "", m)); }
        if (ContactsMin is int cmin) q = q.Where(p => p.Contacts.Count >= cmin);
        if (ContactsMax is int cmax) q = q.Where(p => p.Contacts.Count <= cmax);
        return q;
    }
}
