using System.IO.Compression;
using Progix.Modules.Facturation.Domain;
using Progix.Modules.Facturation.Endpoints;
using Progix.Modules.Facturation.Pdf;
using Progix.SharedKernel;
using Xunit;

namespace Progix.Tests.Facturation;

/// <summary>
/// Charte des PDF émis (maquette du 2026-12-14) : chaque type de document se génère sans erreur pour chaque société, dans sa couleur.
/// Avec la variable PROGIX_APERCUS_PDF (dossier), les exemplaires y sont écrits pour être relus.
/// </summary>
public class ChartePdfTests
{
    private const string Lien = "https://progix.test/verification/abc123def456";
    private static readonly DateTime Signe = new(2026, 12, 13, 18, 37, 0, DateTimeKind.Utc);

    private static ParametresEntite Societe(string code)
    {
        var e = ParametresEntite.Defauts().First(x => x.Code == code);
        // Africa PT avec un logo déposé, BECOMAR sans : les deux en-têtes sont couverts.
        if (code == Entites.Apt) { e.Logo = Logo(ThemesEntite.Pour(e.Theme, e.Code).Fonce); e.RaisonSociale = "AFRICA PT / MK4"; }
        return e;
    }

    public static TheoryData<string> Societes => [Entites.Apt, Entites.Bbr];

    [Theory]
    [MemberData(nameof(Societes))]
    public void Chaque_type_de_document_se_genere_pour_chaque_societe(string code)
    {
        var e = Societe(code);
        var dossier = Environment.GetEnvironmentVariable("PROGIX_APERCUS_PDF");
        foreach (var (nom, pdf) in Exemplaires(e))
        {
            Assert.True(pdf.Length > 2000, nom);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            if (!string.IsNullOrEmpty(dossier))
            {
                Directory.CreateDirectory(dossier);
                File.WriteAllBytes(Path.Combine(dossier, $"{code.ToLowerInvariant()}-{nom}.pdf"), pdf);
            }
        }
    }

    [Fact]
    public void La_charte_prend_la_couleur_choisie_par_la_societe()
    {
        var e = Societe(Entites.Bbr);
        Assert.Equal("graphite", Charte.Theme(e).Code);
        e.Theme = "cuivre";
        Assert.Equal("cuivre", Charte.Theme(e).Code);
        e.Theme = "inconnu";
        Assert.Equal("graphite", Charte.Theme(e).Code);
    }

    private static IEnumerable<(string, byte[])> Exemplaires(ParametresEntite e)
    {
        var pre = e.Code;
        var projet = new ProjetResume(Guid.NewGuid(), $"{pre}-2026-00015", "Résidence Les Jardins, immeuble R+6 avec deux sous-sols", e.Code, Guid.NewGuid(), "immeuble", false, [], Ville: "Casablanca");
        var client = new PartenaireLegal(Guid.NewGuid(), "SOCIÉTÉ IMMOBILIÈRE DU LITTORAL SARL", "morale", "ICE 009999999000077 · RC 123456 · IF 4455667 · Patente 778899", "12, rue de la Liberté, quartier des Hôpitaux, Casablanca", false, []);

        var facture = new Facture
        {
            Numero = "FAC-00015-2026", Entite = e.Code, ProjetCode = projet.Code, ProjetLibelle = projet.Libelle, ClientNom = client.Nom, ClientAdresse = client.Adresse, ClientIdentifiants = client.Identifiants,
            DateFacture = new DateOnly(2026, 12, 13), Echeance = new DateOnly(2027, 1, 12), ModeReglement = ModesPaiement.Virement, Origine = "BL-00017-2026, BL-00018-2026",
            TotalHT = 178_600m, NetHT = 178_600m, TauxTva = 20, Tva = 35_720m, TotalTTC = 214_320m, SignePar = "Responsable administratif", SigneLe = Signe,
        };
        for (var i = 1; i <= 6; i++)
            facture.Lignes.Add(new LigneFacture { Ordre = i, Libelle = $"{pre}-2026-00015-0{i}A · Plancher haut {(i == 1 ? "rez-de-chaussée" : $"étage {i - 1}")}", DalleId = Guid.NewGuid(), Surface = 100m + i * 7.5m, PrixM2 = 940m, MontantHT = (100m + i * 7.5m) * 940m });
        yield return ("facture", DocumentsPdf.Facture(facture, e, [new DateOnly(2026, 12, 10)], Lien));

        // Facture émise sans numéro (BECOMAR, 2026-12-17), avec un réajustement de surface, puis la même après l'attribution du numéro.
        var sansNumero = new Facture
        {
            Numero = "SN-00004-2026", ReferenceInterne = "SN-00004-2026", SansNumero = true, Entite = e.Code, ProjetCode = projet.Code, ProjetLibelle = projet.Libelle, ClientNom = client.Nom,
            ClientAdresse = client.Adresse, ClientIdentifiants = client.Identifiants, DateFacture = new DateOnly(2026, 12, 17), Echeance = new DateOnly(2027, 1, 16), ModeReglement = ModesPaiement.Virement,
            Origine = "BL-00019-2026", SignePar = "Responsable administratif", SigneLe = Signe, TauxTva = 20,
        };
        sansNumero.Lignes.Add(new LigneFacture { Ordre = 1, Libelle = $"{pre}-2026-00015-07A · Plancher haut étage 6", DalleId = Guid.NewGuid(), Surface = 182.5m, SurfaceOrigine = 180m, PrixM2 = 940m, MontantHT = 171_550m });
        sansNumero.Lignes.Add(new LigneFacture { Ordre = 2, Libelle = $"{pre}-2026-00015-08A · Terrasse", DalleId = Guid.NewGuid(), Surface = 135m, PrixM2 = 940m, MontantHT = 126_900m });
        sansNumero.Reajustements.Add(new ReajustementSurface { Reference = $"{pre}-2026-00015-07A", SurfaceOrigine = 180m, SurfaceReajustee = 182.5m, Type = TypesReajustement.DemandeClient, Motif = "Débord de balcon ajouté à la demande du client" });
        sansNumero.TotalHT = sansNumero.NetHT = 298_450m; sansNumero.Tva = 59_690m; sansNumero.TotalTTC = 358_140m;
        yield return ("facture-sans-numero", DocumentsPdf.Facture(sansNumero, e, [new DateOnly(2026, 12, 15)], Lien));
        // Avoir sans numéro (numérotation manuelle) : imprimé sans information juridique, puis complet une fois l'avoir et sa facture numérotés à la main.
        var avoirSn = new Avoir
        {
            Numero = "SN-AV-00002-2026", ReferenceInterne = "SN-AV-00002-2026", SansNumero = true, Entite = e.Code, DateAvoir = new DateOnly(2026, 12, 18), Motif = "Remise commerciale",
            MontantHT = 1_000m, TauxTva = 20, Tva = 200m, TotalTTC = 1_200m, SignePar = "Directeur", SigneLe = Signe,
        };
        yield return ("avoir-sans-numero", DocumentsPdf.Avoir(avoirSn, sansNumero, e, Lien));
        sansNumero.SansNumero = false; sansNumero.Numero = "F2026/0147";
        yield return ("facture-numerotee", DocumentsPdf.Facture(sansNumero, e, [new DateOnly(2026, 12, 15)], Lien));
        avoirSn.SansNumero = false; avoirSn.Numero = "AV2026/0012";
        yield return ("avoir-numerote", DocumentsPdf.Avoir(avoirSn, sansNumero, e, Lien));

        var acompte = new Facture
        {
            Numero = "FAC-00016-2026", Entite = e.Code, Type = TypesFacture.Acompte, ProjetCode = projet.Code, ProjetLibelle = projet.Libelle, ClientNom = client.Nom, ClientAdresse = client.Adresse,
            ClientIdentifiants = client.Identifiants, DateFacture = new DateOnly(2026, 12, 13), Echeance = new DateOnly(2026, 12, 28), ModeReglement = ModesPaiement.Cheque, AncienNumero = "F-2026-0042",
            TotalHT = 50_000m, NetHT = 50_000m, TauxTva = 0, Tva = 0, TotalTTC = 50_000m, SignePar = "Directeur", SigneLe = Signe,
            Lignes = [new LigneFacture { Ordre = 1, Libelle = "Acompte de 30 % à la commande, devis DEV-00013-2026", MontantHT = 50_000m }],
        };
        yield return ("facture-acompte", DocumentsPdf.Facture(acompte, e, [], Lien));

        var avoir = new Avoir { Numero = "AV-00003-2026", Entite = e.Code, DateAvoir = new DateOnly(2026, 12, 14), Motif = "Erreur de surface sur la dalle 02A", MontantHT = 6_580m, TauxTva = 20, Tva = 1_316m, TotalTTC = 7_896m, SignePar = "Directeur", SigneLe = Signe, Annule = true, MotifAnnulation = "Avoir saisi en double" };
        yield return ("avoir", DocumentsPdf.Avoir(avoir, facture, e, Lien));

        var lignesDevis = Enumerable.Range(1, 5).Select(i => new DevisDocumentLigne($"{pre}-2026-00013-0{i}A", i == 1 ? "Rez-de-chaussée" : $"Étage {i - 1}", 180m, 3.6m, 7.5m, 315m, 56_700m, EtageCommun: i != 5)).ToList();
        var devis = new DevisDocument(Guid.NewGuid(), "DEV-00013-2026", 1, e.Code, projet.Id, "valide", "Validé", new DateOnly(2026, 12, 13), new DateOnly(2027, 2, 11), "Karim Benali", lignesDevis,
            900m, 283_500m, 10m, 9_000m, 274_500m, false, 54_900m, 329_400m, [new("À la commande", 30m), new("À la livraison des plans", 40m), new("À la mise en tension", 30m)],
            "Prix établis sur les plans de principe joints au dossier de l'offre.\nToute modification des plans donne lieu à une nouvelle version du devis.", "Chef de projet", Signe, "jeton");
        yield return ("devis", DocumentsPdf.Devis(devis, projet, client, e, Lien));
        yield return ("devis-brouillon", DocumentsPdf.Devis(devis with { Etat = "brouillon", Echeances = [] }, projet, client, e, "", DocumentsPdf.PartieDevis.DevisSeul));

        // Bon de livraison : la surface d'exécution (commandes usine) est affichée, pas la surface facturable de la dalle.
        var bl = new BonLivraison { Numero = "BL-00017-2026", Entite = e.Code, DateLivraison = new DateOnly(2026, 12, 10), Surface = 315m, SurfaceExecution = 318.4m, SignePar = "Chef de chantier", SigneLe = Signe };
        bl.Lignes.Add(new LigneLivraison { Ordre = 1, Reference = $"{pre}-2026-00015-01A", Emplacement = "Plancher haut rez-de-chaussée", Surface = 180m, SurfaceExecution = 183.4m });
        bl.Lignes.Add(new LigneLivraison { Ordre = 2, Reference = $"{pre}-2026-00015-02A", Emplacement = "Plancher haut étage 1", Surface = 135m, SurfaceExecution = 135m });
        yield return ("livraison", DocumentsPdf.Livraison(bl, projet, client, e, Lien));
        bl.Intervention = true; bl.Numero = "BI-00004-2026";
        yield return ("intervention", DocumentsPdf.Livraison(bl, projet with { Activite = "renforcement", ActiviteLibelle = "Renforcement par fibres de carbone" }, client, e, Lien));

        var recu = new Encaissement
        {
            NumeroRecu = "REC-00021-2026", Entite = e.Code, ProjetCode = projet.Code, ProjetLibelle = projet.Libelle, ClientNom = client.Nom, ClientAdresse = client.Adresse, ClientIdentifiants = client.Identifiants,
            DatePaiement = new DateOnly(2026, 12, 12), Mode = ModesPaiement.Effet, Montant = 120_000m, Reference = "LCN 0045871", Banque = "Banque de test", EcheanceEffet = new DateOnly(2027, 1, 30), SaisiPar = "Comptable", SigneLe = Signe,
            Dalles = [new PaiementDalle { Reference = $"{pre}-2026-00015-01A", Montant = 80_000m }, new PaiementDalle { Reference = $"{pre}-2026-00015-02A", Montant = 40_000m }],
        };
        yield return ("recu", DocumentsPdf.Recu(recu, null, e, Lien));
        var remb = new Encaissement { NumeroRecu = "REC-00022-2026", Entite = e.Code, ProjetCode = projet.Code, ProjetLibelle = projet.Libelle, ClientNom = client.Nom, DatePaiement = new DateOnly(2026, 12, 14), Mode = ModesPaiement.Virement, Montant = 2_500m, Remboursement = true, SaisiPar = "Comptable", SigneLe = Signe };
        yield return ("remboursement", DocumentsPdf.Recu(remb, facture, e, Lien));

        foreach (var type in new[] { "devis", "commande", "bl", "facture", "avoir" })
        {
            var vente = new DocumentVentePdf(type, $"{(type == "bl" ? "BL" : type == "avoir" ? "AV" : type == "devis" ? "DEV" : type == "commande" ? "CMD" : "FAC")}-00031-2026", e.Code, new DateOnly(2026, 12, 13), new DateOnly(2027, 1, 12), client.Nom, client.Adresse, client.Identifiants,
                null, type switch { "avoir" => "FAC-00030-2026", "commande" => "DEV-00030-2026", _ => "CMD-00009-2026" }, 20m,
                [new LigneVentePdf("POU-12", "Poutrelle précontrainte 12 cm", "ml", 120.5m, 38.9m, 4_687.45m), new LigneVentePdf("HOU-16", "Hourdis béton 16 cm", "u", 850m, 6.2m, 5_270m), new LigneVentePdf("TRS-01", "Transport sur chantier, Casablanca", "forfait", 1m, 1_200m, 1_200m)],
                11_157.45m, 2_231.49m, 13_388.94m, type == "avoir" ? "Retour de 50 hourdis cassés" : null, false, null, "Directeur commercial", Signe);
            yield return ($"vente-{type}", DocumentsPdf.VenteDirecte(vente, e, Lien));
        }

        var identite = new PartenaireIdentite(client.Id, client.Nom, "morale", "12, rue de la Liberté", "Casablanca", "05 22 11 22 33", "123456", "009999999000077", null, null, null, null, null);
        var bet = new PartenaireIdentite(Guid.NewGuid(), "BET Structures Atlas", "morale", null, null, "05 22 44 55 66", null, null, null, null, null, null, null);
        var contrat = new Contrat { Numero = "CTR-00008-2026", Entite = e.Code, DevisNumero = devis.Numero, DateContrat = new DateOnly(2026, 12, 14), SignePar = "Directeur", SigneLe = Signe };
        yield return ("contrat", ContratPdf.Generer(contrat, projet, identite, [("bet", bet)], devis, e, Lien));

        var lignesCourrier = Enumerable.Range(1, 4).Select(i => new LigneCourrier { NumeroPlan = $"PT-{pre}-15-0{i}", Reference = $"{pre}-2026-00015-0{i}A", Designation = $"Plan de câblage, plancher haut étage {i}", Nombre = 3, Surface = 180m + i }).ToList();
        foreach (var type in new[] { TypesCourrier.Attestation, TypesCourrier.BordereauBet, TypesCourrier.BordereauBct })
        {
            var courrier = new Courrier
            {
                Numero = $"{TypesCourrier.Prefixe(type)}-00005-2026", Entite = e.Code, Type = type, DateCourrier = new DateOnly(2026, 12, 14), Objet = $"Projet {projet.Libelle}", Entreprise = "Entreprise Générale du Bâtiment",
                Ville = "Casablanca", Bct = "Bureau de contrôle Socotec", Bet = "BET Structures Atlas", Lignes = lignesCourrier, SignePar = "Responsable étude", SigneLe = Signe,
            };
            yield return ($"courrier-{type.Replace('_', '-')}", CourrierPdf.Generer(courrier, e, Lien));
        }

        var signature = new SignatureFiche { SignePar = "Chef de chantier", SigneLe = Signe };
        var auto = new FicheChantier("auto-controle", "Fiche d'auto-contrôle avant bétonnage", Guid.NewGuid(), projet.Id, $"{pre}-2026-00015-01A", "Plancher haut rez-de-chaussée", 9, true, "Chef de chantier", Signe, "RAS, coffrage conforme.",
            [new("Niveau", "Rez-de-chaussée")], ["Point de contrôle", "Oui", "Non", "N/A", "Observation"],
            [["Coffrage"], ["Coffrage propre et étanche", "X", "", "", ""], ["Chaises en place", "X", "", "", "Hauteur 12 cm"], ["Câblage"], ["Profil des câbles conforme au plan", "X", "", "", ""], ["Ancrages fixés", "", "Non", "", "Reprise de deux ancrages côté est"]],
            [new("Conformité", "Conforme avec réserve")], "Société Immobilière du Littoral", null, "fiches");
        yield return ("fiche-auto-controle", FichePdf.Generer(auto, projet, client.Nom, e, signature, Lien));
        var colonnes = new[] { "Câble", "Type", "Long. (m)", "Pression 1 (bar)", "Allong. 1 (mm)", "Pression 2 (bar)", "Allong. 2 (mm)", "Allong. total", "Théorique", "Écart (%)" };
        var tension = auto with
        {
            Type = "mise-en-tension", Titre = "Fiche de mise en tension", Colonnes = colonnes,
            Lignes = Enumerable.Range(1, 12).Select(i => (IReadOnlyList<string>)[$"C{i:00}", "S4", "18,40", "250", "62", "450", "61", "123", "125", "-1,6"]).ToList(),
        };
        yield return ("fiche-mise-en-tension", FichePdf.Generer(tension, projet, client.Nom, e, signature, Lien));

        // Pièces sans signature (2026-12-14) : bon de commande fournisseur, ordres de fabrication de l'usine, de la commande usine et d'une zone.
        var achat = new Progix.Modules.Negoce.Domain.CommandeAchat
        {
            Numero = "BCA-00004-2026", Entite = e.Code, FournisseurNom = "Aciers du Maroc", DateCommande = new DateOnly(2026, 12, 14), CreePar = "Responsable achats", Notes = "Livraison au dépôt de Berrechid, en semaine.",
            Lignes = [new() { Code = "T15", Designation = "Toron T15,7 classe 1860", Unite = "t", Quantite = 12.5m, PrixUnitaire = 14_800m }, new() { Code = "GA-S4", Designation = "Gaine S4", Unite = "m", Quantite = 2_400m, PrixUnitaire = 9.6m }],
        };
        var fournisseur = new Progix.Modules.Negoce.Domain.Fournisseur { Nom = "Aciers du Maroc SA", Contact = "M. Alaoui", Telephone = "05 22 33 44 55", Adresse = "Zone industrielle Sidi Bernoussi", Ville = "Casablanca", Ice = "001234567000089" };
        yield return ("bon-commande-fournisseur", PiecesPdf.Generer(Progix.Modules.Negoce.Endpoints.ImpressionsEndpoints.BonCommandeFournisseur(achat, fournisseur, true), e));
        yield return ("bon-commande-fournisseur-sans-prix", PiecesPdf.Generer(Progix.Modules.Negoce.Endpoints.ImpressionsEndpoints.BonCommandeFournisseur(achat, null, false), e));

        var declaration = new Progix.Modules.Negoce.Domain.DeclarationProduction
        {
            Numero = "PRD-00042-2026", Entite = e.Code, DateProduction = new DateOnly(2026, 12, 11), LigneNom = "Ligne de hourdis 1", Code = "HOU-16", Designation = "Hourdis béton 16 cm", Unite = "u",
            QuantiteBonne = 1_180m, QuantiteRebut = 20m, NumeroLot = "HOU-16-261211-1", Par = "Chef de production", Notes = "Moule 3 changé en cours de poste.",
        };
        var essais = new List<Progix.Modules.Negoce.Domain.EssaiLot>
        {
            new() { TypeNom = "Résistance à la compression", Unite = "MPa", Minimum = 25m, DateEssai = new DateOnly(2026, 12, 18), AgeJours = 7, Valeur = 27.4m, Conforme = true, Par = "Laboratoire" },
            new() { TypeNom = "Contrôle dimensionnel", DateEssai = new DateOnly(2026, 12, 12), AgeJours = 1, Conforme = true, Par = "Laboratoire" },
        };
        yield return ("ordre-fabrication-usine", PiecesPdf.Generer(Progix.Modules.Negoce.Endpoints.ImpressionsEndpoints.OrdreFabrication(declaration, essais, [($"{pre}-2026-00021", "Plancher haut rez-de-chaussée", 600m)]), e));

        var p = new Progix.Modules.Projets.Domain.Projet { Code = $"{pre}-2026-00015", Libelle = projet.Libelle, Entite = e.Code, Adresse = "Lotissement Les Jardins, lot 12", Ville = "Casablanca" };
        var dalle = new Progix.Modules.Projets.Domain.Dalle { ProjetId = p.Id, Numero = 1, Niveau = 1, Bloc = "Bloc A", Surface = 180m };
        var etape = new Progix.Modules.Projets.Domain.EtapeDalle { Numero = 4, FaitPar = "Responsable logistique", FaitLe = Signe, ValidationTechniquePar = "Chef de projet", ValidationTechniqueLe = Signe, ValidationAdministrativePar = "Responsable administratif", ValidationAdministrativeLe = Signe };
        var commande = new Progix.Modules.Projets.Domain.CommandeUsine
        {
            Surface = 180m, FabricationLe = Signe,
            Lignes = Enumerable.Range(1, 18).Select(i => new Progix.Modules.Projets.Domain.LigneCommande { Numero = $"{(i <= 10 ? "X" : "Y")}{(i <= 10 ? i : i - 10):00}", Torons = i % 3 == 0 ? 7 : 4, Sens = i <= 10 ? "X" : "Y", Longueur = 12.5m + i * 0.35m, AncragesSaisis = 1 }).ToList(),
            Accessoires = [new() { Libelle = "Chaises de 12 cm", Unite = "u", Quantite = 240 }, new() { Libelle = "Bouchons d'injection", Unite = "u", Quantite = 36 }],
            Modifications = [new() { Le = Signe, Par = "Chef de projet", Etat = "preparee", Changements = ["X04 : longueur 13,90 m au lieu de 13,50 m"] }],
        };
        yield return ("ordre-fabrication-commande-usine", PiecesPdf.Generer(Progix.Modules.Projets.Endpoints.OrdresFabricationEndpoints.CommandeUsine(commande, etape, dalle, p, client.Nom), e));
        p.Activite = "dalles_alveolees";
        var besoins = new List<Progix.Modules.Projets.Domain.BesoinZone> { new() { ArticleId = Guid.Empty, Designation = "Dalle alvéolée 20 cm", Unite = "m²", Quantite = 180m }, new() { ArticleId = Guid.NewGuid(), Designation = "Poutrelle précontrainte 12 cm", Unite = "ml", Quantite = 64m } };
        var lotsZone = new List<Progix.Modules.Projets.Domain.LotZone> { new() { ArticleId = Guid.Empty, NumeroLot = "DAL-20-261210-1", Designation = "Dalle alvéolée 20 cm", Unite = "m²", Quantite = 120m, Par = "Chef de production", CreatedAt = Signe } };
        yield return ("ordre-fabrication-zone", PiecesPdf.Generer(Progix.Modules.Projets.Endpoints.OrdresFabricationEndpoints.Zone(p, dalle, "Dalles alvéolées", client.Nom, besoins, lotsZone, Signe), e));

        var mouvements = Enumerable.Range(1, 14).Select(i => new TresorerieEndpoints.Mouvement(Guid.NewGuid(), new DateOnly(2026, 12, i), i % 3 == 0 ? "depense" : "encaissement",
            i % 3 == 0 ? "Achat de torons, fournisseur de test" : $"Règlement facture FAC-000{i:00}-2026", $"{pre}-2026-00015", e.Code, i % 2 == 0 ? ModesPaiement.Cheque : ModesPaiement.Virement,
            i % 3 == 0 ? -12_500m : 45_000m + i * 1_000m, null, "Comptable", i % 3 == 0 ? null : $"REC-000{i:00}-2026")).ToList();
        var journal = new TresorerieEndpoints.Journal(new DateOnly(2026, 12, 1), e.Code, null, null, null, new(650_000m, 50_000m), new(420_000m, 380_000m), mouvements, mouvements,
            [new(Guid.NewGuid(), new DateOnly(2027, 1, 30), new DateOnly(2026, 12, 12), client.Nom, "FAC-00015-2026", "LCN 0045871", "Banque de test", 120_000m, e.Code)]);
        yield return ("tresorerie", ExportsTresorerie.Pdf(journal, "Comptable", Charte.Theme(e)));
    }

    /// <summary>Logo de test : rectangle de la couleur foncée, en PNG, sans bibliothèque d'image.</summary>
    private static byte[] Logo(string hex)
    {
        const int l = 240, h = 120;
        var (r, g, b) = (Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16));
        var brut = new byte[h * (1 + l * 3)];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < l; x++)
            {
                var o = y * (1 + l * 3) + 1 + x * 3;
                var bord = x < 30 || x > 210 || y < 30 || y > 90;
                (brut[o], brut[o + 1], brut[o + 2]) = bord ? (r, g, b) : ((byte)255, (byte)255, (byte)255);
            }
        using var ms = new MemoryStream();
        ms.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        void Bloc(string type, byte[] donnees)
        {
            var t = System.Text.Encoding.ASCII.GetBytes(type);
            ms.Write(BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(donnees.Length)));
            ms.Write(t); ms.Write(donnees);
            ms.Write(BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(Crc([.. t, .. donnees]))));
        }
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, l); System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8; ihdr[9] = 2;
        Bloc("IHDR", ihdr);
        using (var z = new MemoryStream())
        {
            using (var zs = new ZLibStream(z, CompressionLevel.Optimal, true)) zs.Write(brut);
            Bloc("IDAT", z.ToArray());
        }
        Bloc("IEND", []);
        return ms.ToArray();
    }

    private static uint Crc(byte[] octets)
    {
        var c = 0xFFFFFFFFu;
        foreach (var o in octets)
        {
            c ^= o;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xFFFFFFFFu;
    }
}
