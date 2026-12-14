using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Facturation.Infrastructure.Migrations
{
    /// <summary>
    /// Couleur de départ de BECOMAR passée de Bordeaux à Graphite (Yassine, 2026-12-14). Migration de données seule :
    /// BBR ne change que s'il est encore en Bordeaux, un autre modèle déjà choisi dans sa fiche est gardé.
    /// </summary>
    public partial class BecomarGraphite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE facturation.entites SET \"Theme\" = 'graphite' WHERE \"Code\" = 'BBR' AND \"Theme\" = 'bordeaux';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE facturation.entites SET \"Theme\" = 'bordeaux' WHERE \"Code\" = 'BBR' AND \"Theme\" = 'graphite';");
        }
    }
}
