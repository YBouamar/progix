using System.Security.Claims;
using Progix.Modules.Projets;
using Progix.Modules.Projets.Domain;
using Progix.Modules.Projets.Endpoints;
using Progix.Modules.Identity.Infrastructure;
using Progix.SharedKernel;

namespace Progix.Tests.Projets;

/// <summary>Retours de l'équipe du 2026-12-17 : forcer une étape avec un motif, doubler les ancrages dalle par dalle.</summary>
public class ForcageEtAncragesTests
{
    private static ClaimsPrincipal Personne(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role),
            .. Droits.Revendications(Droits.Origine(role))], "test"));

    [Fact]
    public void Forcer_revient_au_chef_de_projet_au_directeur_et_au_responsable_administratif()
    {
        Assert.True(Droits.VersionCatalogue >= 11);
        Assert.Contains(Droits.EtapeForcage, Droits.FonctionnalitesCompletees[11]);
        Assert.True(Personne(Roles.ChefProjet).Peut(Droits.EtapeForcage));
        Assert.True(Personne(Roles.ResponsableAdministratif).Peut(Droits.EtapeForcage));
        Assert.True(Personne(Roles.Directeur).Peut(Droits.EtapeForcage));
        Assert.False(Personne(Roles.ResponsableChantier).Peut(Droits.EtapeForcage));
        Assert.False(Personne(Roles.ChefChantier).Peut(Droits.EtapeForcage));
        Assert.False(Personne(Roles.Ingenieur).Peut(Droits.EtapeForcage));
        // Une fonction d'origine réglée à la main reçoit le forçage en version 11, et seulement lui.
        Assert.Equal([(Droits.EtapeForcage, Droits.Autorise)], DroitsFonctions.Completements(Roles.ResponsableAdministratif, 10).Where(x => x.Code != Droits.Synthese).Select(x => (x.Code, x.Niveau)));
        Assert.Empty(DroitsFonctions.Completements(Roles.ResponsableChantier, 10));
    }

    [Theory]
    [InlineData(4, 3, "commande sans câbles", null)]
    [InlineData(4, 3, "  ", "Le motif est obligatoire")]
    [InlineData(6, 3, "saut", "Seule l'étape en cours")]
    [InlineData(3, 3, "déjà faite", "Seule l'étape en cours")]
    [InlineData(12, 11, "fin", "Toutes les étapes")]
    public void Seule_l_etape_en_cours_se_force_avec_un_motif(int n, int faites, string motif, string? refus)
    {
        var r = ForcageEtape.Refus(n, faites, motif);
        if (refus is null) Assert.Null(r); else Assert.StartsWith(refus, r);
    }

    [Fact]
    public void Une_etape_forcee_est_terminee_sans_ses_validations()
    {
        var e = new EtapeDalle { Numero = Etapes.CommandeUsine };
        Assert.False(e.Terminee);
        var maintenant = DateTime.UtcNow;
        ForcageEtape.Forcer(e, "chef", "  Commande passée hors PROGIX  ", maintenant);
        Assert.True(e.Terminee);
        Assert.False(e.Validee);
        Assert.Equal(("chef", "Commande passée hors PROGIX", maintenant), (e.ForceePar, e.MotifForcage, e.ForceeLe!.Value));
        Assert.Equal(("chef", maintenant), (e.FaitPar, e.FaitLe!.Value));

        // Étape déjà saisie qui attendait ses validations : la saisie d'origine est gardée.
        var saisie = new EtapeDalle { Numero = Etapes.CommandeUsine, FaitPar = "logistique", FaitLe = maintenant.AddDays(-1) };
        ForcageEtape.Forcer(saisie, "chef", "Validation administrative absente", maintenant);
        Assert.Equal("logistique", saisie.FaitPar);
        Assert.True(saisie.Terminee);
    }

    [Fact]
    public void Une_etape_de_zone_se_force_dans_l_ordre_et_avec_un_motif()
    {
        var e1 = new EtapeActivite { Libelle = "Fabrication", Ordre = 1, Actif = true, Nature = NaturesEtape.Fabrication };
        var e2 = new EtapeActivite { Libelle = "Livraison", Ordre = 2, Actif = true, Nature = NaturesEtape.Livraison };
        var prochaine = SuiviActivite.Prochaine([e1, e2], new HashSet<Guid>());
        // La fabrication se force sans lot rattaché.
        Assert.Null(SuiviActivite.RefusForcage(e1, prochaine, "lots saisis hors PROGIX"));
        Assert.StartsWith("Seule l'étape en cours", SuiviActivite.RefusForcage(e2, prochaine, "saut"));
        Assert.StartsWith("Le motif est obligatoire", SuiviActivite.RefusForcage(e1, prochaine, ""));
        Assert.StartsWith("Toutes les étapes", SuiviActivite.RefusForcage(e2, null, "x"));
    }

    [Fact]
    public void Ancrages_par_tendon_un_par_defaut_deux_si_la_dalle_double()
    {
        Assert.Equal(1, new Dalle().AncragesParTendon);
        Assert.Equal(2, new Dalle { DoublerAncrages = true }.AncragesParTendon);
    }

    [Fact]
    public void Plans_de_cablage_d_une_dalle_qui_double_ses_ancrages_deux_par_tendon()
    {
        var plan = new PlanCablage { Nom = "cablage_X.dxf", Orientation = "X" };
        plan.Cables.Add(new CableDxf(1, 4, "X", 10m, 0.5m, 1));
        Assert.Equal(1, ApercuCablage.Composer([plan], null, 0, 0).Lignes[0].Ancrages);
        Assert.Equal(2, ApercuCablage.Composer([plan], null, 0, 0, ancragesParTendon: 2).Lignes[0].Ancrages);
    }

    [Fact]
    public void Import_de_tendons_sans_colonne_ancrages_suit_la_dalle()
    {
        var csv = System.Text.Encoding.UTF8.GetBytes("num;system;orientation;longueur;ancrages\r\n1;S4;x;12,5;\r\n2;S1;y;8;3\r\n");
        var (t, _, _) = ImportTendons.Lire("tendons.csv", csv, ancragesParDefaut: 2);
        // La colonne vide prend 2 ; une valeur saisie reste telle quelle.
        Assert.Equal([2, 3], t.Select(x => x.Ancrages));
    }

    [Fact]
    public void Contenu_des_commandes_par_type_d_ancrage_avec_les_anciennes_lignes_groupees_a_deux_ancrages()
    {
        var commande = new CommandeUsine
        {
            Lignes =
            [
                new LigneCommande { Numero = "01", Torons = 4, Sens = "X", Longueur = 10, AncragesSaisis = 1 },
                new LigneCommande { Numero = "02", Torons = 4, Sens = "Y", Longueur = 12, AncragesSaisis = 1 },
                // Ancienne ligne groupée (avant les tendons un par un) : 2 ancrages par câble, gardés.
                new LigneCommande { Torons = 2, Sens = "X", Prefixe = "X", Nombre = 3, Longueur = 5 },
            ],
        };
        var r = ProjetsLookup.ContenuCommandes([commande])!;
        Assert.Equal(new SystemeCommandeResume(2, 3, 6, 15), r.Single(s => s.Torons == 2));
        Assert.Equal(new SystemeCommandeResume(4, 2, 2, 22), r.Single(s => s.Torons == 4));
        Assert.Null(ProjetsLookup.ContenuCommandes([]));
    }
}
