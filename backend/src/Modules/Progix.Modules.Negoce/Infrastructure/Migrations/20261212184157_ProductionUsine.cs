using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProductionUsine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "declarations_production",
                schema: "negoce",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Entite = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    DateProduction = table.Column<DateOnly>(type: "date", nullable: false),
                    LigneId = table.Column<Guid>(type: "uuid", nullable: false),
                    LigneNom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ArticleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Designation = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Unite = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    QuantiteBonne = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    QuantiteRebut = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    NumeroLot = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CoutUnitaire = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Par = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Annule = table.Column<bool>(type: "boolean", nullable: false),
                    MotifAnnulation = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AnnulePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AnnuleLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_declarations_production", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lignes_production",
                schema: "negoce",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Actif = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lignes_production", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_declarations_production_ArticleId_NumeroLot",
                schema: "negoce",
                table: "declarations_production",
                columns: new[] { "ArticleId", "NumeroLot" });

            migrationBuilder.CreateIndex(
                name: "IX_declarations_production_DateProduction_ArticleId",
                schema: "negoce",
                table: "declarations_production",
                columns: new[] { "DateProduction", "ArticleId" });

            migrationBuilder.CreateIndex(
                name: "IX_declarations_production_Numero",
                schema: "negoce",
                table: "declarations_production",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lignes_production_Nom",
                schema: "negoce",
                table: "lignes_production",
                column: "Nom",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "declarations_production",
                schema: "negoce");

            migrationBuilder.DropTable(
                name: "lignes_production",
                schema: "negoce");
        }
    }
}
