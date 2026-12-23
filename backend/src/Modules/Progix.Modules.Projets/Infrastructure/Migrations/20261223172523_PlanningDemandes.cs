using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlanningDemandes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "demandes_planning",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Libelle = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Ville = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Client = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CommercialId = table.Column<Guid>(type: "uuid", nullable: true),
                    CommercialNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Entite = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    DateEntree = table.Column<DateOnly>(type: "date", nullable: false),
                    Remarque = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Etat = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreeParId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DateLimite = table.Column<DateOnly>(type: "date", nullable: true),
                    DateLimiteFixeeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CommenceLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CommencePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EnvoyeeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EnvoyeePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EnvoyeeParDevis = table.Column<bool>(type: "boolean", nullable: false),
                    AnnuleeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnnuleePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AnnulationMotif = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProjetId = table.Column<Guid>(type: "uuid", nullable: true),
                    TransformeeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TransformeePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demandes_planning", x => x.Id);
                    table.ForeignKey(
                        name: "FK_demandes_planning_projets_ProjetId",
                        column: x => x.ProjetId,
                        principalSchema: "projets",
                        principalTable: "projets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "demandes_planning_ingenieurs",
                schema: "projets",
                columns: table => new
                {
                    DemandeId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AffecteLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AffectePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Ordre = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demandes_planning_ingenieurs", x => new { x.DemandeId, x.UserId });
                    table.ForeignKey(
                        name: "FK_demandes_planning_ingenieurs_demandes_planning_DemandeId",
                        column: x => x.DemandeId,
                        principalSchema: "projets",
                        principalTable: "demandes_planning",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_demandes_planning_Etat_DateLimite",
                schema: "projets",
                table: "demandes_planning",
                columns: new[] { "Etat", "DateLimite" });

            migrationBuilder.CreateIndex(
                name: "IX_demandes_planning_ProjetId",
                schema: "projets",
                table: "demandes_planning",
                column: "ProjetId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_demandes_planning_ingenieurs_UserId",
                schema: "projets",
                table: "demandes_planning_ingenieurs",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "demandes_planning_ingenieurs",
                schema: "projets");

            migrationBuilder.DropTable(
                name: "demandes_planning",
                schema: "projets");
        }
    }
}
