using Microsoft.EntityFrameworkCore;
using Progix.Modules.Commercial.Domain;
using Progix.Modules.Commercial.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Modules.Commercial.Application;

/// <summary>Tranches d'âge de la balance (reprises d'Accroch'), âge en jours depuis la date de facture (décision D14).</summary>
public static class TranchesBalance
{
    public static readonly IReadOnlyList<(string Code, string Libelle, int De)> Toutes =
    [
        ("moins20j", "Moins de 20 j", 0), ("de20a40j", "20 à 40 j", 20), ("de40a60j", "40 à 60 j", 40), ("de60a90j", "60 à 90 j", 60),
        ("de90a120j", "90 à 120 j", 90), ("de120a180j", "120 à 180 j", 120), ("plus180j", "Plus de 180 j", 180),
    ];

    /// <summary>Rang de la première tranche « à plus de 60 jours » (indicateur repris d'Accroch').</summary>
    public const int Plus60 = 3;

    /// <summary>Rang de la tranche d'un âge : chaque tranche commence à sa borne incluse (20 jours tombent dans « 20 à 40 j »).</summary>
    public static int Rang(int jours)
    {
        for (var i = Toutes.Count - 1; i > 0; i--)
            if (jours >= Toutes[i].De) return i;
        return 0;
    }
}

/// <summary>
/// Solde d'un client chez une société (ou d'un total) : sept tranches de factures, échu, « dont impayés » et « dont effets en portefeuille »
/// (compris dans les tranches, décision D15), bons non facturés. Total = tranches + bons non facturés.
/// </summary>
public sealed record SoldeBalance(IReadOnlyList<decimal> Tranches, decimal Echu, decimal DontImpayes, decimal DontEffets, decimal BlNonFactures)
{
    public static readonly SoldeBalance Zero = new(new decimal[TranchesBalance.Toutes.Count], 0, 0, 0, 0);

    public decimal Factures => Tranches.Sum();
    public decimal Total => Factures + BlNonFactures;
    public decimal Plus60 => Tranches.Skip(TranchesBalance.Plus60).Sum();

    public static SoldeBalance operator +(SoldeBalance a, SoldeBalance b) =>
        new(a.Tranches.Zip(b.Tranches, (x, y) => x + y).ToArray(), a.Echu + b.Echu, a.DontImpayes + b.DontImpayes, a.DontEffets + b.DontEffets, a.BlNonFactures + b.BlNonFactures);

    public static SoldeBalance Somme(IEnumerable<SoldeBalance> soldes) => soldes.Aggregate(Zero, (s, x) => s + x);

    /// <summary>Solde enregistré dans une photo hebdomadaire.</summary>
    public static SoldeBalance De(PhotoBalance p) =>
        new([p.Moins20j, p.De20a40j, p.De40a60j, p.De60a90j, p.De90a120j, p.De120a180j, p.Plus180j], p.Echu, p.DontImpayes, p.DontEffets, p.BlNonFactures);
}

/// <summary>
/// Ligne de la balance du jour : un client chez une société. Recouvré 7 jours : règlements de la semaine, sans les effets reçus de la post-tension
/// (pas encore encaissés, montrés à part). Impayés : retours non régularisés de ce client chez cette société.
/// </summary>
public sealed record LigneBalance(Guid PartenaireId, string Entite, SoldeBalance Solde, decimal Recouvre7j, decimal EffetsRecus7j, int Impayes);

/// <summary>Situation du jour lue par contrats : lignes de la balance, retours impayés (régularisés compris) et règlements des sept derniers jours.</summary>
public sealed record SituationBalance(DateOnly Au, IReadOnlyList<LigneBalance> Lignes, IReadOnlyList<RetourImpaye> Retours, IReadOnlyList<ReglementClient> Reglements);

/// <summary>Conditions d'un client chez une société, lues pour la balance : titulaire, code client, plafond et assurance (décision D13).</summary>
public sealed record ConditionsBalance(Guid FicheId, Guid? CommercialId, string? CommercialNom, string? CodeClient, decimal? Plafond, decimal? Assurance);

/// <summary>
/// Balance âgée (lot 10, décisions D14 et D15) : balance du jour, lue dans <see cref="ICreancesClients"/> des deux sources (post-tension et autres
/// activités, ventes directes), cessions exclues (D18). Âge depuis la date de facture, tranches d'Accroch', colonne « échu » (échéance passée) ;
/// un reste négatif vaut zéro ; « dont effets en portefeuille » et « dont impayés » sont compris dans les tranches, jamais ajoutés ;
/// total = tranches + bons non facturés, comparé au plafond de la société (alerte seulement, D5). Photo hebdomadaire par <see cref="PhotoBalanceHebdo"/>.
/// Construit à la demande par les points d'accès et par la tâche de fond (le module est gelé).
/// </summary>
public class BalanceAgee(CommercialDbContext db, IEnumerable<ICreancesClients> sources, IPartenairesLookup partenaires)
{
    /// <summary>Fenêtre du « recouvré 7 jours » : du jour J − 6 au jour J inclus.</summary>
    public const int JoursRecouvre = 7;

    /// <summary>Âge en jours d'une pièce à une date (jamais négatif).</summary>
    public static int Age(DateOnly date, DateOnly aujourdhui) => Math.Max(0, aujourdhui.DayNumber - date.DayNumber);

    /// <summary>
    /// Un règlement compte dans le « recouvré » sauf un effet de la post-tension non échu : reçu, il n'est encaissé qu'à son échéance (un effet
    /// sans échéance connue reste écarté). En vente directe, un effet n'a pas d'échéance et compte comme encaissé dès sa saisie (lot 3).
    /// </summary>
    public static bool CompteDansRecouvre(ReglementClient r, DateOnly aujourdhui) =>
        !(r.Source == SourcesPieces.Projets && r.Mode == "effet") || r.Echeance is { } echeance && echeance <= aujourdhui;

    /// <summary>Plafond dépassé (alerte seulement, D5) : un plafond positif est fixé chez la société et le total le dépasse.</summary>
    public static bool DepassePlafond(decimal total, decimal? plafond) => plafond is > 0 && total > plafond;

    /// <summary>
    /// Lignes de la balance par client et par société. Factures : reste (négatif ramené à zéro) dans la tranche de son âge, « échu » si
    /// l'échéance est passée, « dont effets » plafonné au reste. Bons non facturés : colonne à part, hors tranches. « Dont impayés » : retours non
    /// régularisés du client chez la société, plafonnés au total de la ligne (ils y sont déjà, la facture redevenant due). Seules restent les
    /// lignes qui ont un total, un recouvrement ou un impayé.
    /// </summary>
    public static IReadOnlyList<LigneBalance> Calculer(IEnumerable<PieceOuverte> pieces, IEnumerable<RetourImpaye> retours, IEnumerable<ReglementClient> reglements,
        DateOnly aujourdhui)
    {
        var parCle = new Dictionary<(Guid, string), (decimal[] Tranches, decimal Echu, decimal Effets, decimal Bl)>();
        (decimal[] Tranches, decimal Echu, decimal Effets, decimal Bl) Acc((Guid, string) cle) =>
            parCle.TryGetValue(cle, out var v) ? v : parCle[cle] = (new decimal[TranchesBalance.Toutes.Count], 0, 0, 0);

        foreach (var p in pieces)
        {
            var reste = Math.Max(0, p.ResteTTC);
            if (reste == 0) continue;
            var cle = (p.ClientId, p.Entite);
            var acc = Acc(cle);
            if (p.Type == TypesPiece.BonNonFacture)
            {
                parCle[cle] = acc with { Bl = acc.Bl + reste };
                continue;
            }
            acc.Tranches[TranchesBalance.Rang(Age(p.Date, aujourdhui))] += reste;
            parCle[cle] = acc with
            {
                Echu = acc.Echu + (p.Echeance is { } e && e < aujourdhui ? reste : 0),
                Effets = acc.Effets + Math.Min(Math.Max(0, p.EffetsEnPortefeuille), reste),
            };
        }

        var nonRegularises = retours.Where(r => !r.Regularise).GroupBy(r => (r.ClientId, r.Entite)).ToDictionary(g => g.Key, g => (Montant: g.Sum(r => r.Montant), Nombre: g.Count()));
        var recus = reglements.GroupBy(r => (r.ClientId, r.Entite)).ToDictionary(g => g.Key, g => (
            Recouvre: g.Where(r => CompteDansRecouvre(r, aujourdhui)).Sum(r => r.Montant), Effets: g.Where(r => !CompteDansRecouvre(r, aujourdhui)).Sum(r => r.Montant)));

        var lignes = new List<LigneBalance>();
        foreach (var cle in parCle.Keys.Concat(nonRegularises.Keys).Concat(recus.Keys).Distinct())
        {
            var acc = parCle.TryGetValue(cle, out var v) ? v : (new decimal[TranchesBalance.Toutes.Count], 0, 0, 0);
            var total = acc.Tranches.Sum() + acc.Bl;
            var impayes = nonRegularises.GetValueOrDefault(cle);
            var solde = new SoldeBalance(acc.Tranches, acc.Echu, Math.Min(impayes.Montant, total), acc.Effets, acc.Bl);
            var r = recus.GetValueOrDefault(cle);
            if (solde.Total == 0 && r.Recouvre == 0 && r.Effets == 0 && impayes.Nombre == 0) continue;
            lignes.Add(new LigneBalance(cle.Item1, cle.Item2, solde, r.Recouvre, r.Effets, impayes.Nombre));
        }
        return lignes.OrderByDescending(l => l.Solde.Total).ToList();
    }

    /// <summary>
    /// Situation du jour : pièces ouvertes, retours impayés et règlements des sept derniers jours des deux sources, lignes calculées. Les clients
    /// « société du groupe » sont écartés une seconde fois ici (les contrats les excluent déjà, D18).
    /// </summary>
    public async Task<SituationBalance> LireAsync(string? entite, DateOnly aujourdhui, CancellationToken ct = default)
    {
        var pieces = new List<PieceOuverte>();
        var retours = new List<RetourImpaye>();
        var reglements = new List<ReglementClient>();
        foreach (var s in sources)
        {
            pieces.AddRange(await s.PiecesOuvertesAsync(entite, ct));
            retours.AddRange(await s.RetoursImpayesAsync(entite, ct));
            reglements.AddRange(await s.ReglementsAsync(aujourdhui.AddDays(1 - JoursRecouvre), aujourdhui, entite, ct));
        }
        var clients = pieces.Select(p => p.ClientId).Concat(retours.Select(r => r.ClientId)).Concat(reglements.Select(r => r.ClientId)).Distinct().ToList();
        if (clients.Count > 0)
        {
            var groupe = (await partenaires.FichesAsync(clients, ct)).Values.Where(f => f.EntiteGroupe is not null).Select(f => f.Id).ToHashSet();
            if (groupe.Count > 0)
            {
                pieces.RemoveAll(p => groupe.Contains(p.ClientId));
                retours.RemoveAll(r => groupe.Contains(r.ClientId));
                reglements.RemoveAll(r => groupe.Contains(r.ClientId));
            }
        }
        return new SituationBalance(aujourdhui, Calculer(pieces, retours, reglements, aujourdhui), retours, reglements);
    }

    /// <summary>Conditions par (partenaire, société) des clients donnés : titulaire actuel, code client, plafond et assurance de la société.</summary>
    public async Task<IReadOnlyDictionary<(Guid, string), ConditionsBalance>> ConditionsAsync(IEnumerable<Guid> partenaireIds, CancellationToken ct = default)
    {
        var ids = partenaireIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<(Guid, string), ConditionsBalance>();
        var lignes = await db.Fiches.AsNoTracking().Where(f => f.PartenaireId != null && ids.Contains(f.PartenaireId.Value))
            .Join(db.Conditions.AsNoTracking(), f => f.Id, c => c.FicheId, (f, c) => new { Partenaire = f.PartenaireId!.Value, c })
            .ToListAsync(ct);
        var resultat = new Dictionary<(Guid, string), ConditionsBalance>();
        foreach (var x in lignes)
            resultat[(x.Partenaire, x.c.Entite)] = new ConditionsBalance(x.c.FicheId, x.c.CommercialId, x.c.CommercialNom, x.c.CodeClient, x.c.PlafondCredit, x.c.AssuranceCredit);
        return resultat;
    }

    /// <summary>Fiches commerciales des partenaires donnés (lien vers la fiche, même sans conditions chez la société).</summary>
    public async Task<IReadOnlyDictionary<Guid, Guid>> FichesAsync(IEnumerable<Guid> partenaireIds, CancellationToken ct = default)
    {
        var ids = partenaireIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, Guid>();
        return await db.Fiches.AsNoTracking().Where(f => f.PartenaireId != null && ids.Contains(f.PartenaireId.Value))
            .ToDictionaryAsync(f => f.PartenaireId!.Value, f => f.Id, ct);
    }
}
