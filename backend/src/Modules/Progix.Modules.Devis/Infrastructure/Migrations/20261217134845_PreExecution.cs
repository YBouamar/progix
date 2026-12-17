using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Devis.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pre_executions",
                schema: "devis",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjetId = table.Column<Guid>(type: "uuid", nullable: false),
                    DevisId = table.Column<Guid>(type: "uuid", nullable: false),
                    DevisNumero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DevisVersion = table.Column<int>(type: "integer", nullable: false),
                    Etat = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Forfait = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    SurfaceTotale = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    TotalHT = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CreePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ValideeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ValideePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pre_executions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "lignes_pre_execution",
                schema: "devis",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PreExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DalleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false),
                    Reference = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Emplacement = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Surface = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    SurfaceSaisie = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    RatioActif = table.Column<decimal>(type: "numeric(8,3)", precision: 8, scale: 3, nullable: false),
                    RatioPassif = table.Column<decimal>(type: "numeric(8,3)", precision: 8, scale: 3, nullable: false),
                    PrixM2 = table.Column<int>(type: "integer", nullable: false),
                    MontantHT = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Systemes = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lignes_pre_execution", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lignes_pre_execution_pre_executions_PreExecutionId",
                        column: x => x.PreExecutionId,
                        principalSchema: "devis",
                        principalTable: "pre_executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_lignes_pre_execution_PreExecutionId",
                schema: "devis",
                table: "lignes_pre_execution",
                column: "PreExecutionId");

            migrationBuilder.CreateIndex(
                name: "IX_pre_executions_ProjetId",
                schema: "devis",
                table: "pre_executions",
                column: "ProjetId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lignes_pre_execution",
                schema: "devis");

            migrationBuilder.DropTable(
                name: "pre_executions",
                schema: "devis");
        }
    }
}
