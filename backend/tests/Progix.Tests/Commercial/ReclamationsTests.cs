using Progix.Modules.Commercial.Domain;

namespace Progix.Tests.Commercial;

/// <summary>Circuit des réclamations (lot 8) : délais (décision D11), échéance, escalade unique par échéance, étapes et champs obligatoires.</summary>
public class ReclamationsTests
{
    private static readonly DateTime T0 = new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Responsable = Guid.NewGuid(), Qualite = Guid.NewGuid();

    private static Reclamation Nouvelle(string delai = DelaisReclamation.H48)
    {
        var r = new Reclamation { Numero = "RCL-00001-2026", Entite = "BBR", Description = "Casse à la livraison" };
        CircuitReclamation.Demarrer(r, "production", Responsable, "Responsable", delai, T0, null);
        return r;
    }

    private static Reclamation EnVerification()
    {
        var r = Nouvelle();
        Assert.Null(CircuitReclamation.Traiter(r, Responsable, TypesTraitement.Remplacer, null, "Palette remplacée", null, T0.AddHours(5), null));
        return r;
    }

    [Theory]
    [InlineData(DelaisReclamation.H24, 24)]
    [InlineData(DelaisReclamation.H48, 48)]
    [InlineData(DelaisReclamation.Plus48h, 120)]
    public void Les_delais_par_defaut_sont_24_h_48_h_et_5_jours(string delai, int heures)
    {
        Assert.Equal(heures, CircuitReclamation.Heures(delai, null));
        Assert.Equal(T0.AddHours(heures), CircuitReclamation.Echeance(T0, delai, null));
    }

    [Fact]
    public void Plus_de_48_h_vaut_cinq_jours_et_se_regle_dans_les_parametres()
    {
        Assert.Equal(5 * 24, CircuitReclamation.Heures(DelaisReclamation.Plus48h, new Dictionary<string, string>()));
        var reglage = new Dictionary<string, string> { [ClesParametre.HeuresPlus48h] = "96", [ClesParametre.HeuresH24] = "12", [ClesParametre.HeuresH48] = "abc" };
        Assert.Equal(96, CircuitReclamation.Heures(DelaisReclamation.Plus48h, reglage));
        Assert.Equal(12, CircuitReclamation.Heures(DelaisReclamation.H24, reglage));
        // Paramètre invalide : retour à la valeur de départ.
        Assert.Equal(48, CircuitReclamation.Heures(DelaisReclamation.H48, reglage));
    }

    [Fact]
    public void L_enregistrement_met_la_reclamation_en_traitement_avec_son_echeance()
    {
        var r = Nouvelle(DelaisReclamation.Plus48h);
        Assert.Equal(EtapesReclamation.Traitement, r.Etape);
        Assert.Equal(T0.AddDays(5), r.Echeance);
        Assert.Equal(Responsable, r.ResponsableId);
        Assert.Null(r.EscaladeLe);
    }

    [Fact]
    public void L_escalade_ne_vise_que_le_traitement_hors_delai_pas_encore_escalade()
    {
        var r = Nouvelle();
        Assert.False(CircuitReclamation.DoitEtreEscaladee(r, T0.AddHours(47)));
        Assert.True(CircuitReclamation.DoitEtreEscaladee(r, T0.AddHours(49)));
        r.EscaladeLe = T0.AddHours(50);
        Assert.True(CircuitReclamation.HorsDelai(r, T0.AddHours(51)));
        Assert.False(CircuitReclamation.DoitEtreEscaladee(r, T0.AddHours(51)));
        // Hors du traitement, le délai ne compte plus.
        var v = EnVerification();
        Assert.False(CircuitReclamation.HorsDelai(v, T0.AddDays(30)));
    }

    [Fact]
    public void Le_traitement_exige_un_type_et_une_action_et_fixe_la_verification_a_7_jours()
    {
        var r = Nouvelle();
        Assert.Equal("Choisissez le type de traitement.", CircuitReclamation.Traiter(r, Responsable, null, null, "Action menée", null, T0, null));
        Assert.Equal("Précisez le traitement.", CircuitReclamation.Traiter(r, Responsable, TypesTraitement.Autre, " ", "Action menée", null, T0, null));
        Assert.Equal("Décrivez l'action menée.", CircuitReclamation.Traiter(r, Responsable, TypesTraitement.Corriger, null, "abc", null, T0, null));
        Assert.Equal(EtapesReclamation.Traitement, r.Etape);

        Assert.Null(CircuitReclamation.Traiter(r, Responsable, TypesTraitement.Corriger, "ignoré", "Livraison corrigée", null, T0.AddHours(3), null));
        Assert.Equal(EtapesReclamation.Verification, r.Etape);
        Assert.Equal(new DateOnly(2026, 12, 21), r.VerificationPrevueLe);
        Assert.Null(r.TypeTraitementAutre);
        Assert.Equal(Responsable, r.TraitementViseParId);
        // Une deuxième visa est refusée : la réclamation n'est plus en traitement.
        Assert.NotNull(CircuitReclamation.Traiter(r, Responsable, TypesTraitement.Corriger, null, "Livraison corrigée", null, T0, null));
    }

    [Fact]
    public void Le_delai_de_verification_par_defaut_se_regle()
    {
        var r = Nouvelle();
        var reglage = new Dictionary<string, string> { [ClesParametre.JoursVerification] = "10" };
        Assert.Null(CircuitReclamation.Traiter(r, Responsable, TypesTraitement.Corriger, null, "Livraison corrigée", null, T0, reglage));
        Assert.Equal(new DateOnly(2026, 12, 24), r.VerificationPrevueLe);
    }

    [Fact]
    public void Une_verification_non_efficace_renvoie_en_traitement_avec_une_nouvelle_echeance_et_une_relance()
    {
        var r = EnVerification();
        r.EscaladeLe = T0.AddDays(3);
        Assert.Equal("Indiquez le résultat de la vérification.", CircuitReclamation.Verifier(r, Qualite, "bof", "x", T0, null));
        Assert.Equal("Expliquez pourquoi le traitement n'est pas satisfaisant.", CircuitReclamation.Verifier(r, Qualite, ResultatsVerification.NonEfficace, "  ", T0, null));
        Assert.Equal("Expliquez pourquoi le traitement n'est pas satisfaisant.", CircuitReclamation.Verifier(r, Qualite, ResultatsVerification.NonEffectue, null, T0, null));
        Assert.Equal(EtapesReclamation.Verification, r.Etape);

        var verifie = T0.AddDays(8);
        Assert.Null(CircuitReclamation.Verifier(r, Qualite, ResultatsVerification.NonEffectue, "Rien n'a été fait", verifie, null));
        Assert.Equal(EtapesReclamation.Traitement, r.Etape);
        Assert.Equal(verifie.AddHours(48), r.Echeance);
        Assert.Null(r.EscaladeLe);
        Assert.Equal(1, r.NombreRelances);
        Assert.Equal(Qualite, r.VerificationViseeParId);
        // La nouvelle échéance dépassée escalade de nouveau.
        Assert.True(CircuitReclamation.DoitEtreEscaladee(r, verifie.AddHours(49)));
    }

    [Fact]
    public void Une_verification_efficace_passe_a_l_analyse_sans_relance()
    {
        var r = EnVerification();
        Assert.Null(CircuitReclamation.Verifier(r, Qualite, ResultatsVerification.Efficace, null, T0.AddDays(2), null));
        Assert.Equal(EtapesReclamation.Analyse, r.Etape);
        Assert.Equal(0, r.NombreRelances);
        Assert.NotNull(CircuitReclamation.Verifier(r, Qualite, ResultatsVerification.Efficace, null, T0, null));
    }

    [Fact]
    public void L_analyse_exige_un_commentaire_et_la_fiche_progres_si_action_corrective_puis_cloture()
    {
        var r = EnVerification();
        Assert.NotNull(CircuitReclamation.Analyser(r, Qualite, "Analyse", false, null, T0));
        CircuitReclamation.Verifier(r, Qualite, ResultatsVerification.Efficace, null, T0.AddDays(2), null);

        Assert.Equal("Rédigez l'analyse.", CircuitReclamation.Analyser(r, Qualite, " ", false, null, T0));
        Assert.Equal("Indiquez si une action corrective est nécessaire.", CircuitReclamation.Analyser(r, Qualite, "Cause : chargement", null, null, T0));
        Assert.Equal("Indiquez le numéro de la fiche progrès.", CircuitReclamation.Analyser(r, Qualite, "Cause : chargement", true, "  ", T0));
        Assert.Equal(EtapesReclamation.Analyse, r.Etape);

        var fin = T0.AddDays(3);
        Assert.Null(CircuitReclamation.Analyser(r, Qualite, "Cause : chargement", true, " FP-2026-014 ", fin));
        Assert.Equal(EtapesReclamation.Cloturee, r.Etape);
        Assert.Equal("FP-2026-014", r.FicheProgresNumero);
        Assert.Equal(fin, r.ClotureeLe);
    }

    [Fact]
    public void Sans_action_corrective_la_fiche_progres_est_ignoree()
    {
        var r = EnVerification();
        CircuitReclamation.Verifier(r, Qualite, ResultatsVerification.Efficace, null, T0.AddDays(2), null);
        Assert.Null(CircuitReclamation.Analyser(r, Qualite, "Cas isolé", false, "FP-1", T0.AddDays(3)));
        Assert.Null(r.FicheProgresNumero);
        Assert.False(r.ActionCorrective);
    }

    [Fact]
    public void La_reaffectation_recalcule_l_echeance_et_remet_l_escalade_a_zero_seulement_en_traitement()
    {
        var r = Nouvelle();
        r.EscaladeLe = T0.AddDays(3);
        var autre = Guid.NewGuid();
        var maintenant = T0.AddDays(4);
        Assert.Equal("Délai inconnu.", CircuitReclamation.Reaffecter(r, "logistique", autre, "Autre", "h72", maintenant, null));
        Assert.Null(CircuitReclamation.Reaffecter(r, "logistique", autre, "Autre", DelaisReclamation.Plus48h, maintenant, null));
        Assert.Equal(autre, r.ResponsableId);
        Assert.Equal("logistique", r.ServiceCode);
        Assert.Equal(maintenant.AddDays(5), r.Echeance);
        Assert.Null(r.EscaladeLe);
        // Sans délai donné, le délai d'origine est gardé.
        Assert.Null(CircuitReclamation.Reaffecter(r, "logistique", autre, "Autre", null, maintenant, null));
        Assert.Equal(DelaisReclamation.Plus48h, r.Delai);

        var v = EnVerification();
        Assert.Equal("Seule une réclamation en traitement peut être réaffectée.", CircuitReclamation.Reaffecter(v, "logistique", autre, "Autre", null, maintenant, null));
    }

    [Fact]
    public void La_nature_se_renseigne_par_un_service_un_produit_ou_un_texte_libre()
    {
        Assert.NotNull(CircuitReclamation.ErreurNature([], [], null));
        Assert.NotNull(CircuitReclamation.ErreurNature([], [], "  "));
        Assert.Null(CircuitReclamation.ErreurNature(["hourdis"], [], null));
        Assert.Null(CircuitReclamation.ErreurNature([], ["retard_livraison"], null));
        Assert.Null(CircuitReclamation.ErreurNature([], [], "Autre souci"));
    }
}
