using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RetourImpayeVente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RetourneImpaye",
                schema: "negoce",
                table: "paiements_client",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RetourneLe",
                schema: "negoce",
                table: "paiements_client",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RetourneImpaye",
                schema: "negoce",
                table: "paiements_client");

            migrationBuilder.DropColumn(
                name: "RetourneLe",
                schema: "negoce",
                table: "paiements_client");
        }
    }
}
