using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Facturation.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Poutres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ParPoutres",
                schema: "facturation",
                table: "factures",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ParPoutres",
                schema: "facturation",
                table: "bons_livraison",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ParPoutres",
                schema: "facturation",
                table: "factures");

            migrationBuilder.DropColumn(
                name: "ParPoutres",
                schema: "facturation",
                table: "bons_livraison");
        }
    }
}
