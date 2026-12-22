using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Devis.Infrastructure.Migrations
{
    /// <summary>
    /// Plus de comparaison du devis à la commande usine (décidé le 2026-12-22) : les écarts actifs relevés sur elle, seule ou mêlée à la pré-exécution,
    /// se ferment. Les lignes et leurs motifs restent pour l'historique ; un écart de pré-exécution encore vrai est relevé de nouveau à la prochaine lecture.
    /// </summary>
    public partial class FermetureEcartsCommandeUsine : Migration
    {
        public const string Fermeture = """
            UPDATE devis.ecarts_execution SET "Actif" = false, "UpdatedAt" = now() WHERE "Actif" AND "Source" IN ('commande_usine', 'mixte');
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Fermeture);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rien à défaire : la fermeture ne garde pas trace des écarts qui étaient ouverts.
        }
    }
}
