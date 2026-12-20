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

/// <summary>Règles des états du Centre d'infos (2026-12-20), sans base de données (testables).</summary>
public static class CalculsListes
{
    /// <summary>États d'un règlement, pour le critère « État du règlement ».</summary>
    public static readonly IReadOnlyDictionary<string, string> EtatsReglement = new Dictionary<string, string>
    {
        ["encaisse"] = "Encaissé", ["non_echu"] = "Effet non échu", ["remboursement"] = "Remboursement", ["retourne"] = "Retourné impayé", ["annule"] = "Annulé",
    };

    /// <summary>
    /// État d'un règlement : retourné impayé (annulé par la banque), annulé, remboursement au client, effet non échu (pas encore encaissé),
    /// sinon encaissé.
    /// </summary>
    public static string EtatReglement(ReglementSynthese r, DateOnly jour) =>
        r.RetourneImpaye ? "retourne" : r.Annule ? "annule" : r.Remboursement ? "remboursement" : r.EnAttente(jour) ? "non_echu" : "encaisse";

    /// <summary>
    /// Règlements retenus par le critère « État du règlement » : sans critère, ceux qui comptent (ni annulés ni retournés impayés).
    /// </summary>
    public static bool EtatRetenu(ReglementSynthese r, DateOnly jour, string? etat) =>
        string.IsNullOrEmpty(etat) ? !r.Annule : EtatReglement(r, jour) == etat;

    /// <summary>Texte sans accents ni casse, pour les critères « Nom du produit » et « Facture n° ».</summary>
    public static string Simple(string? s) =>
        new string((s ?? "").Normalize(System.Text.NormalizationForm.FormD).Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
            != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant().Trim();

    /// <summary>Vrai si le critère est vide ou si l'un des textes le contient (sans accents ni casse).</summary>
    public static bool Contient(string? critere, params string?[] textes) =>
        string.IsNullOrWhiteSpace(critere) || textes.Any(t => Simple(t).Contains(Simple(critere)));

    /// <summary>Vrai si la date est dans l'intervalle (bornes facultatives, incluses).</summary>
    public static bool Dans(DateOnly d, DateOnly? du, DateOnly? au) => (du is null || d >= du) && (au is null || d <= au);

    /// <summary>Facture non soldée (BL facturés non réglés) : non annulée, au solde dû positif (même règle que les factures non réglées).</summary>
    public static bool NonSoldee(FactureSynthese f) => !f.Annulee && f.Reste > 0;

    /// <summary>
    /// Liste des factures non soldées : non annulées, au solde dû différent de zéro, trop-perçus compris (solde négatif), comme l'ancien logiciel.
    /// <paramref name="choix"/> : « echues », « non_echues » ou null pour toutes.
    /// </summary>
    public static IReadOnlyList<FactureSynthese> NonSoldees(IEnumerable<FactureSynthese> factures, DateOnly jour, string? choix = null) =>
        factures.Where(f => !f.Annulee && f.Reste != 0)
            .Where(f => choix switch { "echues" => Calculs.Retard(f.Echeance, jour) > 0, "non_echues" => Calculs.Retard(f.Echeance, jour) == 0, _ => true })
            .OrderBy(f => f.Echeance).ThenBy(f => f.Numero).ToList();

    /// <summary>
    /// BL facturés non réglés : bons portés par une facture non soldée. Le solde est celui de la facture (une facture peut porter plusieurs bons).
    /// </summary>
    public static IReadOnlyList<(BonSynthese Bon, FactureSynthese Facture)> BlFacturesNonRegles(IEnumerable<BonSynthese> bons, IEnumerable<FactureSynthese> factures)
    {
        var parId = factures.ToDictionary(f => f.Id);
        return bons.Where(b => b.FactureId is { } id && parId.TryGetValue(id, out var f) && NonSoldee(f))
            .Select(b => (b, parId[b.FactureId!.Value])).OrderBy(x => x.b.Date).ThenBy(x => x.b.Numero).ToList();
    }

    /// <summary>
    /// Commandé non soldé : un projet aux devis validés dont le reste à livrer ou le reste à facturer (HT) est positif, comme le carnet de commandes.
    /// </summary>
    public static bool CommandeNonSoldee(decimal commandeHT, decimal livreHT, decimal factureHT) =>
        Math.Max(0, commandeHT - livreHT) + Math.Max(0, commandeHT - factureHT) > 0;

    /// <summary>Produit en rupture : stock nul ou négatif dans la société.</summary>
    public static bool Rupture(StockSynthese s) => s.Quantite <= 0;

    /// <summary>Entrée en stock : réception d'achat ou entrée saisie (type entree), production déclarée (type production).</summary>
    public static bool EntreeStock(MouvementSynthese m) => m.Type is "entree" or "production" && m.Quantite > 0;

    /// <summary>Pièces des sorties de stock qui sont des ventes : bon de livraison de vente directe, livraison des lots au projet.</summary>
    public static readonly string[] PiecesVente = ["bl", "livraison_projet"];

    /// <summary>
    /// Sortie hors-ventes : sortie saisie avec son motif, ou consommation d'une commande usine de la post-tension ; une livraison (vente) n'en est pas une,
    /// ni une correction ou un inventaire (ajustements).
    /// </summary>
    public static bool SortieHorsVente(MouvementSynthese m) => m.Type == "sortie" && m.Quantite < 0 && !PiecesVente.Contains(m.PieceType);

    /// <summary>
    /// Mouvements du relevé d'un client : factures au débit (TTC), avoirs non annulés au crédit, règlements encaissés au crédit (remboursements au débit).
    /// Les règlements annulés ou retournés impayés et les effets non échus ne figurent pas (ils ne sont pas encaissés). Triés par date.
    /// </summary>
    public static IReadOnlyList<Mouvement> Mouvements(IEnumerable<FactureSynthese> factures, IEnumerable<ReglementSynthese> reglements, DateOnly jour)
    {
        var l = new List<Mouvement>();
        foreach (var f in factures)
        {
            l.Add(new Mouvement(f.Date, f.Numero, "Facture", f.ClientId, f.ProjetId, f.Entite, f.TotalTTC, 0));
            foreach (var a in f.Avoirs.Where(a => !a.Annule))
                l.Add(new Mouvement(a.Date, a.Numero, $"Avoir sur {f.Numero}", f.ClientId, f.ProjetId, f.Entite, 0, a.TotalTTC));
        }
        foreach (var r in reglements.Where(r => !r.Annule && !r.EnAttente(jour)))
        {
            var mode = r.Mode switch { "virement" => "Virement", "cheque" => "Chèque", "especes" => "Espèces", "effet" => "Effet", "carte" => "Carte", "lcn" => "LCN", _ => r.Mode };
            var libelle = (r.Remboursement ? "Remboursement" : "Règlement") + $" {mode}" + (string.IsNullOrWhiteSpace(r.Reference) ? "" : $" {r.Reference}");
            l.Add(new Mouvement(r.Date, r.NumeroRecu ?? r.Reference ?? "", libelle, r.ClientId, r.ProjetId, r.Entite, r.Remboursement ? r.Montant : 0, r.Remboursement ? 0 : r.Montant));
        }
        return l.OrderBy(m => m.Date).ThenBy(m => m.Debit > 0 ? 0 : 1).ThenBy(m => m.Piece).ToList();
    }
}

/// <summary>Mouvement du relevé d'un client.</summary>
public sealed record Mouvement(DateOnly Date, string Piece, string Libelle, Guid ClientId, Guid? ProjetId, string Entite, decimal Debit, decimal Credit);

/// <summary>Groupages des listes (2026-12-20) : sous-totaux par client, liste groupée par produit.</summary>
public static class Groupage
{
    /// <summary>
    /// Range les lignes par groupe (valeur de la colonne <paramref name="cle"/>, groupes dans l'ordre alphabétique, lignes dans leur ordre) et ajoute après
    /// chaque groupe une ligne de sous-total : « Total » et la valeur du groupe dans la première colonne, la somme des colonnes à total.
    /// </summary>
    public static SectionEtat SousTotaux(SectionEtat s, string cle)
    {
        if (s.Colonnes.All(c => c.Cle != cle)) return s;
        var premiere = s.Colonnes[0].Cle;
        var lignes = new List<LigneEtat>();
        foreach (var g in s.Lignes.Where(l => l.Ordinaire).GroupBy(l => l.Valeurs.GetValueOrDefault(cle)?.ToString() ?? "")
                     .OrderBy(g => g.Key, StringComparer.Create(new System.Globalization.CultureInfo("fr-FR"), true)))
        {
            lignes.AddRange(g);
            var v = new Dictionary<string, object?> { [premiere] = $"Total {(g.Key.Length == 0 ? "sans valeur" : g.Key)} ({g.Count()})" };
            foreach (var c in s.Colonnes.Where(c => c.Total)) v[c.Cle] = g.Sum(l => Calculs.EnDecimal(l.Valeurs.GetValueOrDefault(c.Cle)));
            lignes.Add(new LigneEtat(v, Genre: GenresLigne.SousTotal));
        }
        return s with { Lignes = lignes };
    }

    /// <summary>
    /// Liste groupée : une ligne par valeur des colonnes <paramref name="cles"/> (par produit, ou par client et produit), avec la somme des colonnes à total
    /// et le nombre de lignes regroupées ; les autres colonnes disparaissent.
    /// </summary>
    public static SectionEtat Regrouper(SectionEtat s, params string[] cles)
    {
        var gardees = s.Colonnes.Where(c => cles.Contains(c.Cle) || c.Total || c.Cle == "mesure").ToList();
        var colonnes = new List<ColonneEtat>();
        foreach (var c in gardees)
        {
            colonnes.Add(c);
            if (c.Cle == cles[^1]) colonnes.Add(new ColonneEtat("lignes", "Lignes", TypesColonne.Entier, 0.6, true));
        }
        var lignes = s.Lignes.Where(l => l.Ordinaire)
            .GroupBy(l => string.Join("\u001f", cles.Select(k => l.Valeurs.GetValueOrDefault(k)?.ToString() ?? "")))
            .Select(g =>
            {
                var v = new Dictionary<string, object?>();
                foreach (var k in cles) v[k] = g.First().Valeurs.GetValueOrDefault(k);
                if (gardees.Any(c => c.Cle == "mesure")) v["mesure"] = g.First().Valeurs.GetValueOrDefault("mesure");
                v["lignes"] = g.Count();
                foreach (var c in gardees.Where(c => c.Total)) v[c.Cle] = g.Sum(l => Calculs.EnDecimal(l.Valeurs.GetValueOrDefault(c.Cle)));
                return new LigneEtat(v, Entite: g.Select(l => l.Entite).Distinct().Count() == 1 ? g.First().Entite : null);
            })
            .OrderBy(l => string.Join(" ", cles.Select(k => l.Valeurs[k]?.ToString() ?? "")), StringComparer.Create(new System.Globalization.CultureInfo("fr-FR"), true))
            .ToList();
        return s with { Colonnes = colonnes, Lignes = lignes };
    }
}
