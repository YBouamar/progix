using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Commercial.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Commercial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "commercial");

            migrationBuilder.CreateTable(
                name: "activites",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Contenu = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    AffaireId = table.Column<Guid>(type: "uuid", nullable: true),
                    FicheId = table.Column<Guid>(type: "uuid", nullable: true),
                    AuteurId = table.Column<Guid>(type: "uuid", nullable: true),
                    AuteurNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_activites", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "affaires",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    FicheId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Projet = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TypeProjet = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Ville = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Adresse = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Surface = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    CaEstime = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Produits = table.Column<List<string>>(type: "text[]", nullable: false),
                    Source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Statut = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DateAppelOffre = table.Column<DateOnly>(type: "date", nullable: true),
                    DateDebutLivraison = table.Column<DateOnly>(type: "date", nullable: true),
                    ObservationsMarche = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    MaitreOuvrageId = table.Column<Guid>(type: "uuid", nullable: true),
                    ArchitecteId = table.Column<Guid>(type: "uuid", nullable: true),
                    BetId = table.Column<Guid>(type: "uuid", nullable: true),
                    BctId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecideurNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    DecideurFonction = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DecideurTelephone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    DecideurEmail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PlanArchiRecu = table.Column<bool>(type: "boolean", nullable: false),
                    PlanArchiFormat = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PlanBARecu = table.Column<bool>(type: "boolean", nullable: false),
                    PlanBAFormat = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    OptimisationEtude = table.Column<bool>(type: "boolean", nullable: false),
                    EtudeComparative = table.Column<bool>(type: "boolean", nullable: false),
                    EtudeParasismique = table.Column<bool>(type: "boolean", nullable: false),
                    PlanDePose = table.Column<bool>(type: "boolean", nullable: false),
                    PriseDeCotes = table.Column<bool>(type: "boolean", nullable: false),
                    DevisUnite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    TechnicienId = table.Column<Guid>(type: "uuid", nullable: true),
                    TechnicienNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    DebutEtude = table.Column<DateOnly>(type: "date", nullable: true),
                    DateOffre = table.Column<DateOnly>(type: "date", nullable: true),
                    EtudeDemandeeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ProchaineAction = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ProchaineActionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DateAccroche = table.Column<DateOnly>(type: "date", nullable: true),
                    DateCloture = table.Column<DateOnly>(type: "date", nullable: true),
                    MotifPerte = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    MotifPerteDetail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProduitPerdu = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    JustificatifPerte = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ConcurrentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ObservationsTC = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RecalculeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_affaires", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "avis",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Genre = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Titre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Texte = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Lien = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Par = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Lu = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_avis", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ca_historique",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PartenaireId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Annee = table.Column<int>(type: "integer", nullable: false),
                    Montant = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    ImportePar = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ca_historique", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ca_prevu",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Annee = table.Column<int>(type: "integer", nullable: false),
                    Mois = table.Column<int>(type: "integer", nullable: false),
                    Decade = table.Column<int>(type: "integer", nullable: false),
                    Montant = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ca_prevu", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "compteurs",
                schema: "commercial",
                columns: table => new
                {
                    Cle = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Valeur = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_compteurs", x => x.Cle);
                });

            migrationBuilder.CreateTable(
                name: "concurrents",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Ville = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_concurrents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "conditions_societe",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FicheId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CommercialId = table.Column<Guid>(type: "uuid", nullable: true),
                    CommercialNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    RegionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CodeClient = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    CodeTarifaire = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ModePaiement = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    DelaiPaiement = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    PlafondCredit = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    PlafondModalite = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AssuranceCredit = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    CompteOuvertLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conditions_societe", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "demandes_plafond",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FicheId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    DemandeurId = table.Column<Guid>(type: "uuid", nullable: false),
                    DemandeurNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    PlafondActuel = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    MontantDemande = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    ModaliteDemandee = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Garantie = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    GarantieDetail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Motif = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Statut = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AvisDC = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AvisDCFavorable = table.Column<bool>(type: "boolean", nullable: true),
                    AvisDCParId = table.Column<Guid>(type: "uuid", nullable: true),
                    AvisDCLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    MontantAccorde = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ModaliteAccordee = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Conditions = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    DecisionParId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demandes_plafond", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "equipe",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    RegionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Initiales = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true),
                    DansStatistiques = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipe", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "fiches",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PartenaireId = table.Column<Guid>(type: "uuid", nullable: true),
                    RaisonSociale = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CleDoublon = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Statut = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    StatutProspect = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SourceDetail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Segment = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Ville = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Zone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Adresse = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ContactNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ContactFonction = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Telephone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Nature = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Ice = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    Rc = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    IdentifiantFiscal = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Patente = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Cin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    FormeJuridique = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Capital = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    RepresentantLegal = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ObjetSocial = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Banque = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ProduitsInteret = table.Column<List<string>>(type: "text[]", nullable: false),
                    ImportRef = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DevenuClientLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Archive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fiches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "historique_portefeuille",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FicheId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CommercialId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Du = table.Column<DateOnly>(type: "date", nullable: false),
                    Au = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_historique_portefeuille", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "liens_affaire",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffaireId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CibleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Libelle = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LiePar = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_liens_affaire", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "listes",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Libelle = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false),
                    Activite = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    CategorieArticleId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "livraisons_prevues",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffaireId = table.Column<Guid>(type: "uuid", nullable: false),
                    Annee = table.Column<int>(type: "integer", nullable: false),
                    Mois = table.Column<int>(type: "integer", nullable: false),
                    Montant = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_livraisons_prevues", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "objectifs",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Annee = table.Column<int>(type: "integer", nullable: false),
                    Montant = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_objectifs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ouvertures_compte",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FicheId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Etape = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    DemandeParId = table.Column<Guid>(type: "uuid", nullable: false),
                    DemandeParNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    DemandeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ValidationParId = table.Column<Guid>(type: "uuid", nullable: true),
                    ValidationLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevueParId = table.Column<Guid>(type: "uuid", nullable: true),
                    RevueLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SaisieParId = table.Column<Guid>(type: "uuid", nullable: true),
                    SaisieLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Commentaire = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ouvertures_compte", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "parametres",
                schema: "commercial",
                columns: table => new
                {
                    Cle = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Valeur = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parametres", x => x.Cle);
                });

            migrationBuilder.CreateTable(
                name: "photos_balance",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DateSituation = table.Column<DateOnly>(type: "date", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    PartenaireId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialId = table.Column<Guid>(type: "uuid", nullable: true),
                    Moins20j = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    De20a40j = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    De40a60j = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    De60a90j = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    De90a120j = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    De120a180j = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Plus180j = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Echu = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    DontImpayes = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    DontEffets = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    BlNonFactures = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_photos_balance", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "reclamations",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    DateReception = table.Column<DateOnly>(type: "date", nullable: false),
                    FicheId = table.Column<Guid>(type: "uuid", nullable: false),
                    AffaireId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProjetId = table.Column<Guid>(type: "uuid", nullable: true),
                    PieceType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    PieceId = table.Column<Guid>(type: "uuid", nullable: true),
                    Projet = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Ville = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Support = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Origine = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NatureProduits = table.Column<List<string>>(type: "text[]", nullable: false),
                    NatureServices = table.Column<List<string>>(type: "text[]", nullable: false),
                    NatureAutre = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Etape = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EnregistreeParId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnregistreeParNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ServiceCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ResponsableId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResponsableNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Delai = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Echeance = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TypeTraitement = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TypeTraitementAutre = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ActionMenee = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    TraitementViseLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TraitementViseParId = table.Column<Guid>(type: "uuid", nullable: true),
                    NombreRelances = table.Column<int>(type: "integer", nullable: false),
                    EscaladeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VerificationPrevueLe = table.Column<DateOnly>(type: "date", nullable: true),
                    VerificationResultat = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    VerificationCommentaire = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    VerificationViseeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VerificationViseeParId = table.Column<Guid>(type: "uuid", nullable: true),
                    AnalyseCommentaire = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ActionCorrective = table.Column<bool>(type: "boolean", nullable: true),
                    FicheProgresNumero = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    AnalyseLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnalyseParId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClotureeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reclamations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "regions",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_regions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "services_reclamation",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Libelle = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false),
                    Fonctions = table.Column<List<string>>(type: "text[]", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_services_reclamation", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "suivis_impayes",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EncaissementId = table.Column<Guid>(type: "uuid", nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Commentaire = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ParId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suivis_impayes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_activites_AffaireId",
                schema: "commercial",
                table: "activites",
                column: "AffaireId");

            migrationBuilder.CreateIndex(
                name: "IX_activites_FicheId",
                schema: "commercial",
                table: "activites",
                column: "FicheId");

            migrationBuilder.CreateIndex(
                name: "IX_affaires_CommercialId",
                schema: "commercial",
                table: "affaires",
                column: "CommercialId");

            migrationBuilder.CreateIndex(
                name: "IX_affaires_Entite_Code",
                schema: "commercial",
                table: "affaires",
                columns: new[] { "Entite", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_affaires_Entite_Statut",
                schema: "commercial",
                table: "affaires",
                columns: new[] { "Entite", "Statut" });

            migrationBuilder.CreateIndex(
                name: "IX_affaires_FicheId",
                schema: "commercial",
                table: "affaires",
                column: "FicheId");

            migrationBuilder.CreateIndex(
                name: "IX_affaires_TechnicienId",
                schema: "commercial",
                table: "affaires",
                column: "TechnicienId");

            migrationBuilder.CreateIndex(
                name: "IX_avis_UserId_Lu_CreatedAt",
                schema: "commercial",
                table: "avis",
                columns: new[] { "UserId", "Lu", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ca_historique_PartenaireId_Entite_Annee",
                schema: "commercial",
                table: "ca_historique",
                columns: new[] { "PartenaireId", "Entite", "Annee" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ca_prevu_RegionId_Entite_Annee_Mois_Decade",
                schema: "commercial",
                table: "ca_prevu",
                columns: new[] { "RegionId", "Entite", "Annee", "Mois", "Decade" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_concurrents_Nom",
                schema: "commercial",
                table: "concurrents",
                column: "Nom",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_conditions_societe_Entite_CodeClient",
                schema: "commercial",
                table: "conditions_societe",
                columns: new[] { "Entite", "CodeClient" },
                unique: true,
                filter: "\"CodeClient\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_conditions_societe_Entite_CommercialId",
                schema: "commercial",
                table: "conditions_societe",
                columns: new[] { "Entite", "CommercialId" });

            migrationBuilder.CreateIndex(
                name: "IX_conditions_societe_FicheId_Entite",
                schema: "commercial",
                table: "conditions_societe",
                columns: new[] { "FicheId", "Entite" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_demandes_plafond_FicheId_Entite",
                schema: "commercial",
                table: "demandes_plafond",
                columns: new[] { "FicheId", "Entite" });

            migrationBuilder.CreateIndex(
                name: "IX_demandes_plafond_Statut",
                schema: "commercial",
                table: "demandes_plafond",
                column: "Statut");

            migrationBuilder.CreateIndex(
                name: "IX_equipe_UserId",
                schema: "commercial",
                table: "equipe",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fiches_CleDoublon",
                schema: "commercial",
                table: "fiches",
                column: "CleDoublon");

            migrationBuilder.CreateIndex(
                name: "IX_fiches_PartenaireId",
                schema: "commercial",
                table: "fiches",
                column: "PartenaireId",
                unique: true,
                filter: "\"PartenaireId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_fiches_Statut",
                schema: "commercial",
                table: "fiches",
                column: "Statut");

            migrationBuilder.CreateIndex(
                name: "IX_historique_portefeuille_FicheId_Entite_Du",
                schema: "commercial",
                table: "historique_portefeuille",
                columns: new[] { "FicheId", "Entite", "Du" });

            migrationBuilder.CreateIndex(
                name: "IX_liens_affaire_AffaireId",
                schema: "commercial",
                table: "liens_affaire",
                column: "AffaireId");

            migrationBuilder.CreateIndex(
                name: "IX_liens_affaire_Type_CibleId",
                schema: "commercial",
                table: "liens_affaire",
                columns: new[] { "Type", "CibleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_listes_Type_Code",
                schema: "commercial",
                table: "listes",
                columns: new[] { "Type", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_livraisons_prevues_AffaireId_Annee_Mois",
                schema: "commercial",
                table: "livraisons_prevues",
                columns: new[] { "AffaireId", "Annee", "Mois" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_objectifs_CommercialId_Entite_Annee",
                schema: "commercial",
                table: "objectifs",
                columns: new[] { "CommercialId", "Entite", "Annee" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ouvertures_compte_Etape",
                schema: "commercial",
                table: "ouvertures_compte",
                column: "Etape");

            migrationBuilder.CreateIndex(
                name: "IX_ouvertures_compte_FicheId_Entite",
                schema: "commercial",
                table: "ouvertures_compte",
                columns: new[] { "FicheId", "Entite" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_photos_balance_DateSituation_Entite_PartenaireId",
                schema: "commercial",
                table: "photos_balance",
                columns: new[] { "DateSituation", "Entite", "PartenaireId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reclamations_Entite_Numero",
                schema: "commercial",
                table: "reclamations",
                columns: new[] { "Entite", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reclamations_Etape_Echeance",
                schema: "commercial",
                table: "reclamations",
                columns: new[] { "Etape", "Echeance" });

            migrationBuilder.CreateIndex(
                name: "IX_reclamations_FicheId",
                schema: "commercial",
                table: "reclamations",
                column: "FicheId");

            migrationBuilder.CreateIndex(
                name: "IX_reclamations_ResponsableId",
                schema: "commercial",
                table: "reclamations",
                column: "ResponsableId");

            migrationBuilder.CreateIndex(
                name: "IX_regions_Nom",
                schema: "commercial",
                table: "regions",
                column: "Nom",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_services_reclamation_Code",
                schema: "commercial",
                table: "services_reclamation",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_suivis_impayes_Source_EncaissementId",
                schema: "commercial",
                table: "suivis_impayes",
                columns: new[] { "Source", "EncaissementId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "activites",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "affaires",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "avis",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "ca_historique",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "ca_prevu",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "compteurs",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "concurrents",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "conditions_societe",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "demandes_plafond",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "equipe",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "fiches",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "historique_portefeuille",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "liens_affaire",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "listes",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "livraisons_prevues",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "objectifs",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "ouvertures_compte",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "parametres",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "photos_balance",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "reclamations",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "regions",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "services_reclamation",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "suivis_impayes",
                schema: "commercial");
        }
    }
}
