using Microsoft.EntityFrameworkCore;
using Progix.Modules.Negoce.Domain;
using Progix.Modules.Negoce.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Negoce.Application;

/// <summary>
/// Sortie du stock des lots livrés aux zones d'un projet hors post-tension (lot 4, étape 5). Projet de BECOMAR : sortie du stock de BECOMAR.
/// Projet d'AFRICA PT : cession automatique (décidé le 2026-12-12) : commande et bon de livraison de BECOMAR à la fiche AFRICA PT au prix de vente
/// de BECOMAR, réception chez AFRICA PT (lot 2), puis sortie du stock d'AFRICA PT pour le bon du projet.
/// </summary>
public class LivraisonLots(NegoceDbContext db, GestionStock stock, Numeros numeros, CessionsGroupe cessions, IPartenairesLookup partenaires) : ILivraisonLots
{
    public const string Piece = "livraison_projet";

    public async Task<string?> VerifierAsync(string entiteProjet, IReadOnlyList<ArticleQuantite> articles, CancellationToken ct = default)
    {
        var groupes = Regrouper(articles);
        if (groupes.Count == 0) return null;
        var ids = groupes.Keys.ToList();
        var noms = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Designation, ct);
        foreach (var (id, q) in groupes)
        {
            var enStock = await stock.StockAsync(id, Production.Entite, ct);
            if (enStock < q) return $"« {noms.GetValueOrDefault(id, "article")} » : {q:0.####} à livrer, le stock de {Entites.Labels[Production.Entite]} n'en a que {enStock:0.####}.";
        }
        if (entiteProjet == Production.Entite) return null;
        if (await partenaires.FicheGroupeAsync(CessionGroupe.Acheteur, ct) is null) return $"La fiche client {Entites.Labels[CessionGroupe.Acheteur]} est introuvable : relancez l'application pour la recréer.";
        var prix = await GestionStock.PrixVenteAsync(db, ids, Production.Entite, ct);
        if (groupes.Keys.FirstOrDefault(id => prix.GetValueOrDefault(id) <= 0) is var sansPrix && sansPrix != Guid.Empty)
            return $"« {noms.GetValueOrDefault(sansPrix, "article")} » n'a pas de prix de vente {Entites.Labels[Production.Entite]} : il fixe le prix de la cession automatique vers {Entites.Labels[CessionGroupe.Acheteur]}.";
        return null;
    }

    public async Task<string?> LivrerAsync(ProjetResume projet, string bonLivraison, DateOnly date, IReadOnlyList<ArticleQuantite> articles, string par, CancellationToken ct = default)
    {
        var groupes = Regrouper(articles);
        if (groupes.Count == 0) return null;
        if (await VerifierAsync(projet.Entite, articles, ct) is { } refus) return refus;
        var liste = await db.Articles.Include(a => a.Unite).Where(a => groupes.Keys.Contains(a.Id)).ToListAsync(ct);
        var motif = $"Livraison {bonLivraison}, projet {projet.Code}";
        if (projet.Entite == Production.Entite)
        {
            foreach (var a in liste)
                if ((await stock.EnregistrerAsync(a, Production.Entite, TypesMouvement.Sortie, groupes[a.Id], null, date, motif, par, Piece, null, bonLivraison, ct)).Refus is { } r)
                    return $"« {a.Designation} » : {r}";
            await db.SaveChangesAsync(ct);
            return null;
        }

        // Cession automatique de BECOMAR vers AFRICA PT, au prix de vente de BECOMAR.
        var fiche = (await partenaires.FicheGroupeAsync(CessionGroupe.Acheteur, ct))!;
        var prix = await GestionStock.PrixVenteAsync(db, groupes.Keys, Production.Entite, ct);
        var note = $"Cession automatique pour le bon de livraison {bonLivraison} du projet {projet.Code}.";
        var commande = new DocumentVente
        {
            Type = TypesVente.Commande, Entite = Production.Entite, ClientId = fiche.Id, ClientNom = fiche.Nom, DateDocument = date, TauxTva = fiche.ExonereTva ? 0 : Tva.Taux,
            Notes = note, CreePar = par,
            Lignes = liste.Select(a => new LigneVente { ArticleId = a.Id, Code = a.Code, Designation = a.Designation, Unite = a.Unite?.Symbole ?? "", Quantite = groupes[a.Id], PrixUnitaire = prix[a.Id] }).ToList(),
        };
        commande.Numero = await numeros.CommandeVenteAsync(commande.Entite, date.Year, ct);
        var bl = new DocumentVente
        {
            Type = TypesVente.Livraison, Etat = EtatsVente.Emis, Entite = commande.Entite, ClientId = commande.ClientId, ClientNom = commande.ClientNom, ParentId = commande.Id,
            ParentNumero = commande.Numero, DateDocument = date, TauxTva = commande.TauxTva, Notes = note, CreePar = par,
        };
        var sorties = new List<MouvementStock>();
        foreach (var l in commande.Lignes)
        {
            var a = liste.First(x => x.Id == l.ArticleId);
            var (m, r) = await stock.EnregistrerAsync(a, bl.Entite, TypesMouvement.Sortie, l.Quantite, null, date, "Livraison", par, "bl", null, null, ct);
            if (m is null) return $"« {a.Designation} », stock {Entites.Labels[bl.Entite]} : {r}";
            sorties.Add(m);
            bl.Lignes.Add(new LigneVente { ArticleId = a.Id, Code = l.Code, Designation = l.Designation, Unite = l.Unite, Quantite = l.Quantite, PrixUnitaire = l.PrixUnitaire, SourceLigneId = l.Id, CoutUnitaire = m.CoutUnitaire });
        }
        bl.Numero = await numeros.FacturationAsync(TypesNumero.BonLivraison, bl.Entite, date.Year, ct);
        foreach (var m in sorties) { m.PieceId = bl.Id; m.PieceNumero = bl.Numero; m.Motif = $"Livraison {bl.Numero} (cession, projet {projet.Code})"; }
        if (await cessions.RecevoirAsync(commande, bl, par, ct) is { } refusCession) return refusCession;
        // Les articles reçus par AFRICA PT sortent aussitôt pour le bon du projet.
        foreach (var a in liste)
            if ((await stock.EnregistrerAsync(a, CessionGroupe.Acheteur, TypesMouvement.Sortie, groupes[a.Id], null, date, motif, par, Piece, null, bonLivraison, ct)).Refus is { } r)
                return $"« {a.Designation} », stock {Entites.Labels[CessionGroupe.Acheteur]} : {r}";
        db.Documents.Add(commande);
        db.Documents.Add(bl);
        await db.SaveChangesAsync(ct);
        return null;
    }

    private static Dictionary<Guid, decimal> Regrouper(IReadOnlyList<ArticleQuantite> articles) =>
        articles.Where(a => a.Quantite > 0).GroupBy(a => a.ArticleId).ToDictionary(g => g.Key, g => g.Sum(a => a.Quantite));
}
