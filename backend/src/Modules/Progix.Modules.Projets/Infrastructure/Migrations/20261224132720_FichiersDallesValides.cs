using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FichiersDallesValides : Migration
    {
        /// <summary>
        /// Reprise (2026-12-24) : une dalle qui a déjà un dossier de plans, une étape faite ou des fichiers d'étude (les siens, ou ceux de la pré-exécution
        /// de son projet) est considérée comme validée, sans avis. Les autres attendent la validation de l'ingénieur. Rejouable.
        /// Sur une base neuve, le module Fichiers n'a pas encore ses tables : il n'y a alors rien à reprendre.
        /// </summary>
        public const string Reprise = """
            UPDATE projets.dalles d SET "FichiersValidesLe" = now(), "FichiersValidesPar" = 'Reprise', "FichiersRepris" = true
            WHERE d."FichiersValidesLe" IS NULL AND (d."EtapesFaites" > 0
                OR EXISTS (SELECT 1 FROM projets.etapes e WHERE e."DalleId" = d."Id" AND e."FaitLe" IS NOT NULL)
                OR EXISTS (SELECT 1 FROM projets.versions_plans v WHERE v."DalleId" = d."Id"));
            DO $$
            BEGIN
                IF to_regclass('fichiers.fichiers') IS NOT NULL THEN
                    UPDATE projets.dalles d SET "FichiersValidesLe" = now(), "FichiersValidesPar" = 'Reprise', "FichiersRepris" = true
                    WHERE d."FichiersValidesLe" IS NULL AND EXISTS (SELECT 1 FROM fichiers.fichiers f WHERE f."Complet" AND NOT f."Supprime"
                        AND ((f."Contexte" = 'etude_dalle' AND f."CibleId" = d."Id") OR (f."Contexte" = 'pre_execution' AND f."CibleId" = d."ProjetId")));
                END IF;
            END $$;
            """;

        /// <summary>Jours prévus enregistrés pendant la frappe de l'année (0002, 0020...) : ils n'ont aucun sens et sont vidés.</summary>
        public const string DatesImpossibles = """
            UPDATE projets.dalles SET "EtudePlanifiee" = NULL WHERE "EtudePlanifiee" < '1900-01-01' OR "EtudePlanifiee" > '2100-12-31';
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "FichiersRepris",
                schema: "projets",
                table: "dalles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "FichiersValidesLe",
                schema: "projets",
                table: "dalles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FichiersValidesPar",
                schema: "projets",
                table: "dalles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.Sql(Reprise);
            migrationBuilder.Sql(DatesImpossibles);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FichiersRepris",
                schema: "projets",
                table: "dalles");

            migrationBuilder.DropColumn(
                name: "FichiersValidesLe",
                schema: "projets",
                table: "dalles");

            migrationBuilder.DropColumn(
                name: "FichiersValidesPar",
                schema: "projets",
                table: "dalles");
        }
    }
}
