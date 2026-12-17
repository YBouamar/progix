using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Facturation.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FacturesSansNumeroEtSurfaceExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SurfaceExecution",
                schema: "facturation",
                table: "lignes_livraison",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SurfaceOrigine",
                schema: "facturation",
                table: "lignes_facture",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NumeroteLe",
                schema: "facturation",
                table: "factures",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumerotePar",
                schema: "facturation",
                table: "factures",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceInterne",
                schema: "facturation",
                table: "factures",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SansNumero",
                schema: "facturation",
                table: "factures",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "FacturesSansNumero",
                schema: "facturation",
                table: "entites",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "SurfaceExecution",
                schema: "facturation",
                table: "bons_livraison",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NumeroteLe",
                schema: "facturation",
                table: "avoirs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumerotePar",
                schema: "facturation",
                table: "avoirs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceInterne",
                schema: "facturation",
                table: "avoirs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SansNumero",
                schema: "facturation",
                table: "avoirs",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "reajustements_surface",
                schema: "facturation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactureId = table.Column<Guid>(type: "uuid", nullable: false),
                    DalleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SurfaceOrigine = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    SurfaceReajustee = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Motif = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Par = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Le = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reajustements_surface", x => x.Id);
                    table.ForeignKey(
                        name: "FK_reajustements_surface_factures_FactureId",
                        column: x => x.FactureId,
                        principalSchema: "facturation",
                        principalTable: "factures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_reajustements_surface_FactureId",
                schema: "facturation",
                table: "reajustements_surface",
                column: "FactureId");

            // BECOMAR (code BBR) émet ses factures et avoirs sans numéro, numéro saisi ensuite (décision de Yassine du 2026-12-17).
            // Sans effet si la société n'existe pas encore : elle est alors créée par les valeurs par défaut, option cochée.
            migrationBuilder.Sql("UPDATE facturation.entites SET \"FacturesSansNumero\" = TRUE WHERE \"Code\" = 'BBR';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reajustements_surface",
                schema: "facturation");

            migrationBuilder.DropColumn(
                name: "SurfaceExecution",
                schema: "facturation",
                table: "lignes_livraison");

            migrationBuilder.DropColumn(
                name: "SurfaceOrigine",
                schema: "facturation",
                table: "lignes_facture");

            migrationBuilder.DropColumn(
                name: "NumeroteLe",
                schema: "facturation",
                table: "factures");

            migrationBuilder.DropColumn(
                name: "NumerotePar",
                schema: "facturation",
                table: "factures");

            migrationBuilder.DropColumn(
                name: "ReferenceInterne",
                schema: "facturation",
                table: "factures");

            migrationBuilder.DropColumn(
                name: "SansNumero",
                schema: "facturation",
                table: "factures");

            migrationBuilder.DropColumn(
                name: "FacturesSansNumero",
                schema: "facturation",
                table: "entites");

            migrationBuilder.DropColumn(
                name: "SurfaceExecution",
                schema: "facturation",
                table: "bons_livraison");

            migrationBuilder.DropColumn(
                name: "NumeroteLe",
                schema: "facturation",
                table: "avoirs");

            migrationBuilder.DropColumn(
                name: "NumerotePar",
                schema: "facturation",
                table: "avoirs");

            migrationBuilder.DropColumn(
                name: "ReferenceInterne",
                schema: "facturation",
                table: "avoirs");

            migrationBuilder.DropColumn(
                name: "SansNumero",
                schema: "facturation",
                table: "avoirs");
        }
    }
}
