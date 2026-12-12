using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ActivitesServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "DatePrevue",
                schema: "projets",
                table: "dalles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Prestation",
                schema: "projets",
                table: "activites",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Activités de service de départ (lot 5, décidé le 2026-12-12), posées une seule fois ; étapes de départ réglables ensuite.
            migrationBuilder.Sql("""
                DO $$
                DECLARE a uuid; base int;
                BEGIN
                  SELECT COALESCE(MAX("Ordre"), -1) + 1 INTO base FROM projets.activites;
                  IF NOT EXISTS (SELECT 1 FROM projets.activites WHERE "Code" = 'renforcement') THEN
                    a := gen_random_uuid();
                    INSERT INTO projets.activites ("Id","Code","Libelle","Ordre","Actif","Prestation","CreatedAt") VALUES (a, 'renforcement', 'Renforcement', base, true, true, now());
                    INSERT INTO projets.etapes_activite ("Id","ActiviteId","Ordre","Libelle","Nature","Fonctions","DocumentExige","Actif","CreatedAt") VALUES
                      (gen_random_uuid(), a, 0, 'Diagnostic', 'simple', ARRAY[]::text[], NULL, true, now()),
                      (gen_random_uuid(), a, 1, 'Étude', 'simple', ARRAY[]::text[], NULL, true, now()),
                      (gen_random_uuid(), a, 2, 'Intervention', 'simple', ARRAY[]::text[], NULL, true, now()),
                      (gen_random_uuid(), a, 3, 'Procès-verbal de fin de travaux', 'simple', ARRAY[]::text[], 'Procès-verbal de fin de travaux', true, now()),
                      (gen_random_uuid(), a, 4, 'Bon d''intervention', 'livraison', ARRAY['responsable_administratif'], NULL, true, now());
                  END IF;
                  IF NOT EXISTS (SELECT 1 FROM projets.activites WHERE "Code" = 'reparation') THEN
                    a := gen_random_uuid();
                    INSERT INTO projets.activites ("Id","Code","Libelle","Ordre","Actif","Prestation","CreatedAt") VALUES (a, 'reparation', 'Réparation', base + 1, true, true, now());
                    INSERT INTO projets.etapes_activite ("Id","ActiviteId","Ordre","Libelle","Nature","Fonctions","DocumentExige","Actif","CreatedAt") VALUES
                      (gen_random_uuid(), a, 0, 'Diagnostic', 'simple', ARRAY[]::text[], NULL, true, now()),
                      (gen_random_uuid(), a, 1, 'Étude', 'simple', ARRAY[]::text[], NULL, true, now()),
                      (gen_random_uuid(), a, 2, 'Intervention', 'simple', ARRAY[]::text[], NULL, true, now()),
                      (gen_random_uuid(), a, 3, 'Procès-verbal de fin de travaux', 'simple', ARRAY[]::text[], 'Procès-verbal de fin de travaux', true, now()),
                      (gen_random_uuid(), a, 4, 'Bon d''intervention', 'livraison', ARRAY['responsable_administratif'], NULL, true, now());
                  END IF;
                  IF NOT EXISTS (SELECT 1 FROM projets.activites WHERE "Code" = 'inspection') THEN
                    a := gen_random_uuid();
                    INSERT INTO projets.activites ("Id","Code","Libelle","Ordre","Actif","Prestation","CreatedAt") VALUES (a, 'inspection', 'Inspection', base + 2, true, true, now());
                    INSERT INTO projets.etapes_activite ("Id","ActiviteId","Ordre","Libelle","Nature","Fonctions","DocumentExige","Actif","CreatedAt") VALUES
                      (gen_random_uuid(), a, 0, 'Visite', 'simple', ARRAY[]::text[], NULL, true, now()),
                      (gen_random_uuid(), a, 1, 'Rapport d''inspection', 'simple', ARRAY[]::text[], 'Rapport d''inspection', true, now()),
                      (gen_random_uuid(), a, 2, 'Bon d''intervention', 'livraison', ARRAY['responsable_administratif'], NULL, true, now());
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DatePrevue",
                schema: "projets",
                table: "dalles");

            migrationBuilder.DropColumn(
                name: "Prestation",
                schema: "projets",
                table: "activites");
        }
    }
}
