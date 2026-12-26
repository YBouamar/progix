using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Devis.Infrastructure.Migrations
{
    /// <summary>
    /// Un seul ingénieur par projet (2026-12-26) : les devis en brouillon reprennent l'ingénieur d'étude du projet, relecture gardée, sans avis ; les autres devis gardent le leur.
    /// L'ingénieur remplacé reste écrit dans l'historique du devis. Le module Projets, qui migre avant celui-ci, vient de donner leur ingénieur d'étude aux projets. Rejouable.
    /// </summary>
    public partial class IngenieurEtudeDesBrouillons : Migration
    {
        public const string Reprise = """
            DO $$
            BEGIN
                IF to_regclass('projets.affectations') IS NOT NULL THEN
                    INSERT INTO devis.evenements ("Id", "DevisId", "Quoi", "Qui", "CreatedAt")
                    SELECT gen_random_uuid(), d."Id", left('Ingénieur d''étude du projet : ' || a."UserNom" || COALESCE(' (auparavant ' || NULLIF(d."IngenieurNom", '') || ')', ''), 500), 'Reprise', now()
                    FROM devis.devis d JOIN projets.affectations a ON a."ProjetId" = d."ProjetId" AND a."Fonction" = 'ingenieur_etude' AND a."Fin" IS NULL
                    WHERE d."Etat" = 'brouillon' AND d."IngenieurId" IS DISTINCT FROM a."UserId";
                    UPDATE devis.devis d SET "IngenieurId" = a."UserId", "IngenieurNom" = a."UserNom"
                    FROM projets.affectations a
                    WHERE a."ProjetId" = d."ProjetId" AND a."Fonction" = 'ingenieur_etude' AND a."Fin" IS NULL AND d."Etat" = 'brouillon' AND d."IngenieurId" IS DISTINCT FROM a."UserId";
                END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Reprise);

        /// <summary>Rien à défaire : l'ingénieur remplacé se lit dans l'historique du devis.</summary>
        protected override void Down(MigrationBuilder migrationBuilder) { }
    }
}
