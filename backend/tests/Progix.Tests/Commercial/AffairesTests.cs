using System.Security.Claims;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Progix.SharedKernel;
using static Progix.Modules.Commercial.Domain.Pipeline;

namespace Progix.Tests.Commercial;

/// <summary>Affaires (lot 6) : dates du pipeline, statuts automatiques d'après les pièces (D4, D16), refus des changements à la main, devis signé (D8).</summary>
public class AffairesTests
{
    private static readonly DateOnly Jour = new(2026, 12, 13);

    private static Affaire Affaire(string statut = StatutsAffaire.Contact) => new() { Statut = statut, Code = "AFF-00001-2026", Projet = "Résidence Atlas" };

    private static EtatPieces Pieces(DateOnly? remis = null, params bool[] commandesLivrees) =>
        new(true, remis, commandesLivrees.Select(l => new Commande(Jour, l)).ToList());

    // ----- dates du pipeline (règles d'Accroch')

    [Fact]
    public void En_etude_et_devis_remis_fixent_leur_date_une_seule_fois()
    {
        var a = Affaire();
        Appliquer(a, StatutsAffaire.EnEtude, Jour);
        Assert.Equal(Jour, a.DebutEtude);
        Appliquer(a, StatutsAffaire.DevisRemis, Jour);
        Assert.Equal(Jour, a.DateOffre);
        Appliquer(a, StatutsAffaire.EnEtude, Jour.AddDays(5));
        Appliquer(a, StatutsAffaire.DevisRemis, Jour.AddDays(5));
        Assert.Equal(Jour, a.DebutEtude);
        Assert.Equal(Jour, a.DateOffre);
    }

    [Fact]
    public void L_accroche_fixe_accroche_et_cloture_efface_la_perte_et_la_prochaine_action_et_le_retour_en_arriere_efface_les_dates()
    {
        var a = Affaire(StatutsAffaire.Negociation);
        a.MotifPerte = "prix";
        a.ConcurrentId = Guid.NewGuid();
        a.ProchaineAction = "Relancer";
        a.ProchaineActionDate = Jour;
        Appliquer(a, StatutsAffaire.Accrochee, Jour);
        Assert.Equal((Jour, Jour), (a.DateAccroche!.Value, a.DateCloture!.Value));
        Assert.Null(a.MotifPerte);
        Assert.Null(a.ConcurrentId);
        Assert.Null(a.ProchaineAction);
        Assert.Null(a.ProchaineActionDate);

        Appliquer(a, StatutsAffaire.Concretisee, Jour.AddDays(30));
        Assert.Equal(Jour, a.DateAccroche);

        Appliquer(a, StatutsAffaire.Negociation, Jour.AddDays(40));
        Assert.Null(a.DateAccroche);
        Assert.Null(a.DateCloture);
        Assert.Equal(StatutsAffaire.Negociation, a.Statut);
    }

    [Fact]
    public void La_perte_clot_l_affaire_sans_accroche_ni_prochaine_action()
    {
        var a = Affaire(StatutsAffaire.Accrochee);
        a.DateAccroche = Jour;
        a.ProchaineAction = "Relancer";
        var concurrent = Guid.NewGuid();
        Perdre(a, "prix", "Écart de 8 %", concurrent, "Hourdis", "Offre concurrente", null, Jour);
        Assert.Equal(StatutsAffaire.Ratee, a.Statut);
        Assert.Equal(Jour, a.DateCloture);
        Assert.Null(a.DateAccroche);
        Assert.Null(a.ProchaineAction);
        Assert.Equal(("prix", concurrent), (a.MotifPerte!, a.ConcurrentId!.Value));
    }

    // ----- statuts automatiques (D4, D16)

    [Fact]
    public void Les_pieces_font_avancer_l_affaire_devis_remis_puis_accrochee_puis_concretisee()
    {
        Assert.Equal(new Decision(StatutsAffaire.DevisRemis, false), Decider(StatutsAffaire.Contact, Pieces(Jour)));
        Assert.Equal(new Decision(StatutsAffaire.Accrochee, false), Decider(StatutsAffaire.DevisRemis, Pieces(Jour, false)));
        Assert.Equal(new Decision(StatutsAffaire.Concretisee, false), Decider(StatutsAffaire.Accrochee, Pieces(Jour, true)));
        // D'un coup, sans passer par les étapes.
        Assert.Equal(new Decision(StatutsAffaire.Concretisee, false), Decider(StatutsAffaire.Contact, Pieces(null, true, true)));
    }

    [Fact]
    public void Concretisee_seulement_quand_chaque_commande_retenue_est_entierement_livree()
    {
        Assert.False(Pieces(null, true, false).Concretisee);
        Assert.True(Pieces(null, true, true).Concretisee);
        Assert.False(Pieces(Jour).Concretisee);
        Assert.Equal(StatutsAffaire.Accrochee, Pieces(null, true, false).Niveau);
    }

    [Fact]
    public void Plus_aucun_devis_valide_ni_commande_ramene_une_affaire_gagnee_en_negociation_jamais_en_ratee()
    {
        Assert.Equal(new Decision(StatutsAffaire.Negociation, true), Decider(StatutsAffaire.Accrochee, Pieces(Jour)));
        Assert.Equal(new Decision(StatutsAffaire.Negociation, true), Decider(StatutsAffaire.Concretisee, Pieces()));
    }

    [Fact]
    public void Une_affaire_concretisee_qui_n_est_plus_entierement_livree_redevient_accrochee_sans_recul()
    {
        Assert.Equal(new Decision(StatutsAffaire.Accrochee, false), Decider(StatutsAffaire.Concretisee, Pieces(null, false)));
    }

    [Fact]
    public void Ni_une_affaire_ratee_ni_une_affaire_sans_lien_ne_change_d_office_et_un_statut_ouvert_ne_recule_pas()
    {
        Assert.Equal(Decision.Rien, Decider(StatutsAffaire.Ratee, Pieces(null, true)));
        Assert.Equal(Decision.Rien, Decider(StatutsAffaire.Accrochee, EtatPieces.SansLien));
        Assert.Equal(Decision.Rien, Decider(StatutsAffaire.Negociation, Pieces(Jour)));
        Assert.Equal(Decision.Rien, Decider(StatutsAffaire.DevisRemis, Pieces()));
    }

    // ----- statut à la main

    [Fact]
    public void Concretisee_et_ratee_ne_se_choisissent_pas_a_la_main()
    {
        Assert.NotNull(RefusManuel(StatutsAffaire.Accrochee, StatutsAffaire.Concretisee, EtatPieces.SansLien));
        Assert.NotNull(RefusManuel(StatutsAffaire.Negociation, StatutsAffaire.Ratee, EtatPieces.SansLien));
        Assert.NotNull(RefusManuel(StatutsAffaire.Negociation, "inconnu", EtatPieces.SansLien));
    }

    [Fact]
    public void Sans_lien_tout_statut_du_pipeline_se_choisit_a_la_main_accrochee_comprise()
    {
        foreach (var s in SaisisALaMain) Assert.Null(RefusManuel(StatutsAffaire.Contact, s, EtatPieces.SansLien));
        Assert.Null(RefusManuel(StatutsAffaire.Ratee, StatutsAffaire.Negociation, EtatPieces.SansLien));
    }

    [Fact]
    public void Avec_des_pieces_liees_elles_font_foi_pour_l_accroche_et_le_retour_en_arriere()
    {
        Assert.NotNull(RefusManuel(StatutsAffaire.Negociation, StatutsAffaire.Accrochee, Pieces(Jour)));
        Assert.NotNull(RefusManuel(StatutsAffaire.Accrochee, StatutsAffaire.Negociation, Pieces(null, false)));
        Assert.Null(RefusManuel(StatutsAffaire.DevisRemis, StatutsAffaire.Negociation, Pieces(Jour)));
        Assert.Null(RefusManuel(StatutsAffaire.Ratee, StatutsAffaire.Accrochee, Pieces(null, false)));
    }

    [Fact]
    public void Une_affaire_dont_un_devis_lie_est_valide_ne_se_clot_pas_ratee()
    {
        Assert.NotNull(RefusPerte(Pieces(null, false)));
        Assert.Null(RefusPerte(Pieces(Jour)));
        Assert.Null(RefusPerte(EtatPieces.SansLien));
    }

    [Fact]
    public void Le_motif_d_un_changement_automatique_se_lit_dans_la_chronologie()
    {
        Assert.Contains("plus aucun devis", PiecesAffaires.Motif(new Decision(StatutsAffaire.Negociation, true), StatutsAffaire.Accrochee));
        Assert.Contains("plus entièrement livrée", PiecesAffaires.Motif(new Decision(StatutsAffaire.Accrochee, false), StatutsAffaire.Concretisee));
        Assert.Contains("validé", PiecesAffaires.Motif(new Decision(StatutsAffaire.Accrochee, false), StatutsAffaire.Negociation));
    }

    [Fact]
    public void Rang_du_pipeline_et_libelles()
    {
        Assert.Equal(0, Rang(StatutsAffaire.Contact));
        Assert.Equal(5, Rang(StatutsAffaire.Concretisee));
        Assert.Equal(-1, Rang(StatutsAffaire.Ratee));
        Assert.Equal("Négociation", Libelle(StatutsAffaire.Negociation));
    }

    // ----- devis signé et cacheté (D8)

    private sealed class FichiersDeTest(params FichierResume[] fichiers) : IFichiersContenu
    {
        public List<string> Lus { get; } = [];

        public Task<IReadOnlyList<FichierResume>> ListerAsync(string contexte, Guid cibleId, string? categorie, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<FichierResume>>(contexte == IDevisDocuments.ContexteSigne ? fichiers.Where(f => f.CibleId == cibleId).ToList() : []);

        public Task<(FichierResume Fichier, MemoryStream Contenu)?> LireAsync(string contexte, Guid id, CancellationToken ct = default)
        {
            Lus.Add($"{contexte}:{id}");
            var f = fichiers.FirstOrDefault(x => x.Id == id);
            return Task.FromResult<(FichierResume, MemoryStream)?>(f is null ? null : (f, new MemoryStream([1, 2, 3])));
        }

        public Task EffacerAsync(string contexte, Guid cibleId) => throw new NotSupportedException();

        public Task<FichierResume> DeposerAsync(string contexte, Guid cibleId, string? categorie, string nom, string contentType, MemoryStream contenu, ClaimsPrincipal par, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task DeplacerAsync(string contexte, Guid cibleId, string nouveauContexte, Guid nouvelleCibleId, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task Le_devis_signe_servi_est_le_depot_le_plus_recent_du_contexte_devis_signe()
    {
        var devis = Guid.NewGuid();
        var ancien = new FichierResume(Guid.NewGuid(), devis, null, "devis-signe.jpg", 10, new DateTime(2026, 12, 1));
        var recent = new FichierResume(Guid.NewGuid(), devis, null, "Devis signé et cacheté.PDF", 10, new DateTime(2026, 12, 10));
        var fichiers = new FichiersDeTest(ancien, recent, new FichierResume(Guid.NewGuid(), Guid.NewGuid(), null, "autre.pdf", 1, DateTime.UtcNow));

        var lu = await PiecesAffaires.DevisSigneAsync(fichiers, devis);
        Assert.NotNull(lu);
        Assert.Equal(("Devis signé et cacheté.PDF", "application/pdf"), (lu.Value.Nom, lu.Value.TypeContenu));
        Assert.Equal([$"{IDevisDocuments.ContexteSigne}:{recent.Id}"], fichiers.Lus);
        Assert.Null(await PiecesAffaires.DevisSigneAsync(fichiers, Guid.NewGuid()));
    }

    [Fact]
    public void Le_type_du_fichier_servi_suit_son_extension()
    {
        Assert.Equal("image/jpeg", PiecesAffaires.TypeContenu("scan.JPEG"));
        Assert.Equal("image/png", PiecesAffaires.TypeContenu("scan.png"));
        Assert.Equal("application/octet-stream", PiecesAffaires.TypeContenu("scan"));
    }
}
