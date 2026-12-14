using Progix.SharedKernel;

namespace Progix.Modules.Devis.Domain;

/// <summary>
/// Ingénieur choisi sur un devis, lié à l'ingénieur du devis du projet (décidé le 2026-12-14) : le projet est la source de vérité.
/// Un nouveau devis reprend l'ingénieur du devis du projet ; choisir l'ingénieur sur un devis en brouillon règle celui du projet, et inversement.
/// Un devis émis garde l'ingénieur qui l'a établi.
/// </summary>
public static class IngenieurDuDevis
{
    /// <summary>Devis lu pour la reprise : projet, ingénieur choisi, création et état.</summary>
    public sealed record LigneReprise(Guid ProjetId, Guid IngenieurId, string Nom, DateTime CreeLe, string Etat);

    public sealed record Reprise(Guid ProjetId, Guid UserId, string Nom, DateOnly Debut);

    /// <summary>
    /// Reprise des devis existants : pour chaque projet, l'ingénieur du devis le plus récent (rejetés exclus) ; son affectation commence
    /// à la création du plus ancien devis du projet qui le porte. Le module Projets ne la retient que pour un projet sans ingénieur du devis.
    /// </summary>
    public static IReadOnlyList<Reprise> Reprendre(IEnumerable<LigneReprise> devis) =>
        devis.Where(d => d.Etat != EtatsDevis.Annule).GroupBy(d => d.ProjetId).Select(g =>
        {
            var dernier = g.OrderByDescending(d => d.CreeLe).First();
            var debut = g.Where(d => d.IngenieurId == dernier.IngenieurId).Min(d => d.CreeLe);
            return new Reprise(g.Key, dernier.IngenieurId, dernier.Nom, DateOnly.FromDateTime(debut));
        }).ToList();

    /// <summary>Ingénieur d'un nouveau devis : celui du projet ; à défaut, celui proposé (le créateur s'il est ingénieur, ou celui du devis copié).</summary>
    public static PersonneAffectee? PourNouveau(PersonneAffectee? duProjet, PersonneAffectee? propose) => duProjet ?? propose;
}
