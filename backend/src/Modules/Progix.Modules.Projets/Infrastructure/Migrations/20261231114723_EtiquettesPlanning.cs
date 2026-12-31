using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EtiquettesPlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "planning_etiquettes",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Libelle = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Couleur = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_planning_etiquettes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "demandes_planning_etiquettes",
                schema: "projets",
                columns: table => new
                {
                    DemandeId = table.Column<Guid>(type: "uuid", nullable: false),
                    EtiquetteId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demandes_planning_etiquettes", x => new { x.DemandeId, x.EtiquetteId });
                    table.ForeignKey(
                        name: "FK_demandes_planning_etiquettes_demandes_planning_DemandeId",
                        column: x => x.DemandeId,
                        principalSchema: "projets",
                        principalTable: "demandes_planning",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_demandes_planning_etiquettes_planning_etiquettes_EtiquetteId",
                        column: x => x.EtiquetteId,
                        principalSchema: "projets",
                        principalTable: "planning_etiquettes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_demandes_planning_etiquettes_EtiquetteId",
                schema: "projets",
                table: "demandes_planning_etiquettes",
                column: "EtiquetteId");

            // Étiquettes proposées d'office (décidé le 2026-12-31) : insérées une seule fois, jamais recréées une fois supprimées.
            var cree = new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc);
            migrationBuilder.InsertData(
                schema: "projets", table: "planning_etiquettes",
                columns: new[] { "Id", "Libelle", "Couleur", "CreatedAt" },
                values: new object[,]
                {
                    { new Guid("0e7a1c00-0000-4000-8000-000000000001"), "Urgent", "rouge", cree },
                    { new Guid("0e7a1c00-0000-4000-8000-000000000002"), "Intermédiaire", "orange", cree.AddSeconds(1) },
                    { new Guid("0e7a1c00-0000-4000-8000-000000000003"), "Normal", "gris", cree.AddSeconds(2) },
                    { new Guid("0e7a1c00-0000-4000-8000-000000000004"), "Changement de client", "jaune", cree.AddSeconds(3) },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "demandes_planning_etiquettes",
                schema: "projets");

            migrationBuilder.DropTable(
                name: "planning_etiquettes",
                schema: "projets");
        }
    }
}
