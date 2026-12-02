using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Facturation.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ChequeRetourneImpaye : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RetourneImpaye",
                schema: "facturation",
                table: "encaissements",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RetourneLe",
                schema: "facturation",
                table: "encaissements",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RetourneImpaye",
                schema: "facturation",
                table: "encaissements");

            migrationBuilder.DropColumn(
                name: "RetourneLe",
                schema: "facturation",
                table: "encaissements");
        }
    }
}
