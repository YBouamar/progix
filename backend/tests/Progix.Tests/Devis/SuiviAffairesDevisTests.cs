using Microsoft.Extensions.Logging.Abstractions;
using Progix.Modules.Devis.Domain;
using Progix.Modules.Devis.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Devis;

/// <summary>Devis vus par l'activité commerciale (lot 4) : événements poussés aux affaires, état lu, commandé d'un projet, panne du suivi.</summary>
public class SuiviAffairesDevisTests
{
    private static readonly Guid Projet = Guid.NewGuid();

    private static DevisEntete D(string etat, bool prixLibre = false, decimal netHT = 0, decimal ttc = 0, DateTime? valideLe = null, LigneDevis[]? lignes = null) =>
        new() { Id = Guid.NewGuid(), ProjetId = Projet, Etat = etat, Numero = "DEV-00001-2026", Version = 1, PrixLibre = prixLibre, NetHT = netHT, TotalTTC = ttc,
            ValideLe = valideLe, Lignes = [.. lignes ?? []] };

    private static LigneDevis L(decimal surface, decimal prix, Guid? dalle = null) => new() { DalleId = dalle ?? Guid.NewGuid(), Surface = surface, PrixM2 = prix };

    [Fact]
    public void La_suppression_d_un_brouillon_signale_le_brouillon_puis_la_version_restauree()
    {
        var brouillon = D(EtatsDevis.Brouillon);
        var precedente = D(EtatsDevis.Valide);
        Assert.Equal([(brouillon.Id, EvenementsPiece.Supprime), (precedente.Id, EvenementsPiece.Restaure)],
            SuiviCommercialDevis.Suppression(brouillon, precedente).Select(e => (e.PieceId, e.Evenement)));
        Assert.Single(SuiviCommercialDevis.Suppression(brouillon, null));
    }

    [Fact]
    public void L_evenement_d_un_devis_de_projet_a_pour_cible_le_projet()
    {
        var d = D(EtatsDevis.Envoye);
        var e = SuiviCommercialDevis.Evenement(d, EvenementsPiece.Envoye);
        Assert.Equal(SourcesPieces.Projets, e.Source);
        Assert.Equal(TypesPiece.Devis, e.Type);
        Assert.Equal(Projet, e.CibleId);
        Assert.Equal(d.Id, e.PieceId);
        Assert.False(e.RejetDOffice);
    }

    [Fact]
    public void La_validation_signale_les_rejets_d_office_marques_puis_la_validation_en_dernier()
    {
        var valide = D(EtatsDevis.Valide);
        var remplace = D(EtatsDevis.Remplace);
        var rejete = D(EtatsDevis.Annule);
        var evenements = SuiviCommercialDevis.Validation(valide, [remplace], [rejete]);

        Assert.Equal(3, evenements.Count);
        Assert.Equal((remplace.Id, EvenementsPiece.Remplace, false), (evenements[0].PieceId, evenements[0].Evenement, evenements[0].RejetDOffice));
        Assert.Equal((rejete.Id, EvenementsPiece.Rejete, true), (evenements[1].PieceId, evenements[1].Evenement, evenements[1].RejetDOffice));
        Assert.Equal((valide.Id, EvenementsPiece.Valide, false), (evenements[2].PieceId, evenements[2].Evenement, evenements[2].RejetDOffice));
    }

    [Fact]
    public void Un_devis_envoye_dont_l_echeance_est_passee_se_lit_expire()
    {
        var d = D(EtatsDevis.Envoye);
        d.DateDevis = new DateOnly(2026, 11, 1); d.DureeValidite = 30;
        Assert.Equal(EtatsDevis.Envoye, SuiviCommercialDevis.EtatLu(d, new DateOnly(2026, 12, 1)));
        Assert.Equal(EtatsDevis.Expire, SuiviCommercialDevis.EtatLu(d, new DateOnly(2026, 12, 2)));
        // Les autres états sont lus tels quels.
        d.Etat = EtatsDevis.Valide;
        Assert.Equal(EtatsDevis.Valide, SuiviCommercialDevis.EtatLu(d, new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void Le_commande_additionne_les_seuls_devis_valides_et_garde_la_premiere_validation()
    {
        var premiere = new DateTime(2026, 10, 5, 0, 0, 0, DateTimeKind.Utc);
        var a = D(EtatsDevis.Valide, netHT: 100_000, ttc: 120_000, valideLe: premiere.AddDays(20), lignes: [L(100, 1000)]);
        var b = D(EtatsDevis.Valide, netHT: 50_000, ttc: 60_000, valideLe: premiere, lignes: [L(50, 1000)]);
        var remplace = D(EtatsDevis.Remplace, netHT: 999_999, ttc: 999_999, valideLe: premiere.AddDays(-30), lignes: [L(10, 1000)]);
        var rejete = D(EtatsDevis.Annule, netHT: 777_777, ttc: 777_777, lignes: [L(10, 1000)]);

        var c = SuiviCommercialDevis.Commande(Projet, [a, b, remplace, rejete]);
        Assert.Equal(150_000m, c.NetHT);
        Assert.Equal(180_000m, c.TotalTTC);
        Assert.Equal(premiere, c.PremiereValidation);
        Assert.Equal(2, c.DallesCommandees.Count);
    }

    [Fact]
    public void En_post_tension_une_dalle_sans_surface_ou_sans_prix_n_est_pas_commandee()
    {
        var chiffree = L(120, 900);
        var d = D(EtatsDevis.Valide, lignes: [chiffree, L(0, 900), L(80, 0)]);
        Assert.Equal([chiffree.DalleId], SuiviCommercialDevis.Commande(Projet, [d]).DallesCommandees);
    }

    [Fact]
    public void A_prix_libre_toutes_les_zones_sont_commandees_meme_a_zero_dh()
    {
        var d = D(EtatsDevis.Valide, prixLibre: true, lignes: [L(120, 900), L(0, 0), L(80, 0)]);
        Assert.Equal(3, SuiviCommercialDevis.Commande(Projet, [d]).DallesCommandees.Count);
    }

    [Fact]
    public void Une_meme_dalle_chiffree_par_deux_devis_valides_ne_compte_qu_une_fois()
    {
        var dalle = Guid.NewGuid();
        var c = SuiviCommercialDevis.Commande(Projet, [D(EtatsDevis.Valide, lignes: [L(10, 10, dalle)]), D(EtatsDevis.Valide, lignes: [L(10, 10, dalle)])]);
        Assert.Single(c.DallesCommandees);
    }

    private sealed class SuiviEnPanne : ISuiviAffaires
    {
        public int Appels;
        public Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default)
        {
            Appels++;
            throw new InvalidOperationException("Activité commerciale indisponible");
        }
    }

    private sealed class SuiviEspion : ISuiviAffaires
    {
        public List<EvenementPiece> Recus { get; } = [];
        public Task PieceChangeeAsync(EvenementPiece evenement, CancellationToken ct = default)
        {
            Recus.Add(evenement);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Une_panne_du_suivi_des_affaires_est_journalisee_sans_exception_et_n_arrete_pas_les_autres_avis()
    {
        var panne = new SuiviEnPanne();
        var espion = new SuiviEspion();
        var suivi = new SuiviAffairesDevis([panne, espion], NullLogger<SuiviAffairesDevis>.Instance);
        var evenements = SuiviCommercialDevis.Validation(D(EtatsDevis.Valide), [], [D(EtatsDevis.Annule)]);

        await suivi.SignalerAsync(evenements);

        Assert.Equal(2, panne.Appels);
        Assert.Equal(evenements, espion.Recus);
    }

    [Fact]
    public async Task Sans_activite_commerciale_enregistree_le_signalement_ne_fait_rien()
    {
        var suivi = new SuiviAffairesDevis([], NullLogger<SuiviAffairesDevis>.Instance);
        await suivi.SignalerAsync(SuiviCommercialDevis.Evenement(D(EtatsDevis.Envoye), EvenementsPiece.Envoye));
    }
}
