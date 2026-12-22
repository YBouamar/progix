using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <summary>
    /// Messagerie du projet et remarques par dalle (décidées le 2026-12-22). Les remarques existantes restent dans le fil ; celles écrites par l'application
    /// (réaffectation, extraction, forçage, étape défaite ou lot retiré d'une zone) deviennent des messages système. L'historique est considéré comme lu à la mise en service.
    /// </summary>
    public partial class MessagerieEtRemarquesDalles : Migration
    {
        /// <summary>Traces automatiques d'avant la colonne : reconnues à leur texte exact, jamais modifié depuis par une personne.</summary>
        public const string MarquerTraces = """
            UPDATE projets.remarques SET "Systeme" = true WHERE NOT "Systeme" AND "ModifieLe" IS NULL AND (
                "Texte" ~ '^Projet réaffecté de [A-Z]+ à [A-Z]+\. Ancien code : '
                OR "Texte" ~ '^(Dalles extraites|Dalle extraite) vers le nouveau projet [A-Z]+-'
                OR "Texte" ~ '^Projet créé par extraction depuis [A-Z]+-'
                OR "Texte" ~ '^Étape [0-9]+ « .+ » forcée sur [A-Z]+-.+\. Motif : '
                OR "Texte" ~ '^Démarrage du projet [A-Z]+-[^ ]+ forcé sans devis validé\. Motif : '
                OR "Texte" ~ '^Étape « .+ » forcée sur [A-Z]+-.+\. Motif : '
                OR "Texte" ~ '^Étape « .+ » défaite sur [A-Z]+-.+ \(faite le .+\)\. Motif : '
                OR "Texte" ~ '^Lot .+ \(.+ de .+\) retiré de la zone [A-Z]+-');
            """;

        /// <summary>Ligne d'identifiants vides : date de mise en service, lue pour qui n'a encore rien ouvert.</summary>
        public const string MiseEnService = """
            INSERT INTO projets.lectures_remarques ("ProjetId", "UserId", "LuLe")
            VALUES ('00000000-0000-0000-0000-000000000000', '00000000-0000-0000-0000-000000000000', now()) ON CONFLICT DO NOTHING;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Systeme",
                schema: "projets",
                table: "remarques",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "lectures_remarques",
                schema: "projets",
                columns: table => new
                {
                    ProjetId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LuLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lectures_remarques", x => new { x.ProjetId, x.UserId });
                });

            migrationBuilder.CreateTable(
                name: "remarques_dalles",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DalleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Niveau = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AuteurId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuteurNom = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AuteurRole = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Texte = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_remarques_dalles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_remarques_dalles_dalles_DalleId",
                        column: x => x.DalleId,
                        principalSchema: "projets",
                        principalTable: "dalles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_remarques_dalles_DalleId_Niveau",
                schema: "projets",
                table: "remarques_dalles",
                columns: new[] { "DalleId", "Niveau" });

            migrationBuilder.Sql(MarquerTraces);
            migrationBuilder.Sql(MiseEnService);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lectures_remarques",
                schema: "projets");

            migrationBuilder.DropTable(
                name: "remarques_dalles",
                schema: "projets");

            migrationBuilder.DropColumn(
                name: "Systeme",
                schema: "projets",
                table: "remarques");
        }
    }
}
