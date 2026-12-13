using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Domain;
using Progix.Modules.Partenaires.Endpoints;
using Progix.Modules.Partenaires.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Partenaires;

/// <summary>Règle commune des doublons et création de partenaires depuis l'activité commerciale (lot 1).</summary>
public class PartenairesEcritureTests
{
    private static NouveauPartenaire Nouveau(string nom, string nature = Natures.Morale, string type = TypesPartenaire.ClientFinal, string? ice = null,
        string? cin = null, string? telephone = null, string? email = null, IReadOnlyList<ContactPartenaire>? contacts = null) =>
        new(type, nature, nom, ice, null, null, null, cin, null, "Casablanca", telephone, email, contacts ?? []);

    [Theory]
    [InlineData("Société Générale d'Études", "societegeneraledetudes")]
    [InlineData("  BÉTON-PLUS  s.a.r.l ", "betonplussarl")]
    public void Le_nom_se_compare_sans_accents_casse_ni_ponctuation(string nom, string attendu) =>
        Assert.Equal(attendu, DoublonsPartenaires.NomNormalise(nom));

    [Theory]
    [InlineData("+212 6 61 23 45 67", "661234567")]
    [InlineData("0661-23-45-67", "661234567")]
    [InlineData("00212661234567", "661234567")]
    public void Le_telephone_se_compare_sur_ses_neuf_derniers_chiffres(string tel, string attendu) =>
        Assert.Equal(attendu, DoublonsPartenaires.Chiffres(tel));

    [Fact]
    public void Une_personne_physique_se_reconnait_dans_les_deux_ordres_et_sans_civilite()
    {
        var p = new Partenaire { Nature = Natures.Physique, Civilite = "M.", Prenom = "Youssef", Nom = "Bennani" };
        var cles = DoublonsPartenaires.ClesNom(p);
        Assert.Contains(DoublonsPartenaires.NomNormalise("Youssef Bennani"), cles);
        Assert.Contains(DoublonsPartenaires.NomNormalise("BENNANI Youssef"), cles);
        Assert.DoesNotContain(DoublonsPartenaires.NomNormalise("M. Youssef Bennani"), cles);
    }

    [Fact]
    public void Un_nom_trop_court_ne_se_compare_pas() =>
        Assert.Empty(DoublonsPartenaires.ClesNom(Natures.Morale, "AB", null, null));

    [Fact]
    public void Ice_et_cin_se_comparent_sans_espaces_et_cin_en_majuscules()
    {
        Assert.Equal("001234567000089", DoublonsPartenaires.IceNet(" 001 234 567 000 089 "));
        Assert.Equal("AB123456", DoublonsPartenaires.CinNet("ab 123456"));
        Assert.Null(DoublonsPartenaires.IceNet("   "));
    }

    [Fact]
    public void Le_motif_du_contrat_privilegie_le_nom()
    {
        var p = new Partenaire();
        Assert.Equal("nom", new DoublonsPartenaires.Probable(p, true, true).Motif);
        Assert.Equal("telephone", new DoublonsPartenaires.Probable(p, false, true).Motif);
        Assert.Equal("même nom et même téléphone", new DoublonsPartenaires.Probable(p, true, true).Libelle);
    }

    [Fact]
    public void Une_personne_morale_se_cree_avec_les_controles_de_la_fiche()
    {
        var (input, refus) = PartenairesEcriture.VersInput(Nouveau("Immobilière Atlas", ice: "001 234 567 000 089", telephone: "0522000000",
            contacts: [new ContactPartenaire("Karim", "Gérant", "0661000000", null)]));
        Assert.Null(refus);
        Assert.Equal("Immobilière Atlas", input!.RaisonSociale);
        Assert.Equal("001234567000089", input.Ice);
        Assert.False(input.ExonereTva);
        Assert.Equal("Karim", Assert.Single(input.Contacts!).Nom);
    }

    [Fact]
    public void Un_ice_invalide_est_refuse_comme_sur_la_fiche()
    {
        var (input, refus) = PartenairesEcriture.VersInput(Nouveau("Immobilière Atlas", ice: "12345"));
        Assert.Null(input);
        Assert.Equal("L'ICE comporte 15 chiffres.", refus);
    }

    [Fact]
    public void Un_type_inconnu_est_refuse()
    {
        var (input, refus) = PartenairesEcriture.VersInput(Nouveau("X SARL", type: "promoteur"));
        Assert.Null(input);
        Assert.Contains("inconnu", refus);
    }

    [Fact]
    public void Une_personne_physique_s_ecrit_prenom_puis_nom()
    {
        var (input, refus) = PartenairesEcriture.VersInput(Nouveau("Youssef  El Amrani", Natures.Physique, cin: "ab123456"));
        Assert.Null(refus);
        Assert.Equal("Youssef", input!.Prenom);
        Assert.Equal("El Amrani", input.NomFamille);
        Assert.Null(input.RaisonSociale);
        Assert.Null(input.Civilite);
        Assert.Equal("AB123456", input.Cin);

        var (seul, motif) = PartenairesEcriture.VersInput(Nouveau("Bennani", Natures.Physique));
        Assert.Null(seul);
        Assert.Contains("prénom", motif);
    }

    [Fact]
    public void Un_partenaire_autre_n_exige_aucun_identifiant()
    {
        var (input, refus) = PartenairesEcriture.VersInput(Nouveau("Chantier du quartier", Natures.Autre));
        Assert.Null(refus);
        Assert.Equal("Chantier du quartier", input!.RaisonSociale);
        Assert.Empty(PartenairesEndpoints.Valider(input));
    }

    [Fact]
    public void Un_contact_sans_nom_ou_avec_courriel_invalide_est_refuse()
    {
        Assert.NotNull(PartenairesEcriture.ValiderContact(new ContactPartenaire(" ", null, null, null)));
        Assert.NotNull(PartenairesEcriture.ValiderContact(new ContactPartenaire("Karim", null, null, "karim.exemple")));
        Assert.Null(PartenairesEcriture.ValiderContact(new ContactPartenaire("Karim", "Gérant", "0661000000", "k@exemple.ma")));
    }

    [Fact]
    public void Une_coordonnee_vide_se_complete()
    {
        var (tel, mail, refus) = PartenairesEcriture.Completer(null, "", "0661000000", "a@b.ma");
        Assert.Null(refus);
        Assert.Equal("0661000000", tel);
        Assert.Equal("a@b.ma", mail);
    }

    [Fact]
    public void Une_coordonnee_existante_n_est_pas_remplacee_meme_identique()
    {
        // Refus sans comparaison : une valeur identique n'est pas confirmée à qui ne voit pas la coordonnée.
        var (tel, mail, refus) = PartenairesEcriture.Completer("0661000000", null, "0661000000", "a@b.ma");
        Assert.Null(tel);
        Assert.Null(mail);
        Assert.Equal("Le téléphone est déjà renseigné sur la fiche : une coordonnée existante ne se remplace pas.", refus);
    }

    [Fact]
    public void Completer_sans_valeur_ou_avec_courriel_invalide_est_refuse()
    {
        Assert.NotNull(PartenairesEcriture.Completer(null, null, " ", null).Refus);
        Assert.NotNull(PartenairesEcriture.Completer(null, null, null, "pas-un-courriel").Refus);
    }

    [Fact]
    public void Le_maitre_d_ouvrage_est_un_type_non_client()
    {
        Assert.Equal("Maître d'ouvrage", TypesPartenaire.Labels[TypesPartenaire.MaitreOuvrage]);
        Assert.DoesNotContain(TypesPartenaire.MaitreOuvrage, TypesPartenaire.Clients);
        Assert.Contains(TypesPartenaire.EntrepriseConstruction, TypesPartenaire.Clients);
    }

    [Fact]
    public void L_import_reconnait_le_type_maitre_d_ouvrage()
    {
        var l = ImportPartenaires.Colonnes.ToDictionary(c => c, _ => (string?)null);
        l["Type*"] = "Maitre d'ouvrage";
        l["Catégorie*"] = "Personne morale";
        l["Raison sociale ou nom*"] = "Al Omrane";
        var (i, refus) = ImportPartenaires.VersInput(l);
        Assert.Null(refus);
        Assert.Equal(TypesPartenaire.MaitreOuvrage, i!.Type);
    }
}
