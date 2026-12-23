using System.Buffers.Binary;
using System.Text;
using Progix.Modules.Partenaires.Application;
using Progix.Modules.Partenaires.Domain;
using static Progix.Tests.Partenaires.DocumentsFabriques;

namespace Progix.Tests.Partenaires;

/// <summary>Import Word d'un client (décidé le 2026-12-23) : les deux documents de l'entreprise, et les fichiers à refuser.</summary>
public class LecteurFicheWordTests
{
    private static DocumentLu Lu(byte[] d) => LecteurFicheWord.Lire(d) ?? throw new Xunit.Sdk.XunitException("Document non reconnu.");

    [Fact]
    public void Fiche_vierge_reconnue_sans_rien_inventer()
    {
        var d = Lu(Fiche([["", "", "", ""], ["", "", "     ", ""]]));
        Assert.Equal((LecteurFicheWord.Fiche, null), (d.Document, d.Projet));
        Assert.Equal(new ClientLu(Natures.Morale), d.Client);
        Assert.Empty(d.Partenaires);
        Assert.Equal(2, d.Signalements.Count);
    }

    [Fact]
    public void Fiche_remplie_sur_plusieurs_lignes()
    {
        var d = Lu(Fiche(
            [["Immobilière|Modèle", "12, rue des Essais", "123 456", "0012 3456 7000"], ["SARL", "Aïn Sebaâ|Casablanca", "", "089"]],
            [
                ["", "Adresse", "Tel", "Email"],
                ["|Bureau d’études techniques|STRUCTINVENT SARL", "3, avenue Fictive", "05 22 00 00 01", "contact@structinvent.example"],
                ["|Bureau de contrôle|", "CONTROLINVENT|7 bd Modèle", "+212 600-000-002", ""],
                ["||Architecte|", "Atelier Lina", "", ""],
                ["|Laboratoire|", "", "LABOFICTIF Tél : 0600000003 / 0600000004", ""],
            ], "CONSTRUCTION DE la résidence Modèle"));
        Assert.Equal(new ClientLu(Natures.Morale, "Immobilière Modèle SARL", "001234567000089", "123 456", Adresse: "12, rue des Essais Aïn Sebaâ Casablanca"), d.Client);
        Assert.Equal("CONSTRUCTION DE la résidence Modèle", d.Projet);
        Assert.Empty(d.Signalements);
        Assert.Equal(
        [
            (TypesPartenaire.Bet, "STRUCTINVENT SARL", "3, avenue Fictive", "05 22 00 00 01", "contact@structinvent.example"),
            (TypesPartenaire.Bct, "CONTROLINVENT", "7 bd Modèle", "+212 600-000-002", null),
            (TypesPartenaire.Architecte, "Atelier Lina", null, null, null),
            (TypesPartenaire.Laboratoire, "LABOFICTIF", null, "0600000003", null),
        ], d.Partenaires.Select(p => (p.Type, p.Nom, p.Adresse, p.Telephone, p.Email)));
        // Une valeur lue ailleurs qu'à sa place se signale, le second numéro aussi.
        Assert.Empty(d.Partenaires[0].Signalements);
        Assert.All(d.Partenaires.Skip(1), p => Assert.NotEmpty(p.Signalements));
        Assert.Contains(d.Partenaires[3].Signalements, s => s.Contains("0600000004"));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("00123456700008A")]
    [InlineData("٠٠١٢٣٤٥٦٧٠٠٠٠٨٩")]
    public void Ice_illisible_reste_vide_et_se_signale(string ice)
    {
        var d = Lu(Fiche([["Société Modèle", "", "", ice]]));
        Assert.Null(d.Client.Ice);
        Assert.Contains(d.Signalements, s => s.StartsWith("ICE illisible"));
    }

    [Fact]
    public void Une_adresse_sans_nom_ne_devient_pas_un_nom()
    {
        var d = Lu(Fiche([["Société Modèle", "", "", ""]], [["", "Adresse", "Tel", "Email"], ["Architecte", "5 rue Fictive", "", ""]]));
        Assert.Equal((null, "5 rue Fictive"), (d.Partenaires[0].Nom, d.Partenaires[0].Adresse));
        Assert.Contains("Nom non trouvé dans le document.", d.Partenaires[0].Signalements);
    }

    [Fact]
    public void Contrat_d_une_personne_physique()
    {
        var d = Lu(Contrat());
        Assert.Equal(LecteurFicheWord.Contrat, d.Document);
        Assert.Equal(new ClientLu(Natures.Physique, Civilite: "M.", NomFamille: "TESTAOUI-EXEMPLE", Prenom: "SAMIR", Cin: "ZZ123456", Nationalite: "Marocaine",
            DateNaissance: new DateOnly(1980, 3, 5), LieuNaissance: "LYON FRANCE", Adresse: "RES IMAGINAIRE IMM 9 APPT Z99 CASA"), d.Client);
        Assert.Contains(d.Signalements, s => s.Contains("l'ordre est à vérifier"));
        Assert.Equal("CONSTRUCTION D’UNE VILLA-VILLA MODELE A BOUSKOURA", d.Projet);
        Assert.Equal(
        [
            (TypesPartenaire.Bet, "STRUCTINVENT", "06-00-00-00-01"), (TypesPartenaire.Bct, "CONTROLINVENT", null),
            (TypesPartenaire.Architecte, "LINA MODELE( ATELIER FICTIF)", "06-00-00-00-02"), (TypesPartenaire.Laboratoire, "LABOFICTIF", "06-00-00-00-03"),
        ], d.Partenaires.Select(p => (p.Type, p.Nom, p.Telephone)));
    }

    [Theory]
    [InlineData("Mme LINA EL MODELE de nationalité française, née le 5/3/1980 à FES, demeurant à 1 rue X, titulaire de la CIN N° : Z 12345", "Mme", "LINA", "EL MODELE", "française", "FES", "Z12345")]
    [InlineData("Mlle Lina Modèle, de nationalité Marocaine née le 05.03.1980 à Fès demeurant au 1 rue X et titulaire de C.I.N. zz12345", "Mme", "Lina", "Modèle", "Marocaine", "Fès", "ZZ12345")]
    [InlineData("M. Omar Modèle DE NATIONALITE MAROCAINE NE LE 05 - 03 - 1980 A RABAT DEMEURANT A 1 rue X TITULAIRE DE CNIE N°ZZ12345", "M.", "Omar", "Modèle", "MAROCAINE", "RABAT", "ZZ12345")]
    public void Ecritures_admises_de_l_identite(string phrase, string civilite, string prenom, string nom, string nationalite, string lieu, string cin)
    {
        var c = Lu(Contrat(phrase)).Client;
        Assert.Equal((civilite, prenom, nom, nationalite, lieu, cin), (c.Civilite, c.Prenom, c.NomFamille, c.Nationalite, c.LieuNaissance, c.Cin));
        Assert.Equal((new DateOnly(1980, 3, 5), "1 rue X"), (c.DateNaissance, c.Adresse));
    }

    [Fact]
    public void Champ_illisible_du_contrat_reste_vide_et_se_signale()
    {
        var d = Lu(Contrat("Mr SAMIR TESTAOUI de nationalité Marocaine, né le 45-13-1980, demeurant à 1 rue X"));
        Assert.Equal((null, null, null), (d.Client.DateNaissance, d.Client.LieuNaissance, d.Client.Cin));
        Assert.Contains(d.Signalements, s => s.StartsWith("Date de naissance illisible"));
        Assert.Contains(d.Signalements, s => s.StartsWith("CIN"));
        Assert.Contains(d.Signalements, s => s.StartsWith("Lieu de naissance"));
    }

    [Fact]
    public void Le_fournisseur_n_est_jamais_le_client()
    {
        // La société du groupe est représentée par une personne décrite comme un client.
        var represente = Fournisseur + " représentée par Mr OMAR GERANT de nationalité Marocaine, né le 01-01-1970, à RABAT demeurant à 2 rue Y titulaire de CIN°AA111111.";
        Assert.Equal("ZZ123456", Lu(Contrat(fournisseur: represente)).Client.Cin);
        // Client personne morale : ce modèle n'est pas pris en charge, rien n'est repris du fournisseur.
        Assert.Null(LecteurFicheWord.Lire(Contrat("La société CLIENTE SARL, RC : 1 ICE : 001234567000089.", represente)));
    }

    [Fact]
    public void Document_quelconque_non_reconnu()
    {
        Assert.Null(LecteurFicheWord.Lire(Docx(P("Compte rendu de réunion") + T(["Adresse", "Tel"], ["x", "y"]))));
        Assert.Null(LecteurFicheWord.Lire(Docx("")));
    }

    private static string Refus(byte[] d) => Assert.Throws<DocumentWordException>(() => LecteurFicheWord.Lire(d)).Message;

    [Fact]
    public void Faux_documents_refuses_avec_un_message()
    {
        Assert.Contains("vide", Refus([]));
        Assert.Contains("5 Mo", Refus(new byte[TexteWord.TailleMax + 1]));
        Assert.Contains(".doc", Refus([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]));
        Assert.Contains("n'a pas pu être lu", Refus(Encoding.UTF8.GetBytes("%PDF-1.7 renommé en .docx")));
        Assert.Contains("n'a pas pu être lu", Refus(Zip(("xl/workbook.xml", "<x/>"u8.ToArray()))));
        Assert.Contains("n'a pas pu être lu", Refus(Zip(("word/document.xml", "<pas du xml"u8.ToArray()))));
        var tronque = Contrat();
        Assert.Contains("n'a pas pu être lu", Refus(tronque[..(tronque.Length / 2)]));
    }

    [Fact]
    public void Archive_piegee_refusee()
    {
        // Bombe déclarée, puis bombe qui ment sur sa taille : la lecture bornée l'arrête.
        var bombe = Zip(("word/document.xml", new byte[120 * 1024 * 1024]));
        Assert.True(bombe.Length < TexteWord.TailleMax);
        Assert.Contains("trop volumineux", Refus(bombe));
        var menteuse = (byte[])bombe.Clone();
        for (var i = 0; i < menteuse.Length - 30; i++)
        {
            var signature = BinaryPrimitives.ReadUInt32LittleEndian(menteuse.AsSpan(i));
            if (signature == 0x02014b50) BinaryPrimitives.WriteInt32LittleEndian(menteuse.AsSpan(i + 24), 1000);
            if (signature == 0x04034b50) BinaryPrimitives.WriteInt32LittleEndian(menteuse.AsSpan(i + 22), 1000);
        }
        Assert.Throws<DocumentWordException>(() => LecteurFicheWord.Lire(menteuse));
        Assert.Contains("trop d'éléments", Refus(Zip([.. Enumerable.Range(0, 501).Select(i => ($"a{i}", Array.Empty<byte>()))])));
        // Imbrication extrême : refus, et non débordement de la pile (qui arrêterait le serveur).
        Assert.Contains("imbriquée", Refus(Docx(string.Concat(Enumerable.Repeat("<w:sdt>", 50000)) + string.Concat(Enumerable.Repeat("</w:sdt>", 50000)))));
    }

    [Fact]
    public void Aucune_entite_xml_ni_macro_ni_lien()
    {
        var secret = Path.GetTempFileName();
        File.WriteAllText(secret, "SECRET");
        try
        {
            foreach (var dtd in new[] { $"<!DOCTYPE d [<!ENTITY x SYSTEM \"file://{secret}\">]>", "<!DOCTYPE d [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY x \"&a;&a;&a;\">]>" })
                Assert.Contains("n'a pas pu être lu", Refus(Docx("<w:p><w:r><w:t>&x;</w:t></w:r></w:p>", prologue: dtd)));
        }
        finally { File.Delete(secret); }
        // Macros et relations externes : jamais ouvertes, le texte se lit quand même.
        var piege = Docx(T(["Raison Sociale", "Adresse", "N° RC", "N° ICE"], ["Modèle", "", "", ""]), autres:
            [("word/vbaProject.bin", [1, 2, 3]), ("word/_rels/document.xml.rels", "<!DOCTYPE d [<!ENTITY x SYSTEM \"http://127.0.0.1:1/\">]><r>&x;</r>"u8.ToArray())]);
        Assert.Equal("Modèle", Lu(piege).Client.RaisonSociale);
    }

    [Fact]
    public void Partie_principale_nommee_autrement()
    {
        var d = Docx(T(["Raison Sociale", "N° ICE"], ["Modèle", "001234567000089"]), "word/document2.xml", autres:
            ("_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document2.xml\"/></Relationships>"u8.ToArray()));
        Assert.Equal("001234567000089", Lu(d).Client.Ice);
    }

    [Fact]
    public void Texte_hostile_lu_en_temps_borne()
    {
        var montre = System.Diagnostics.Stopwatch.StartNew();
        LecteurFicheWord.Lire(Contrat("Mr " + string.Concat(Enumerable.Repeat("a de nationalite ne le ", 60000))));
        LecteurFicheWord.Lire(Fiche([[new string(' ', 300000) + "x", new string('0', 300000), "", new string('1', 300000)]], [["", "Adresse", "Tel", "Email"], ["Architecte", "", string.Concat(Enumerable.Repeat("0 ", 300000)), new string('a', 300000) + "@"]]));
        Assert.True(montre.Elapsed < TimeSpan.FromSeconds(20), $"{montre.Elapsed}");
    }
}
