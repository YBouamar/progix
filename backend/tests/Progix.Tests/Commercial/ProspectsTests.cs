using System.Text;
using ClosedXML.Excel;
using Progix.Modules.Commercial.Application;
using Progix.Modules.Commercial.Domain;
using Microsoft.EntityFrameworkCore;
using Progix.SharedKernel;

namespace Progix.Tests.Commercial;

/// <summary>Prospects et fiches (lot 5) : lecture d'un import, doublons, nature d'un prospect, partenaire créé depuis une fiche, historique du portefeuille.</summary>
public class ProspectsTests
{
    private static readonly (string Code, string Libelle)[] Produits =
        [("post_tension", "Post-tension"), ("hourdis", "Hourdis"), ("poutrelles", "Poutrelles"), ("dab", "DAB"), ("paves", "Pavés")];

    /// <summary>Export de l'application salon : un titre, une ligne vide, puis l'en-tête dans un ordre libre.</summary>
    private static byte[] ClasseurSalon()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Prospects");
        ws.Cell(1, 1).Value = "Salon International du Bâtiment 2026 - prospects du stand";
        string[] entete = ["ID", "Date", "Nom complet", "Société", "Fonction", "Téléphone WhatsApp", "E-mail", "Ville", "Prestations", "Saisi par", "Remarque"];
        for (var c = 0; c < entete.Length; c++) ws.Cell(3, c + 1).Value = entete[c];
        ws.Cell(4, 1).Value = 12; ws.Cell(4, 3).Value = "Karim Alaoui"; ws.Cell(4, 4).Value = "Atlas Immobilier"; ws.Cell(4, 5).Value = "Gérant";
        ws.Cell(4, 6).Value = 661234567; ws.Cell(4, 7).Value = "karim@atlas.ma"; ws.Cell(4, 8).Value = "Casablanca"; ws.Cell(4, 9).Value = "Post tension, hourdis";
        ws.Cell(4, 10).Value = "omar.bennani@becomar.ma"; ws.Cell(4, 11).Value = "Projet R+5";
        ws.Cell(5, 1).Value = 13; ws.Cell(5, 3).Value = "Youssef Tazi"; ws.Cell(5, 8).Value = "Rabat"; ws.Cell(5, 7).Value = "pas-une-adresse";
        ws.Cell(6, 8).Value = "Fès"; // ni société ni contact : ignorée
        using var flux = new MemoryStream();
        wb.SaveAs(flux);
        return flux.ToArray();
    }

    [Fact]
    public void L_import_trouve_l_entete_sous_un_titre_et_reconnait_les_colonnes_du_salon()
    {
        var lecture = ImportProspects.Lire(ClasseurSalon(), "export-salon.xlsx");
        Assert.Equal(2, lecture.Lignes.Count);
        Assert.Contains(ImportProspects.Champs.RaisonSociale, lecture.Colonnes);
        Assert.Contains(ImportProspects.Champs.Telephone, lecture.Colonnes);
        Assert.Contains(ImportProspects.Champs.Commentaire, lecture.Colonnes);

        var a = lecture.Lignes[0];
        Assert.Equal(4, a.Numero);
        Assert.Equal("Atlas Immobilier", a.RaisonSociale);
        Assert.Equal("Karim Alaoui", a.Contact);
        Assert.Equal("661234567", a[ImportProspects.Champs.Telephone]); // nombre sans décimales ni exposant
        Assert.Equal("12", a[ImportProspects.Champs.Reference]);
        Assert.Equal(["post_tension", "hourdis"], ImportProspects.Produits(a[ImportProspects.Champs.Produits], Produits));

        // Particulier : sans société, le nom du contact devient le nom du prospect et il n'y a pas de contact à part.
        var b = lecture.Lignes[1];
        Assert.Equal("Youssef Tazi", b.RaisonSociale);
        Assert.Null(b.Contact);
        Assert.Null(ImportProspects.Email(b[ImportProspects.Champs.Email]));
    }

    [Fact]
    public void Le_csv_accepte_point_virgule_guillemets_et_retours_dans_une_cellule()
    {
        var texte = "﻿Société;Contact;Téléphone;Commentaire\r\n\"Béton \"\"Plus\"\"\";Ali;0600000000;\"ligne 1\nligne 2\"\r\nSans contact;;;\r\n";
        var lecture = ImportProspects.Lire(Encoding.UTF8.GetBytes(texte), "prospects.csv");
        Assert.Equal(2, lecture.Lignes.Count);
        Assert.Equal("Béton \"Plus\"", lecture.Lignes[0].RaisonSociale);
        Assert.Equal("ligne 1\nligne 2", lecture.Lignes[0][ImportProspects.Champs.Commentaire]);
        Assert.Equal("Sans contact", lecture.Lignes[1].RaisonSociale);

        var virgules = ImportProspects.Lire(Encoding.UTF8.GetBytes("Entreprise,GSM,Ville\nAlpha,0611,Fès\n"), "a.csv");
        Assert.Equal("Fès", virgules.Lignes[0][ImportProspects.Champs.Ville]);

        // CSV enregistré par Excel en Windows-1252 : lu sans caractère cassé.
        var latin = Encoding.Latin1.GetBytes("Société;Ville\nCrème;Fès\n");
        Assert.Equal("Crème", ImportProspects.Lire(latin, "b.csv").Lignes[0].RaisonSociale);
    }

    [Fact]
    public void Un_fichier_sans_entete_reconnue_ou_d_un_autre_format_est_refuse_avec_un_message()
    {
        var e = Assert.Throws<ImportProspects.ErreurImport>(() => ImportProspects.Lire(Encoding.UTF8.GetBytes("a;b;c\n1;2;3\n"), "x.csv"));
        Assert.Contains("en-tête", e.Message);
        Assert.Throws<ImportProspects.ErreurImport>(() => ImportProspects.Lire([1, 2, 3], "x.pdf"));
        Assert.Throws<ImportProspects.ErreurImport>(() => ImportProspects.Lire([1, 2, 3], "x.xlsx"));
    }

    [Fact]
    public void Les_doublons_d_import_comptent_les_fiches_existantes_et_les_lignes_deja_lues()
    {
        var lignes = new[] { "ATLAS immobilier", "Atlas-Immobilier", "Béton Sud", "Beton sud", "  " }
            .Select((n, i) => new ImportProspects.LigneLue(i + 2, new Dictionary<string, string> { [ImportProspects.Champs.RaisonSociale] = n })).ToList();
        var constats = ImportProspects.Constater(lignes, new HashSet<string> { Fiches.Cle("Béton Sud") });
        Assert.Equal(
            [ImportProspects.Constat.ACreer, ImportProspects.Constat.EnDoubleDansLeFichier, ImportProspects.Constat.DejaFiche, ImportProspects.Constat.DejaFiche, ImportProspects.Constat.SansNom],
            constats);
    }

    [Fact]
    public void Le_commercial_d_une_ligne_se_reconnait_par_son_nom_dans_les_deux_ordres_ou_par_son_adresse()
    {
        var equipe = new[] { new UtilisateurFiche(Guid.NewGuid(), "Omar Bennani", "technico_commercial"), new UtilisateurFiche(Guid.NewGuid(), "Salma Rami", "technico_commercial") };
        Assert.Same(equipe[0], ImportProspects.Commercial("omar.bennani@becomar.ma", equipe, c => c.Nom));
        Assert.Same(equipe[0], ImportProspects.Commercial("BENNANI Omar", equipe, c => c.Nom));
        Assert.Same(equipe[1], ImportProspects.Commercial("Salma  Rami", equipe, c => c.Nom));
        Assert.Null(ImportProspects.Commercial("Karim", equipe, c => c.Nom));
        Assert.Null(ImportProspects.Commercial(null, equipe, c => c.Nom));
    }

    [Fact]
    public void La_trame_se_relit_par_l_import()
    {
        var lecture = ImportProspects.Lire(ImportProspects.Trame(["Salon"]), "trame.xlsx");
        Assert.Equal(ImportProspects.Libelles.Length, lecture.Colonnes.Count);
        Assert.Equal(2, lecture.Lignes.Count);
        Assert.Equal("Youssef Bennani", lecture.Lignes[1].RaisonSociale);
    }

    [Theory]
    [InlineData("001234567000089", null, null, "morale")]
    [InlineData(null, "12345", "AB123", "morale")]
    [InlineData(null, null, "AB123456", "physique")]
    [InlineData(null, " ", "", "autre")]
    public void La_nature_d_un_prospect_vient_de_ses_identifiants(string? ice, string? rc, string? cin, string attendue) =>
        Assert.Equal(attendue, Rattachement.NatureDe(ice, rc, cin));

    [Fact]
    public void Le_partenaire_cree_depuis_une_fiche_reprend_identite_contact_et_coordonnees()
    {
        var morale = new FicheCommerciale
        {
            RaisonSociale = "Atlas Immobilier", Ice = "001234567000089", Rc = "1234", ContactNom = "Karim Alaoui", ContactFonction = "Gérant",
            Telephone = "0661234567", Email = "karim@atlas.ma", Ville = "Casablanca", Cin = "AB1",
        };
        var p = Rattachement.VersPartenaire(morale, Rattachement.TypeParDefaut);
        Assert.Equal(("client_final", "morale", "Atlas Immobilier", "0661234567"), (p.Type, p.Nature, p.Nom, p.Telephone));
        var contact = Assert.Single(p.Contacts);
        Assert.Equal(("Karim Alaoui", "Gérant", "karim@atlas.ma"), (contact.Nom, contact.Fonction, contact.Email));

        // Personne physique : « prénom nom » transmis tel quel (le lot 1 le découpe), pas de contact distinct.
        var physique = new FicheCommerciale { RaisonSociale = "Youssef Tazi", Cin = "AB123456", ContactNom = "Youssef Tazi", Telephone = "0662" };
        var pp = Rattachement.VersPartenaire(physique, "client_final");
        Assert.Equal(("physique", "Youssef Tazi", "AB123456"), (pp.Nature, pp.Nom, pp.Cin));
        Assert.Empty(pp.Contacts);

        // Un contact au même nom que la société n'est pas répété.
        Assert.Empty(Rattachement.VersPartenaire(new FicheCommerciale { RaisonSociale = "Sud Béton", ContactNom = "SUD BETON" }, "client_final").Contacts);
    }

    [Fact]
    public void Apres_le_rattachement_contact_et_identite_du_prospect_sont_vides()
    {
        var f = new FicheCommerciale
        {
            RaisonSociale = "Atlas", ContactNom = "K", ContactFonction = "G", Telephone = "06", Email = "a@b.c", Ice = "1", Rc = "2", IdentifiantFiscal = "3", Patente = "4", Cin = "5",
            Ville = "Fès", FormeJuridique = "SARL", Capital = 100000,
        };
        Rattachement.Vider(f);
        Assert.All(new[] { f.ContactNom, f.ContactFonction, f.Telephone, f.Email, f.Ice, f.Rc, f.IdentifiantFiscal, f.Patente, f.Cin }, Assert.Null);
        // L'identité complémentaire, absente de la fiche partenaire, reste sur la fiche commerciale.
        Assert.Equal(("Fès", "SARL", 100000m), (f.Ville, f.FormeJuridique, f.Capital!.Value));
    }

    [Fact]
    public void Le_passage_client_est_trace_une_seule_fois()
    {
        var f = new FicheCommerciale { Statut = StatutsTiers.Prospect };
        var le = new DateTime(2026, 3, 4, 0, 0, 0, DateTimeKind.Utc);
        using var db = BaseMemoire();
        Assert.True(Rattachement.PasserClient(db, f, le, "première facture du 04/03/2026"));
        Assert.Equal((StatutsTiers.Client, le), (f.Statut, f.DevenuClientLe!.Value));
        Assert.False(Rattachement.PasserClient(db, f, le.AddDays(3), "autre"));
        Assert.Equal(le, f.DevenuClientLe);
        Assert.Single(db.Activites.Local);
    }

    private static Progix.Modules.Commercial.Infrastructure.CommercialDbContext BaseMemoire() =>
        new(new DbContextOptionsBuilder<Progix.Modules.Commercial.Infrastructure.CommercialDbContext>()
            .UseNpgsql("Host=localhost;Database=inutilisee").Options);

    [Fact]
    public void L_historique_du_portefeuille_ferme_le_titulaire_precedent_la_veille()
    {
        var fiche = Guid.NewGuid();
        var omar = Guid.NewGuid();
        var salma = Guid.NewGuid();
        var lignes = new List<HistoriquePortefeuille>();

        var (ajouts, suppressions) = Portefeuille.Historiser(lignes, fiche, Entites.Bbr, omar, "Omar", new DateOnly(2026, 1, 10));
        Assert.Empty(suppressions);
        lignes.AddRange(ajouts);
        Assert.Equal(new DateOnly(2026, 1, 10), Assert.Single(lignes).Du);

        // Même titulaire : rien ne change.
        Assert.Equal((0, 0), Portefeuille.Historiser(lignes, fiche, Entites.Bbr, omar, "Omar", new DateOnly(2026, 2, 1)) is var r ? (r.Ajouts.Count, r.Suppressions.Count) : default);

        (ajouts, _) = Portefeuille.Historiser(lignes, fiche, Entites.Bbr, salma, "Salma", new DateOnly(2026, 3, 1));
        lignes.AddRange(ajouts);
        Assert.Equal(new DateOnly(2026, 2, 28), lignes[0].Au);
        Assert.Equal(omar, Portefeuille.TitulaireA(lignes, new DateOnly(2026, 2, 28))!.CommercialId);
        Assert.Equal(salma, Portefeuille.TitulaireA(lignes, new DateOnly(2026, 3, 1))!.CommercialId);
        Assert.Null(Portefeuille.TitulaireA(lignes, new DateOnly(2026, 1, 9)));

        // Changement le jour même de l'ouverture : la ligne d'un jour sans effet est retirée, pas fermée avant son début.
        (ajouts, suppressions) = Portefeuille.Historiser(lignes, fiche, Entites.Bbr, omar, "Omar", new DateOnly(2026, 3, 1));
        Assert.Equal(salma, Assert.Single(suppressions).CommercialId);
        Assert.Equal(omar, Assert.Single(ajouts).CommercialId);

        // Désaffectation : la ligne ouverte est close, aucune autre n'est ouverte.
        var ouverte = new HistoriquePortefeuille { FicheId = fiche, Entite = Entites.Bbr, CommercialId = omar, CommercialNom = "Omar", Du = new DateOnly(2026, 3, 1) };
        (ajouts, suppressions) = Portefeuille.Historiser([ouverte], fiche, Entites.Bbr, null, null, new DateOnly(2026, 4, 1));
        Assert.Empty(ajouts);
        Assert.Empty(suppressions);
        Assert.Equal(new DateOnly(2026, 3, 31), ouverte.Au);
        Assert.Equal((0, 0), Portefeuille.Historiser([], fiche, Entites.Bbr, null, null, new DateOnly(2026, 4, 1)) is var v ? (v.Ajouts.Count, v.Suppressions.Count) : default);
    }
}
