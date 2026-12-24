using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Taches.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "taches");

            migrationBuilder.CreateTable(
                name: "taches",
                schema: "taches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Titre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ProjetId = table.Column<Guid>(type: "uuid", nullable: true),
                    Echeance = table.Column<DateOnly>(type: "date", nullable: true),
                    Heure = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    EcheanceFixeeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Priorite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Etat = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreateurId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreateurNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ResponsableId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResponsableNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DesigneLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DesigneParId = table.Column<Guid>(type: "uuid", nullable: false),
                    DesignePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TermineeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    TermineeParId = table.Column<Guid>(type: "uuid", nullable: true),
                    TermineePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EtatAvant = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    AnnulationMotif = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CleCreation = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "taches_acteurs",
                schema: "taches",
                columns: table => new
                {
                    TacheId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AjouteLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AjouteParId = table.Column<Guid>(type: "uuid", nullable: false),
                    AjoutePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taches_acteurs", x => new { x.TacheId, x.UserId });
                    table.ForeignKey(
                        name: "FK_taches_acteurs_taches_TacheId",
                        column: x => x.TacheId,
                        principalSchema: "taches",
                        principalTable: "taches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "taches_commentaires",
                schema: "taches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TacheId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuteurId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuteurNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Texte = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taches_commentaires", x => x.Id);
                    table.ForeignKey(
                        name: "FK_taches_commentaires_taches_TacheId",
                        column: x => x.TacheId,
                        principalSchema: "taches",
                        principalTable: "taches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "taches_lectures",
                schema: "taches",
                columns: table => new
                {
                    TacheId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LuLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_taches_lectures", x => new { x.UserId, x.TacheId });
                    table.ForeignKey(
                        name: "FK_taches_lectures_taches_TacheId",
                        column: x => x.TacheId,
                        principalSchema: "taches",
                        principalTable: "taches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_taches_CreateurId_CleCreation",
                schema: "taches",
                table: "taches",
                columns: new[] { "CreateurId", "CleCreation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_taches_Echeance",
                schema: "taches",
                table: "taches",
                column: "Echeance");

            migrationBuilder.CreateIndex(
                name: "IX_taches_ResponsableId",
                schema: "taches",
                table: "taches",
                column: "ResponsableId");

            migrationBuilder.CreateIndex(
                name: "IX_taches_acteurs_UserId",
                schema: "taches",
                table: "taches_acteurs",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_taches_commentaires_TacheId_CreatedAt",
                schema: "taches",
                table: "taches_commentaires",
                columns: new[] { "TacheId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_taches_lectures_TacheId",
                schema: "taches",
                table: "taches_lectures",
                column: "TacheId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "taches_acteurs",
                schema: "taches");

            migrationBuilder.DropTable(
                name: "taches_commentaires",
                schema: "taches");

            migrationBuilder.DropTable(
                name: "taches_lectures",
                schema: "taches");

            migrationBuilder.DropTable(
                name: "taches",
                schema: "taches");
        }
    }
}
