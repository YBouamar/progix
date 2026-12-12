using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Devis.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LignesDevisUnites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Quantite",
                schema: "devis",
                table: "lignes",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Unite",
                schema: "devis",
                table: "lignes",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "m2");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Quantite",
                schema: "devis",
                table: "lignes");

            migrationBuilder.DropColumn(
                name: "Unite",
                schema: "devis",
                table: "lignes");
        }
    }
}
