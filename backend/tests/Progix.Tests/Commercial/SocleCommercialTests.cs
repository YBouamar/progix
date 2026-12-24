using System.Security.Claims;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Infrastructure;
using Progix.Modules.Identity.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Commercial;

/// <summary>Socle de l'activité commerciale (lot 0) : catalogue version 9, fonctions d'origine, complément des fonctions réglées à la main, masquage.</summary>
public class SocleCommercialTests
{
    private static readonly string[] Nouvelles =
        [Roles.TechnicoCommercial, Roles.DirecteurCommercial, Roles.ManagerCommercial, Roles.ComptabiliteClient, Roles.SecretariatCommercial];

    private static ClaimsPrincipal Personne(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role),
            .. Droits.Revendications(Droits.Origine(role))], "test"));

    [Fact]
    public void Les_cinq_fonctions_sont_ajoutees_en_version_9_et_l_agent_commercial_est_retire()
    {
        Assert.True(Droits.VersionCatalogue >= 9);
        Assert.All(Nouvelles, r => Assert.Equal(9, Droits.FonctionsAjoutees[r]));
        Assert.All(Nouvelles, r => Assert.Contains(Roles.Proposees, d => d.Code == r));
        Assert.DoesNotContain(Roles.Proposees, d => d.Code == Roles.AgentCommercial);
        Assert.Equal(Roles.TechnicoCommercial, Roles.Remplacements[Roles.AgentCommercial]);
        Assert.False(Roles.Find(Roles.TechnicoCommercial)!.VoitMontants);
        Assert.True(Roles.Find(Roles.DirecteurCommercial)!.VoitMontants);
    }

    [Fact]
    public void Le_technico_commercial_n_a_que_des_droits_commerciaux_limites_a_son_portefeuille()
    {
        var p = Droits.Origine(Roles.TechnicoCommercial);
        Assert.NotEmpty(p.Niveaux);
        // Le planning des demandes (version 17) lui est ouvert en plus, comme à l'agent commercial en production.
        Assert.All(p.Niveaux.Keys.Where(c => c != Droits.Planning), code => Assert.StartsWith("com_", code));
        Assert.True(p.SeulementAffectations);
        Assert.Contains(Droits.QualiteCommercial, p.Qualites);
        Assert.Equal("/commercial", p.PageArrivee);
        Assert.False(p.Niveaux.ContainsKey(Droits.ComCoordonnees));
        Assert.Equal(Droits.Modification, p.Niveau(Droits.ComAffaires));
    }

    [Fact]
    public void Matrice_par_defaut_des_circuits()
    {
        Assert.True(Personne(Roles.ResponsableAdministratif).Peut(Droits.ComOuvertureRevue));
        Assert.True(Personne(Roles.ComptabiliteClient).Peut(Droits.ComOuvertureSaisie));
        Assert.True(Personne(Roles.DirecteurCommercial).Peut(Droits.ComPlafondAvis));
        Assert.False(Personne(Roles.DirecteurCommercial).Peut(Droits.ComPlafondDecision));
        Assert.True(Personne(Roles.Directeur).Peut(Droits.ComPlafondDecision));
        Assert.True(Personne(Roles.ResponsableQualite).Peut(Droits.ComReclamationsQualite));
        // Qualité et logistique consultent les réclamations sans en créer (réserve C5).
        Assert.False(Personne(Roles.ResponsableQualite).Peut(Droits.ComReclamations, Droits.Modification));
        Assert.True(Personne(Roles.ResponsableLogistique).Peut(Droits.ComCarnet, Droits.Modification));
        // Les ingénieurs n'ont aucun droit sur les affaires : ils voient celles qu'ils étudient par le périmètre.
        Assert.Equal(Droits.Aucun, Personne(Roles.Ingenieur).Niveau(Droits.ComAffaires));
    }

    [Fact]
    public void Une_fonction_d_origine_reglee_a_la_main_recoit_seulement_les_fonctionnalites_commerciales()
    {
        // Le forçage des étapes (version 11), la synthèse (version 12), le bordereau BCT (version 14), le planning (version 17) et les fichiers des dalles (version 18) sont complétés à part : ils ne sont pas regardés ici.
        var ajouts = DroitsFonctions.Completements(Roles.ResponsableAdministratif, 8).Where(x => x.Code is not (Droits.EtapeForcage or Droits.Synthese or Droits.BordereauBct or Droits.Planning or Droits.FichiersDallesValidation)).ToDictionary(x => x.Code, x => x.Niveau);
        Assert.Contains(Droits.ComOuvertureRevue, ajouts.Keys);
        Assert.All(ajouts.Keys, code => Assert.StartsWith("com_", code));
        Assert.DoesNotContain(DroitsFonctions.Completements(Roles.ResponsableAdministratif, 9), x => x.Code is not (Droits.EtapeForcage or Droits.Synthese or Droits.BordereauBct or Droits.Planning or Droits.FichiersDallesValidation));
        Assert.Empty(DroitsFonctions.Completements(Roles.Dessinateur, 8));
    }

    [Fact]
    public void Les_coordonnees_sont_masquees_sans_le_droit()
    {
        var tc = Personne(Roles.TechnicoCommercial);
        var sec = Personne(Roles.SecretariatCommercial);
        Assert.Null(Masquage.Coordonnee(tc, "0522000000"));
        Assert.True(Masquage.EstMasquee(tc, "0522000000"));
        Assert.Equal("0522000000", Masquage.Coordonnee(sec, "0522000000"));
        // Une coordonnée vide se complète, une coordonnée existante ne se remplace pas.
        Assert.Equal("0600000000", Masquage.AEnregistrer(tc, null, "0600000000"));
        Assert.Equal("0522000000", Masquage.AEnregistrer(tc, "0522000000", "0600000000"));
    }

    [Fact]
    public void La_societe_par_defaut_est_celle_du_compte_sinon_becomar()
    {
        var limite = new ClaimsPrincipal(new ClaimsIdentity([new Claim(Droits.ClaimEntite, Entites.Apt)], "test"));
        Assert.Equal(Entites.Apt, Perimetre.SocieteParDefaut(limite));
        Assert.Equal(Entites.Bbr, Perimetre.SocieteParDefaut(new ClaimsPrincipal(new ClaimsIdentity([], "test"))));
        Assert.Equal(EntitesPiecesCommercial.Affaires, "commercial/affaires");
    }
}

public class NormalisationNomsTests
{
    [Theory]
    [InlineData("Société Générale  d'Études, SARL", "societe generale d etudes sarl")]
    [InlineData("ÉLAN-BTP", "elan btp")]
    public void Le_nom_normalise_ignore_accents_casse_et_ponctuation(string nom, string attendu) =>
        Assert.Equal(attendu, Progix.Modules.Commercial.Application.Fiches.Cle(nom));
}
