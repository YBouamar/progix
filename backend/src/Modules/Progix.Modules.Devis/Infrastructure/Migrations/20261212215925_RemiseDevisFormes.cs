using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Devis.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemiseDevisFormes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RemiseType",
                schema: "devis",
                table: "devis",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "m2");

            migrationBuilder.AddColumn<decimal>(
                name: "RemiseValeur",
                schema: "devis",
                table: "devis",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RemiseType",
                schema: "devis",
                table: "devis");

            migrationBuilder.DropColumn(
                name: "RemiseValeur",
                schema: "devis",
                table: "devis");
        }
    }
}
