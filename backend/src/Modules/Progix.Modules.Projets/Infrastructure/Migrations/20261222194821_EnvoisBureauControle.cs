using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EnvoisBureauControle : Migration
    {
        /// <summary>
        /// Reprise (2026-12-22) : la date d'envoi notée sur le dernier dossier envoyé d'une dalle devient son envoi n° 1, sans bordereau ni rapport.
        /// Étape 2 faite : validé. Sinon en attente de réponse, sauf si une version plus récente des plans a été ouverte depuis : l'envoi est alors clos,
        /// comme aujourd'hui où la dalle n'est plus montrée comme envoyée. Projets de post-tension seulement. Rejouable : une dalle qui a déjà un envoi n'est pas reprise.
        /// </summary>
        public const string Reprise = """
            INSERT INTO projets.envois_bct ("Id", "DalleId", "Numero", "Lettre", "EnvoyeLe", "DeclarePar", "Repris", "Reponse", "ReponseLe", "ReponsePar", "ReponseSaisieLe",
                "AnnuleLe", "AnnulePar", "AnnuleMotif", "CreatedAt")
            SELECT gen_random_uuid(), v."DalleId", 1, v."Lettre", v."EnvoyeLe", COALESCE(v."TerminePar", v."CreePar"), true,
                CASE WHEN v.valide THEN 'valide' END,
                CASE WHEN v.valide THEN GREATEST(v."EnvoyeLe", (e."FaitLe" + interval '1 hour')::date) END,
                CASE WHEN v.valide THEN e."FaitPar" END,
                CASE WHEN v.valide THEN e."FaitLe" END,
                CASE WHEN v.depasse THEN now() END,
                CASE WHEN v.depasse THEN 'Reprise' END,
                CASE WHEN v.depasse THEN 'Plans repris dans une version plus récente avant le suivi des réponses.' END,
                COALESCE(v."TermineLe", v."CreatedAt")
            FROM (
                SELECT DISTINCT ON (x."DalleId") x.*, d."EtapesFaites" >= 2 AS valide, d."EtapesFaites" < 2 AND x."Lettre" <> d."Version" AS depasse
                FROM projets.versions_plans x JOIN projets.dalles d ON d."Id" = x."DalleId"
                    JOIN projets.projets p ON p."Id" = d."ProjetId" AND p."Activite" = 'post_tension'
                WHERE x."EnvoyeLe" IS NOT NULL
                ORDER BY x."DalleId", x."Lettre" DESC) v
            LEFT JOIN projets.etapes e ON e."DalleId" = v."DalleId" AND e."Numero" = 2
            WHERE NOT EXISTS (SELECT 1 FROM projets.envois_bct b WHERE b."DalleId" = v."DalleId");
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "envois_bct",
                schema: "projets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DalleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<int>(type: "integer", nullable: false),
                    BordereauId = table.Column<Guid>(type: "uuid", nullable: true),
                    Lettre = table.Column<char>(type: "character(1)", nullable: false),
                    EnvoyeLe = table.Column<DateOnly>(type: "date", nullable: false),
                    DeclarePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Repris = table.Column<bool>(type: "boolean", nullable: false),
                    Reponse = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ReponseLe = table.Column<DateOnly>(type: "date", nullable: true),
                    Motif = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RapportId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReponsePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReponseSaisieLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnnuleLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnnulePar = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AnnuleMotif = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_envois_bct", x => x.Id);
                    table.ForeignKey(
                        name: "FK_envois_bct_dalles_DalleId",
                        column: x => x.DalleId,
                        principalSchema: "projets",
                        principalTable: "dalles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_envois_bct_BordereauId",
                schema: "projets",
                table: "envois_bct",
                column: "BordereauId");

            migrationBuilder.CreateIndex(
                name: "IX_envois_bct_DalleId_Numero",
                schema: "projets",
                table: "envois_bct",
                columns: new[] { "DalleId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_envois_bct_en_attente",
                schema: "projets",
                table: "envois_bct",
                column: "DalleId",
                unique: true,
                filter: "\"Reponse\" IS NULL AND \"AnnuleLe\" IS NULL");

            migrationBuilder.Sql(Reprise);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "envois_bct",
                schema: "projets");
        }
    }
}
