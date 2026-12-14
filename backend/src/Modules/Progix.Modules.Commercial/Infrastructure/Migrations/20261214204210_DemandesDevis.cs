using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Commercial.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DemandesDevis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "demandes_devis",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Entite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    FicheId = table.Column<Guid>(type: "uuid", nullable: false),
                    AffaireId = table.Column<Guid>(type: "uuid", nullable: true),
                    CommercialId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreeParId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreeParNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Libelle = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Ville = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TypeConstruction = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Surface = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Activites = table.Column<List<string>>(type: "text[]", nullable: false),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Statut = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DecideLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecideParId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecideParNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    MotifAnnulation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActiviteProjet = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    IngenieurDevisId = table.Column<Guid>(type: "uuid", nullable: true),
                    IngenieurDevisNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    IngenieurExecutionId = table.Column<Guid>(type: "uuid", nullable: true),
                    IngenieurExecutionNom = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ProjetId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProjetCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    DevisId = table.Column<Guid>(type: "uuid", nullable: true),
                    DevisNumero = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PlansCopies = table.Column<bool>(type: "boolean", nullable: false),
                    EstimationHT = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    EstimationTTC = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    EstimationDevis = table.Column<int>(type: "integer", nullable: false),
                    AlerteRetardLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Estimations = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demandes_devis", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_demandes_devis_Code",
                schema: "commercial",
                table: "demandes_devis",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_demandes_devis_CommercialId",
                schema: "commercial",
                table: "demandes_devis",
                column: "CommercialId");

            migrationBuilder.CreateIndex(
                name: "IX_demandes_devis_FicheId",
                schema: "commercial",
                table: "demandes_devis",
                column: "FicheId");

            migrationBuilder.CreateIndex(
                name: "IX_demandes_devis_Statut_Entite",
                schema: "commercial",
                table: "demandes_devis",
                columns: new[] { "Statut", "Entite" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "demandes_devis",
                schema: "commercial");
        }
    }
}
