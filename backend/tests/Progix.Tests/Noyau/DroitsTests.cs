using System.Security.Claims;
using Progix.Modules.Devis.Endpoints;
using Progix.Modules.Facturation.Endpoints;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Endpoints;
using Progix.SharedKernel;

namespace Progix.Tests.Noyau;

/// <summary>
/// Fonctions dynamiques : chaque fonction d'origine doit garder exactement les accès codés jusqu'ici.
/// Les tests comparent le catalogue aux anciennes listes de rôles, encore présentes dans le code pendant le remplacement.
/// </summary>
public class DroitsTests
{
    private static readonly string[] Tous = Roles.All.Select(r => r.Code).ToArray();

    /// <summary>Personne qui porte une fonction d'origine : son rôle et les droits repris pour elle.</summary>
    private static ClaimsPrincipal Personne(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role), .. Droits.Revendications(Droits.Origine(role))], "test"));

    /// <summary>Pour chaque fonction d'origine, l'ancien contrôle et la fonctionnalité donnent la même réponse.</summary>
    private static void Equivalent(string fonctionnalite, Func<ClaimsPrincipal, bool> ancien)
    {
        foreach (var role in Tous)
        {
            var p = Personne(role);
            Assert.True(ancien(p) == p.Peut(fonctionnalite), $"{fonctionnalite} pour {role} : avant {ancien(p)}, après {p.Peut(fonctionnalite)}.");
        }
    }

    private static Func<ClaimsPrincipal, bool> Parmi(IEnumerable<string> roles) => p => roles.Any(p.IsInRole);

    [Fact]
    public void Le_directeur_a_l_acces_complet_et_le_niveau_le_plus_haut_partout()
    {
        var d = Personne(Roles.Directeur);
        Assert.True(d.AAccesComplet());
        Assert.All(Droits.Catalogue, f => Assert.Equal(f.Maximum, d.Niveau(f.Code)));
        Assert.False(d.SeulementAffectations());
    }

    [Fact]
    public void Les_codes_du_catalogue_sont_uniques_et_les_niveaux_dans_leurs_bornes()
    {
        Assert.Equal(Droits.Catalogue.Count, Droits.Catalogue.Select(f => f.Code).Distinct().Count());
        Assert.All(Droits.Catalogue, f =>
        {
            Assert.InRange(f.Maximum, Droits.Consultation, f.Action ? Droits.Autorise : Droits.Suppression);
            Assert.All(f.Origine.Values, n => Assert.InRange(n, Droits.Consultation, f.Maximum));
            Assert.NotNull(Habilitations.Trouver(f.ModuleHerite));
        });
    }

    [Fact]
    public void Les_actions_reprennent_les_anciennes_listes_de_roles()
    {
        Equivalent(Droits.DevisRelecture, DevisEtatsEndpoints.PeutRevoir);
        Equivalent(Droits.DevisValidation, DevisEtatsEndpoints.PeutSigner);
        Equivalent(Droits.CommandePreparation, CommandesEndpoints.PeutPreparer);
        Equivalent(Droits.CommandeReception, CommandesEndpoints.PeutRecevoir);
        Equivalent(Droits.CommandeAnnulation, CommandesEndpoints.PeutAnnuler);
        Equivalent(Droits.EncaissementsAnnulation, Parmi(EncaissementsEndpoints.RolesAnnulation));
        Equivalent(Droits.AvoirsAnnulation, Parmi(AvoirsEndpoints.RolesAnnulation));
        Equivalent(Droits.ContratsAnnulation, Parmi(EncaissementsEndpoints.RolesAnnulation));
        Equivalent(Droits.Attestations, Parmi(CourriersEndpoints.RolesAttestation));
        Equivalent(Droits.Conformite, Parmi(RepartitionEndpoints.RolesConformite));
        Equivalent(Droits.EtudesAffectation, Parmi(EtudeDalle.RolesAffectation));
        Equivalent(Droits.ExecutionAffectation, Parmi(ExecutionDalle.RolesAffectation));
        Equivalent(Droits.ChantierAffectation, Parmi(ChantierDalle.RolesAffectation));
        Equivalent(Droits.Adapt, Parmi(DallesEndpoints.RolesAdapt));
        Equivalent(Droits.ProjetsSuppression, Parmi(Policies.RolesSuppressionProjet));
        Equivalent(Droits.ProjetsEntite, Parmi(Policies.RolesChangementEntite));
        Equivalent(Droits.Montants, Parmi(Policies.RolesDevis));
        // Dépenses : la saisie couvre le bureau et le chantier (le chantier passait par son propre menu) ; la consultation, les autres fonctions du module.
        Equivalent(Droits.Depenses, p => Parmi(DepensesDalleEndpoints.RolesSaisie)(p) || Habilitations.ParDefaut(p.FindFirstValue(ClaimTypes.Role)!, Habilitations.Depenses) > 0);
        foreach (var role in Tous.Where(r => r != Roles.Directeur))
            Assert.Equal(DepensesDalleEndpoints.RolesSaisie.Contains(role), Droits.Origine(role).Niveau(Droits.Depenses) >= Droits.Modification);
    }

    [Fact]
    public void Chaque_etape_du_chantier_reprend_ses_fonctions_plus_la_direction()
    {
        foreach (var e in Etapes.All)
            Equivalent(Droits.Etape(e.Numero), Parmi([.. e.Roles, .. Policies.RolesDirection]));
    }

    [Fact]
    public void Les_ecrans_reprennent_les_modules_par_defaut()
    {
        (string Fonctionnalite, string Module)[] paires =
        [
            (Droits.Projets, Habilitations.Projets), (Droits.ProjetsFiche, Habilitations.GestionProjets), (Droits.Dalles, Habilitations.Dalles),
            (Droits.Devis, Habilitations.Devis), (Droits.Clients, Habilitations.Clients), (Droits.Livraisons, Habilitations.Livraisons),
            (Droits.Factures, Habilitations.Facturation), (Droits.Tresorerie, Habilitations.Tresorerie), (Droits.Etudes, Habilitations.Etude),
            (Droits.Execution, Habilitations.Execution), (Droits.Chantier, Habilitations.Chantier), (Droits.Logistique, Habilitations.Logistique),
            (Droits.ChargeIngenieurs, Habilitations.RepartitionIngenieurs), (Droits.PerformanceDessinateurs, Habilitations.PerformanceDessinateurs),
            (Droits.PerformanceIngenieurs, Habilitations.PerformanceIngenieurs), (Droits.Niveaux, Habilitations.Niveaux),
            (Droits.Contrats, Habilitations.Contrats), (Droits.Courriers, Habilitations.Courriers), (Droits.Paiements, Habilitations.Paiements),
            (Droits.TypesConstruction, Habilitations.TypesConstruction), (Droits.Forfaits, Habilitations.Forfaits),
            (Droits.Commerciaux, Habilitations.Commerciaux), (Droits.Parametrage, Habilitations.Parametrage),
        ];
        foreach (var (f, m) in paires)
            Equivalent(f, p => Habilitations.ParDefaut(p.FindFirstValue(ClaimTypes.Role)!, m) > Habilitations.Aucun);
    }

    [Fact]
    public void Qualites_perimetre_et_page_d_arrivee_reprennent_les_fonctions_d_origine()
    {
        Assert.True(Personne(Roles.Ingenieur).AQualite(Droits.QualiteIngenieur));
        Assert.True(Personne(Roles.IngenieurChef).AQualite(Droits.QualiteIngenieur));
        Assert.False(Personne(Roles.ChefProjet).AQualite(Droits.QualiteIngenieur));
        Assert.True(Personne(Roles.ChefChantier).SeulementAffectations());
        Assert.False(Personne(Roles.ResponsableChantier).SeulementAffectations());
        Assert.Equal("/chantier", Droits.Origine(Roles.ChefRegion).PageArrivee);
        Assert.Null(Droits.Origine(Roles.ResponsableAdministratif).PageArrivee);
    }

    [Fact]
    public void Une_fonction_creee_reprend_sa_reference_ajustee_par_ses_habilitations()
    {
        // Dessinateur auquel on avait ouvert les devis en écriture : il voit et modifie les devis, sans les actions réservées.
        var dessinateur = Droits.Reprise(Roles.Dessinateur, m => m == Habilitations.Devis ? Habilitations.Ecriture : null);
        Assert.Equal(Droits.Modification, dessinateur.Niveau(Droits.Devis));
        Assert.Equal(Droits.Aucun, dessinateur.Niveau(Droits.DevisValidation));
        Assert.Equal(Droits.Modification, dessinateur.Niveau(Droits.Execution));
        Assert.Contains(Droits.QualiteDessinateur, dessinateur.Qualites);

        // Ingénieur sans devis, et études en lecture seule : ni devis, ni affectation, études en consultation.
        var ingenieur = Droits.Reprise(Roles.IngenieurChef, m => m == Habilitations.Devis ? Habilitations.Aucun : m == Habilitations.Etude ? Habilitations.Lecture : null);
        Assert.Equal(Droits.Aucun, ingenieur.Niveau(Droits.Devis));
        Assert.Equal(Droits.Aucun, ingenieur.Niveau(Droits.Montants));
        Assert.Equal(Droits.Consultation, ingenieur.Niveau(Droits.Etudes));
        Assert.Equal(Droits.Aucun, ingenieur.Niveau(Droits.EtudesAffectation));
        Assert.Equal(Droits.Origine(Roles.IngenieurChef).Niveau(Droits.Clients), ingenieur.Niveau(Droits.Clients));
    }
}
