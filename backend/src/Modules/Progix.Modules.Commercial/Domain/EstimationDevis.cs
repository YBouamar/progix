namespace Progix.Modules.Commercial.Domain;

/// <summary>Devis validé servant de référence : activité et type de construction de son projet, date de validation, net HT et surface (m²).</summary>
public sealed record ReferencePrix(string Activite, string TypeConstruction, DateTime ValideLe, decimal NetHT, decimal Surface);

/// <summary>Estimation d'une prestation : base retenue (type, activite ou aucune), nombre de devis, prix moyen au m² et montant HT.</summary>
public sealed record EstimationActivite(string Activite, string Base, int Devis, decimal? PrixM2, decimal? MontantHT);

/// <summary>Estimation d'une demande : détail par prestation, total HT et TTC (null si une prestation manque d'historique) et devis retenus.</summary>
public sealed record Estimation(IReadOnlyList<EstimationActivite> Activites, decimal? MontantHT, decimal? MontantTTC, int Devis)
{
    public bool Disponible => MontantHT is not null;
}

/// <summary>
/// Estimation indicative du montant d'une demande de devis (règle validée par Yassine le 2026-12-14) :
/// <list type="bullet">
/// <item>surface × prix moyen au m² des devis validés des 12 derniers mois, de la même activité et du même type de construction ;</item>
/// <item>moins de 3 devis : élargie à l'activité seule (tous types) ; toujours moins de 3 : pas d'estimation (« pas assez d'historique ») ;</item>
/// <item>plusieurs prestations : estimations additionnées ; le total n'existe que si chaque prestation a la sienne ;</item>
/// <item>prix moyen au m² = moyenne des prix au m² de chaque devis (net HT ÷ surface chiffrée), un devis sans surface est écarté ;</item>
/// <item>TTC au taux de 20 %, sans tenir compte d'une exonération du client (montant indicatif).</item>
/// </list>
/// </summary>
public static class EstimationDevis
{
    public const int Minimum = 3;
    public const int Mois = 12;
    public const decimal TauxTva = 0.20m;
    public const string BaseType = "type", BaseActivite = "activite", BaseAucune = "aucune";

    public static Estimation Estimer(decimal surface, string typeConstruction, IEnumerable<string> activites, IEnumerable<ReferencePrix> references, DateTime maintenant)
    {
        var depuis = maintenant.AddMonths(-Mois);
        var retenues = references.Where(r => r.ValideLe >= depuis && r.ValideLe <= maintenant && r.Surface > 0).ToList();
        var detail = new List<EstimationActivite>();
        foreach (var activite in activites.Distinct())
        {
            var parActivite = retenues.Where(r => r.Activite == activite).ToList();
            var parType = parActivite.Where(r => r.TypeConstruction == typeConstruction).ToList();
            var (base_, liste) = parType.Count >= Minimum ? (BaseType, parType) : parActivite.Count >= Minimum ? (BaseActivite, parActivite) : (BaseAucune, []);
            if (liste.Count == 0)
            {
                detail.Add(new(activite, BaseAucune, 0, null, null));
                continue;
            }
            var prix = Math.Round(liste.Average(r => r.NetHT / r.Surface), 2);
            detail.Add(new(activite, base_, liste.Count, prix, Math.Round(prix * surface, 2)));
        }
        var complet = detail.Count > 0 && detail.All(d => d.MontantHT is not null);
        var ht = complet ? detail.Sum(d => d.MontantHT!.Value) : (decimal?)null;
        return new(detail, ht, ht is { } h ? Math.Round(h * (1 + TauxTva), 2) : null, detail.Sum(d => d.Devis));
    }
}

/// <summary>Indicateurs de l'écran des demandes de devis : durée moyenne de réponse, demandes en attente et en retard.</summary>
public sealed record IndicateursDemandes(decimal? DureeMoyenneJours, int Decidees, int EnAttente, int EnRetard, int Seuil);

/// <summary>
/// Durée de réponse aux demandes de devis (décidé le 2026-12-14) : temps entre la création et la décision (validation ou annulation),
/// moyenne en jours des demandes décidées des 6 derniers mois. Une demande en attente depuis plus que le seuil (jours, réglé par le chef de projet,
/// 3 par défaut) est en retard.
/// </summary>
public static class DelaisDemandes
{
    public const int SeuilParDefaut = 3;
    public const int MoisIndicateur = 6;

    public static bool EnRetard(string statut, DateTime creeLe, int seuilJours, DateTime maintenant) =>
        statut == StatutsDemandeDevis.EnAttente && (maintenant - creeLe).TotalDays > seuilJours;

    public static IndicateursDemandes Calculer(IEnumerable<(string Statut, DateTime CreeLe, DateTime? DecideLe)> demandes, int seuilJours, DateTime maintenant)
    {
        var liste = demandes.ToList();
        var depuis = maintenant.AddMonths(-MoisIndicateur);
        var decidees = liste.Where(d => d.Statut != StatutsDemandeDevis.EnAttente && d.DecideLe is { } le && le >= depuis).ToList();
        var moyenne = decidees.Count == 0 ? (decimal?)null
            : Math.Round((decimal)decidees.Average(d => (d.DecideLe!.Value - d.CreeLe).TotalDays), 1);
        return new(moyenne, decidees.Count, liste.Count(d => d.Statut == StatutsDemandeDevis.EnAttente),
            liste.Count(d => EnRetard(d.Statut, d.CreeLe, seuilJours, maintenant)), seuilJours);
    }
}
