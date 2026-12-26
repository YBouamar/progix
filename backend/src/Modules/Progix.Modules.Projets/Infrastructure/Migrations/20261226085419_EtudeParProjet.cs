using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EtudeParProjet : Migration
    {
        /// <summary>
        /// Reprise de l'ingénieur d'étude (2026-12-26), sans avis ni date : celui qui porte le plus de dalles dans les affectations d'étude actives ; à défaut
        /// celui du devis non rejeté le plus récent qui en a un ; à défaut aucun. Les affectations par dalle restent en base, pour l'historique. Rejouable.
        /// Sur une base neuve, le module Devis n'a pas encore ses tables : il n'y a alors rien à reprendre.
        /// </summary>
        public const string Reprise = """
            INSERT INTO projets.affectations ("Id", "ProjetId", "Fonction", "UserId", "UserNom", "Debut", "AffectePar", "CreatedAt")
            SELECT DISTINCT ON (x."ProjetId") gen_random_uuid(), x."ProjetId", 'ingenieur_etude', x."UserId", x."Nom", x."Debut", 'Reprise', now()
            FROM (SELECT d."ProjetId", a."UserId", (array_agg(a."UserNom" ORDER BY a."CreatedAt" DESC))[1] AS "Nom", min(a."Debut") AS "Debut",
                         count(DISTINCT a."DalleId") AS nb, min(a."CreatedAt") AS premier
                  FROM projets.affectations_etude a JOIN projets.dalles d ON d."Id" = a."DalleId" WHERE a."Fin" IS NULL GROUP BY d."ProjetId", a."UserId") x
            WHERE NOT EXISTS (SELECT 1 FROM projets.affectations e WHERE e."ProjetId" = x."ProjetId" AND e."Fonction" = 'ingenieur_etude')
            ORDER BY x."ProjetId", x.nb DESC, x.premier, x."UserId";
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'devis' AND table_name = 'devis' AND column_name = 'IngenieurId') THEN
                    INSERT INTO projets.affectations ("Id", "ProjetId", "Fonction", "UserId", "UserNom", "Debut", "AffectePar", "CreatedAt")
                    SELECT DISTINCT ON (v."ProjetId") gen_random_uuid(), v."ProjetId", 'ingenieur_etude', v."IngenieurId", COALESCE(v."IngenieurNom", ''),
                           (v."CreatedAt" AT TIME ZONE 'Africa/Casablanca')::date, 'Reprise', now()
                    FROM devis.devis v JOIN projets.projets p ON p."Id" = v."ProjetId"
                    WHERE v."IngenieurId" IS NOT NULL AND v."Etat" <> 'annule'
                      AND NOT EXISTS (SELECT 1 FROM projets.affectations e WHERE e."ProjetId" = v."ProjetId" AND e."Fonction" = 'ingenieur_etude')
                    ORDER BY v."ProjetId", v."CreatedAt" DESC, v."Version" DESC;
                END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "DateEtude",
                schema: "projets",
                table: "projets",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DateEtudeFixeeLe",
                schema: "projets",
                table: "projets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DateEtudeFixeePar",
                schema: "projets",
                table: "projets",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DateEtudePhase",
                schema: "projets",
                table: "projets",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EtudeVersion",
                schema: "projets",
                table: "projets",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "AffectePar",
                schema: "projets",
                table: "affectations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RetirePar",
                schema: "projets",
                table: "affectations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_affectations_ingenieur_etude",
                schema: "projets",
                table: "affectations",
                column: "ProjetId",
                unique: true,
                filter: "\"Fonction\" = 'ingenieur_etude' AND \"Fin\" IS NULL");

            migrationBuilder.Sql(Reprise);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sans cette fonction, l'ancienne version prendrait l'ingénieur d'étude pour un membre quelconque de l'équipe.
            migrationBuilder.Sql("DELETE FROM projets.affectations WHERE \"Fonction\" = 'ingenieur_etude';");

            migrationBuilder.DropIndex(
                name: "IX_affectations_ingenieur_etude",
                schema: "projets",
                table: "affectations");

            migrationBuilder.DropColumn(
                name: "DateEtude",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "DateEtudeFixeeLe",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "DateEtudeFixeePar",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "DateEtudePhase",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "EtudeVersion",
                schema: "projets",
                table: "projets");

            migrationBuilder.DropColumn(
                name: "AffectePar",
                schema: "projets",
                table: "affectations");

            migrationBuilder.DropColumn(
                name: "RetirePar",
                schema: "projets",
                table: "affectations");
        }
    }
}
