using System.Globalization;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Domain;

/// <summary>
/// Cession entre sociétés du groupe (lot 2 BECOMAR) : une vente du vendeur à la fiche client de l'acheteur a son reflet chez l'acheteur,
/// une commande d'achat au vendeur et une réception par bon de livraison. Règles pures, testables sans base.
/// </summary>
public static class Cession
{
    /// <summary>Vente du vendeur du groupe à la fiche client de l'acheteur.</summary>
    public static bool Est(string entite, string? entiteGroupeClient) =>
        entite == CessionGroupe.Vendeur && entiteGroupeClient == CessionGroupe.Acheteur;

    /// <summary>Motif de refus d'une vente à une société du groupe autre que la cession prévue (une société ne se vend pas à elle-même).</summary>
    public static string? RefusClient(string entite, string? entiteGroupeClient, string nomClient) =>
        entiteGroupeClient is null || Est(entite, entiteGroupeClient) ? null
        : entiteGroupeClient == entite ? $"La fiche {nomClient} représente {Entites.Labels[entite]} : une société ne se vend pas à elle-même."
        : $"Une vente de {Entites.Labels[entite]} à {nomClient} n'est pas prévue : seule {Entites.Labels[CessionGroupe.Vendeur]} cède ses articles à {Entites.Labels[CessionGroupe.Acheteur]}.";

    /// <summary>Lignes de la commande d'achat de l'acheteur : celles de la commande du vendeur, au prix de cession (prix hors taxe saisi sur la commande).</summary>
    public static List<LigneAchat> LignesAchat(DocumentVente commande) =>
        commande.Lignes.OrderBy(l => l.CreatedAt).Select(l => new LigneAchat
        {
            ArticleId = l.ArticleId, Code = l.Code, Designation = l.Designation, Unite = l.Unite, Quantite = l.Quantite, PrixUnitaire = l.PrixUnitaire, CessionLigneId = l.Id,
        }).ToList();

    /// <summary>
    /// Annulation d'une facture de cession : sa facture fournisseur disparaît chez l'acheteur, sauf si les paiements déjà faits dépassent alors
    /// le total des autres factures fournisseur de la commande (le paiement couvrait cette facture).
    /// </summary>
    public static string? RefusAnnulationFacture(CommandeAchat achat, FactureFournisseur reflet)
    {
        var autres = achat.Factures.Where(f => f.Id != reflet.Id).Sum(f => f.MontantTTC);
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        return achat.Paye > autres
            ? $"{Entites.Labels[achat.Entite]} a déjà payé {achat.Paye.ToString("N2", fr)} DH sur la commande d'achat {achat.Numero}, plus que ses autres factures ({autres.ToString("N2", fr)} DH) : annulez d'abord ce paiement."
            : null;
    }

    /// <summary>Lignes de la commande d'achat reçues par un bon de livraison du vendeur, ou le motif de refus.</summary>
    public static (List<(LigneAchat Ligne, decimal Quantite)>? Recues, string? Refus) Recues(CommandeAchat achat, DocumentVente livraison)
    {
        var recues = new List<(LigneAchat, decimal)>();
        foreach (var l in livraison.Lignes)
        {
            var ligne = achat.Lignes.FirstOrDefault(a => a.CessionLigneId is not null && a.CessionLigneId == l.SourceLigneId);
            if (ligne is null) return (null, $"« {l.Designation} » n'a pas de ligne dans la commande d'achat {achat.Numero}.");
            if (Reception.Refus(ligne, l.Quantite) is { } refus) return (null, refus);
            recues.Add((ligne, l.Quantite));
        }
        return (recues, null);
    }
}
