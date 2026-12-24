using Progix.Modules.Facturation.Pdf;
using Progix.SharedKernel;

namespace Progix.Tests.Facturation;

/// <summary>Devis imprimé (décidé le 2026-12-24) : remise et prix net par dalle, colonnes de toujours sans remise, ancien devis inchangé.</summary>
public class DevisPdfRemiseTests
{
    private static DevisDocumentLigne Ligne(string reference, decimal surface, int prix, decimal remise) =>
        new(reference, "1er étage", surface, 3, 4, prix, prix * surface, RemiseM2: remise, PrixNet: prix - remise, MontantNet: Math.Round((prix - remise) * surface, 2));

    private static DevisDocument Devis(bool ancien, decimal remiseM2, params DevisDocumentLigne[] lignes)
    {
        var brut = lignes.Sum(l => l.MontantHT);
        var net = ancien ? brut - Math.Round(remiseM2 * lignes.Sum(l => l.Surface), 2) : lignes.Sum(l => l.MontantNet);
        return new(Guid.NewGuid(), "DEV-00001-2026", 1, "APT", Guid.NewGuid(), "valide", "Validé", new(2026, 12, 24), new(2027, 1, 23), null, lignes, lignes.Sum(l => l.Surface),
            brut, remiseM2, brut - net, net, false, Math.Round(net * 0.2m, 2), net + Math.Round(net * 0.2m, 2), [], null, null, null, null, AncienCalcul: ancien);
    }

    /// <summary>Contenu du devis, espaces insécables ramenés à l'espace simple.</summary>
    private static ((double Largeur, string Titre, bool Droite)[] Colonnes, List<string[]> Lignes, List<(string, string)> Totaux, string? Remise) Contenu(DevisDocument d)
    {
        static string E(string s) => s.Replace('\u202f', ' ').Replace('\u00a0', ' ');
        var c = DocumentsPdf.ContenuDevis(d);
        return (c.Colonnes, c.Lignes.Select(l => l.Select(E).ToArray()).ToList(), c.Totaux.Select(t => (E(t.Item1), E(t.Item2))).ToList(), c.Remise is null ? null : E(c.Remise));
    }

    [Fact]
    public void Remises_differentes_prix_remise_et_prix_net_par_dalle()
    {
        var (colonnes, lignes, totaux, remise) = Contenu(Devis(false, 0, Ligne("A", 100.25m, 291, 25), Ligne("B", 50, 280, 0)));
        Assert.Equal(["Référence", "Désignation", "Surface (m²)", "P.U. HT", "Remise", "P.U. net", "Total HT"], colonnes.Select(c => c.Titre));
        Assert.Equal(17.4, colonnes.Sum(c => c.Largeur), 3);
        Assert.Equal(["A", "1er étage", "100,25", "291,00", "25,00", "266,00", "26 666,50"], lignes[0]);
        Assert.Equal(["B", "1er étage", "50,00", "280,00", "0,00", "280,00", "14 000,00"], lignes[1]);
        Assert.Equal(["Surface totale", "Total hors taxes (HT)", "Montant de la TVA (20 %)"], totaux.Select(t => t.Item1));
        Assert.Equal("40 666,50 DH", totaux[1].Item2);
        Assert.Contains("2 506,25 DH", remise);
    }

    [Fact]
    public void Sans_remise_les_colonnes_d_avant()
    {
        var (colonnes, lignes, totaux, remise) = Contenu(Devis(false, 0, Ligne("A", 100, 291, 0)));
        Assert.Equal([(4.0, "Référence", false), (7.0, "Désignation", false), (2.2, "Surface (m²)", true), (1.6, "P.U. HT", true), (2.6, "Total HT", true)], colonnes);
        Assert.Equal(["A", "1er étage", "100,00", "291,00", "29 100,00"], lignes[0]);
        Assert.Equal(3, totaux.Count);
        Assert.Null(remise);
    }

    [Fact]
    public void Prix_libre_hors_post_tension_sa_remise_finale_ne_change_pas()
    {
        var d = Devis(true, 0, Ligne("A", 100, 291, 0)) with { AncienCalcul = false, Activite = "Étanchéité", RemiseType = "pourcentage", RemiseValeur = 5, RemiseTotale = 1_455, NetHT = 27_645 };
        var (colonnes, _, totaux, remise) = Contenu(d);
        Assert.Equal(5, colonnes.Length);
        Assert.Contains(("Remise de 5,00 %", "- 1 455,00 DH"), totaux);
        Assert.Null(remise);
    }

    [Fact]
    public void Ancien_devis_remise_retiree_a_la_fin_comme_avant()
    {
        var (colonnes, lignes, totaux, remise) = Contenu(Devis(true, 25, Ligne("A", 100, 291, 25), Ligne("B", 50, 280, 25)));
        Assert.Equal(5, colonnes.Length);
        Assert.Equal(["A", "1er étage", "100,00", "291,00", "29 100,00"], lignes[0]);
        Assert.Equal([("Surface totale", "150,00 m²"), ("Total HT avant remise", "43 100,00 DH"), ("Remise de 25,00 DH par m²", "- 3 750,00 DH"), ("Total hors taxes (HT)", "39 350,00 DH"),
            ("Montant de la TVA (20 %)", "7 870,00 DH")], totaux);
        Assert.Null(remise);
    }
}
