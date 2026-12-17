using Progix.SharedKernel;

namespace Progix.Modules.Synthese.Domain;

/// <summary>Règles de calcul des états de synthèse, sans base de données (testables).</summary>
public static class Calculs
{
    public static decimal EnDecimal(object? v) => v switch
    {
        decimal d => d,
        int i => i,
        long l => l,
        double x => (decimal)x,
        _ => 0,
    };

    /// <summary>Retard en jours d'une pièce échue (0 si l'échéance n'est pas passée ou absente).</summary>
    public static int Retard(DateOnly? echeance, DateOnly jour) => echeance is { } e && e < jour ? jour.DayNumber - e.DayNumber : 0;

    /// <summary>Âge en jours d'une pièce depuis sa date (jamais négatif).</summary>
    public static int Age(DateOnly date, DateOnly jour) => Math.Max(0, jour.DayNumber - date.DayNumber);

    /// <summary>
    /// Projet non livré : il a des zones commandées (devis validés non remplacés) qui ne sont sur aucun bon de livraison ou d'intervention.
    /// Renvoie null pour un projet sans commande ou entièrement livré. Le reste à livrer HT est le commandé HT moins le livré HT, jamais négatif.
    /// </summary>
    public static NonLivre? NonLivre(CommandeProjet? commande, LivraisonsProjet? livraisons)
    {
        if (commande is null || commande.DallesCommandees.Count == 0) return null;
        var livrees = livraisons?.DallesLivrees.ToHashSet() ?? [];
        var restantes = commande.DallesCommandees.Count(d => !livrees.Contains(d));
        if (restantes == 0) return null;
        var livre = livraisons?.LivreHT ?? 0;
        return new NonLivre(commande.DallesCommandees.Count, commande.DallesCommandees.Count - restantes, restantes, commande.NetHT, livre, Math.Max(0, commande.NetHT - livre));
    }

    /// <summary>Bons livrés non facturés : pièces ouvertes de type « bl_non_facture », valorisées en TTC comme leur future facture.</summary>
    public static IReadOnlyList<PieceOuverte> LivresNonFactures(IEnumerable<PieceOuverte> pieces) =>
        pieces.Where(p => p.Type == TypesPiece.BonNonFacture && p.ResteTTC > 0).OrderBy(p => p.Date).ThenBy(p => p.Numero).ToList();

    /// <summary>
    /// Factures non réglées : pièces ouvertes de type facture au reste positif. <paramref name="choix"/> : « echues » (échéance passée),
    /// « non_echues », ou null pour toutes.
    /// </summary>
    public static IReadOnlyList<PieceOuverte> NonReglees(IEnumerable<PieceOuverte> pieces, DateOnly jour, string? choix = null) =>
        pieces.Where(p => p.Type == TypesPiece.Facture && p.ResteTTC > 0)
            .Where(p => choix switch { "echues" => Retard(p.Echeance, jour) > 0, "non_echues" => Retard(p.Echeance, jour) == 0, _ => true })
            .OrderBy(p => p.Echeance ?? p.Date).ThenBy(p => p.Numero).ToList();

    /// <summary>Reste dû d'un projet : commandé (TTC des devis validés) moins avoirs moins encaissé (BUSINESS_RULES 9).</summary>
    public static decimal ResteDu(decimal commandeTtc, decimal avoirsTtc, decimal encaisse) => commandeTtc - avoirsTtc - encaisse;

    /// <summary>
    /// Taux de transformation des devis en pour cent : devis validés sur devis remis au client (envoyés, expirés, validés ou rejetés) ;
    /// un brouillon et une version remplacée ne comptent pas. Null sans devis remis.
    /// </summary>
    public static decimal? TauxTransformation(IEnumerable<string> etats)
    {
        var remis = etats.Where(e => e is "envoye" or "expire" or "valide" or "annule").ToList();
        return remis.Count == 0 ? null : Math.Round(remis.Count(e => e == "valide") * 100m / remis.Count, 1);
    }

    /// <summary>Avancement en pour cent : étapes faites sur étapes à faire, toutes zones confondues ; null sans étape.</summary>
    public static decimal? Avancement(IEnumerable<ZoneSynthese> zones)
    {
        var liste = zones.ToList();
        var total = liste.Sum(z => z.EtapesTotal);
        return total == 0 ? null : Math.Round(liste.Sum(z => Math.Min(z.EtapesFaites, z.EtapesTotal)) * 100m / total, 1);
    }

    /// <summary>Tranches de la balance âgée, les mêmes que la balance du recouvrement commercial (reprises d'Accroch', décision D14).</summary>
    public static readonly IReadOnlyList<(string Cle, string Libelle, int De)> Tranches =
    [
        ("t0", "Moins de 20 j", 0), ("t20", "20 à 40 j", 20), ("t40", "40 à 60 j", 40), ("t60", "60 à 90 j", 60),
        ("t90", "90 à 120 j", 90), ("t120", "120 à 180 j", 120), ("t180", "Plus de 180 j", 180),
    ];

    /// <summary>Rang de la tranche d'un âge en jours : chaque tranche commence à sa borne incluse.</summary>
    public static int Tranche(int jours)
    {
        for (var i = Tranches.Count - 1; i > 0; i--)
            if (jours >= Tranches[i].De) return i;
        return 0;
    }
}

/// <summary>Zones d'un projet non livré et montants HT.</summary>
public sealed record NonLivre(int ZonesCommandees, int ZonesLivrees, int ZonesRestantes, decimal CommandeHT, decimal LivreHT, decimal ResteHT);
