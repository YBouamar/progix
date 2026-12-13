namespace Progix.Modules.Commercial.Domain;

/// <summary>
/// Pipeline d'une affaire (lot 6) : dates fixées à chaque statut (règles d'Accroch'), statuts automatiques d'après les pièces liées
/// (décision D4) et concrétisation (décision D16). Règles pures, testables sans base.
/// <list type="bullet">
/// <item>Vers l'avant : devis lié envoyé (vente directe : devis signé) donne « devis remis » ; devis lié validé ou commande de vente créée donne
/// « accrochée » ; toutes les zones du devis validé ont leur bon, ou toute la commande est livrée, donne « concrétisée ».</item>
/// <item>En recul (plus aucun devis validé ni commande en cours parmi les pièces liées) : une affaire accrochée ou concrétisée revient à
/// « négociation », jamais à « ratée » ; une affaire concrétisée qui n'est plus entièrement livrée redevient « accrochée ».</item>
/// <item>Une affaire sans lien suit ses statuts saisis à la main ; une affaire ratée n'est jamais modifiée d'office.</item>
/// </list>
/// </summary>
public static class Pipeline
{
    /// <summary>Statuts qu'une personne choisit à la main : « concrétisée » est automatique (D16), « ratée » passe par la clôture avec motif.</summary>
    public static readonly IReadOnlyList<string> SaisisALaMain =
        [StatutsAffaire.Contact, StatutsAffaire.EnEtude, StatutsAffaire.DevisRemis, StatutsAffaire.Negociation, StatutsAffaire.Accrochee];

    public static readonly IReadOnlyDictionary<string, string> Libelles = new Dictionary<string, string>
    {
        [StatutsAffaire.Contact] = "Contact", [StatutsAffaire.EnEtude] = "En étude", [StatutsAffaire.DevisRemis] = "Devis remis",
        [StatutsAffaire.Negociation] = "Négociation", [StatutsAffaire.Accrochee] = "Accrochée", [StatutsAffaire.Concretisee] = "Concrétisée",
        [StatutsAffaire.Ratee] = "Ratée",
    };

    public static string Libelle(string statut) => Libelles.GetValueOrDefault(statut, statut);

    /// <summary>Rang dans le pipeline (contact = 0, concrétisée = 5) ; « ratée » et un code inconnu valent -1.</summary>
    public static int Rang(string? statut)
    {
        for (var i = 0; i < StatutsAffaire.Pipeline.Count; i++)
            if (StatutsAffaire.Pipeline[i] == statut) return i;
        return -1;
    }

    public static bool EstGagnee(string statut) => StatutsAffaire.Gagnes.Contains(statut);

    /// <summary>
    /// Applique un statut du pipeline et ses dates (règles d'Accroch') : « en étude » fixe le début d'étude, « devis remis » la date d'offre
    /// s'ils sont vides ; « accrochée » ou « concrétisée » fixe accroche et clôture et efface la perte et la prochaine action ; un autre statut
    /// efface les dates d'accroche et de clôture (retour en arrière).
    /// </summary>
    public static void Appliquer(Affaire a, string statut, DateOnly date)
    {
        if (statut == StatutsAffaire.EnEtude) a.DebutEtude ??= date;
        if (statut == StatutsAffaire.DevisRemis) a.DateOffre ??= date;
        if (EstGagnee(statut))
        {
            a.DateAccroche ??= date;
            a.DateCloture ??= date;
            a.MotifPerte = a.MotifPerteDetail = a.ProduitPerdu = a.JustificatifPerte = null;
            a.ConcurrentId = null;
            a.ProchaineAction = null;
            a.ProchaineActionDate = null;
        }
        else
        {
            a.DateAccroche = null;
            a.DateCloture = null;
        }
        a.Statut = statut;
        a.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Clôture « ratée » : motif obligatoire (contrôlé par l'appelant), date de clôture du jour, plus d'accroche ni de prochaine action.</summary>
    public static void Perdre(Affaire a, string motif, string? detail, Guid? concurrentId, string? produitPerdu, string? justificatif, string? observations, DateOnly date)
    {
        a.Statut = StatutsAffaire.Ratee;
        a.MotifPerte = motif;
        a.MotifPerteDetail = detail;
        a.ConcurrentId = concurrentId;
        a.ProduitPerdu = produitPerdu;
        a.JustificatifPerte = justificatif;
        a.ObservationsTC = observations ?? a.ObservationsTC;
        a.DateCloture = date;
        a.DateAccroche = null;
        a.ProchaineAction = null;
        a.ProchaineActionDate = null;
        a.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Commande retenue pour l'affaire : devis validé d'un projet lié, ou commande de vente en cours ; livrée ou non.</summary>
    public sealed record Commande(DateOnly Le, bool Livree);

    /// <summary>
    /// État des pièces liées à une affaire (lecture, source de vérité). Seules comptent les pièces du client et de la société de l'affaire,
    /// d'un projet non supprimé.
    /// </summary>
    /// <param name="ALiens">L'affaire a au moins un lien : ses pièces font foi.</param>
    /// <param name="RemisLe">Premier envoi d'un devis lié (signature pour un devis de vente), ou null.</param>
    /// <param name="Commandes">Devis validés des projets liés et commandes de vente en cours.</param>
    public sealed record EtatPieces(bool ALiens, DateOnly? RemisLe, IReadOnlyList<Commande> Commandes)
    {
        public static readonly EtatPieces SansLien = new(false, null, []);

        public bool DevisRemis => RemisLe is not null || Commandes.Count > 0;
        public bool Accrochee => Commandes.Count > 0;

        /// <summary>Concrétisée (D16) : chaque commande retenue est entièrement livrée.</summary>
        public bool Concretisee => Commandes.Count > 0 && Commandes.All(c => c.Livree);

        public DateOnly? AccrocheeLe => Commandes.Count > 0 ? Commandes.Min(c => c.Le) : null;

        /// <summary>Statut que prouvent les pièces, ou null si elles ne prouvent rien.</summary>
        public string? Niveau => Concretisee ? StatutsAffaire.Concretisee : Accrochee ? StatutsAffaire.Accrochee : DevisRemis ? StatutsAffaire.DevisRemis : null;
    }

    /// <summary>Changement décidé par la lecture des pièces : nouveau statut (null : rien ne change), et vrai pour un recul (activité et avis).</summary>
    public sealed record Decision(string? Statut, bool Recul)
    {
        public static readonly Decision Rien = new(null, false);
    }

    /// <summary>Statut automatique d'après les pièces liées (D4, D16). Voir la description de la classe.</summary>
    public static Decision Decider(string actuel, EtatPieces e)
    {
        if (actuel == StatutsAffaire.Ratee || !e.ALiens) return Decision.Rien;
        var niveau = e.Niveau;
        if (niveau is not null && Rang(niveau) > Rang(actuel)) return new(niveau, false);
        if (EstGagnee(actuel) && !e.Accrochee) return new(StatutsAffaire.Negociation, true);
        if (actuel == StatutsAffaire.Concretisee && !e.Concretisee) return new(StatutsAffaire.Accrochee, false);
        return Decision.Rien;
    }

    /// <summary>
    /// Refus d'un changement de statut à la main, ou null. Concrétisée et ratée ne se choisissent pas ici. Quand des pièces sont liées, elles font
    /// foi : pas d'accroche sans devis validé ni commande, pas de retour en arrière tant qu'un devis lié est validé ou une commande en cours.
    /// </summary>
    public static string? RefusManuel(string actuel, string cible, EtatPieces e)
    {
        if (cible == StatutsAffaire.Concretisee) return "Une affaire devient concrétisée d'elle-même, quand toutes les zones du devis validé ont leur bon ou que toute la commande est livrée.";
        if (cible == StatutsAffaire.Ratee) return "Une affaire ratée se clôt avec son motif de perte.";
        if (!SaisisALaMain.Contains(cible)) return "Statut d'affaire inconnu.";
        if (!e.ALiens) return null;
        if (EstGagnee(cible) && !e.Accrochee)
            return "Les pièces liées font foi : l'affaire sera accrochée à la validation du devis lié ou à la création de la commande de vente.";
        if (e.Accrochee && !EstGagnee(cible))
            return "Les pièces liées font foi : un devis lié est validé ou une commande de vente est en cours, l'affaire reste accrochée.";
        if (actuel == StatutsAffaire.Concretisee && e.Concretisee)
            return "Les pièces liées font foi : toute la commande est livrée, l'affaire reste concrétisée.";
        return null;
    }

    /// <summary>Refus de la clôture « ratée » quand une pièce liée est validée ou commandée, ou null.</summary>
    public static string? RefusPerte(EtatPieces e) => e.ALiens && e.Accrochee
        ? "Un devis lié est validé ou une commande de vente est en cours : rejetez le devis ou annulez la commande avant de clore l'affaire comme ratée."
        : null;
}
