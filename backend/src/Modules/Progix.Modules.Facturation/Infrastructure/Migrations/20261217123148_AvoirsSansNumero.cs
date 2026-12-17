using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Facturation.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AvoirsSansNumero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NumeroteLe",
                schema: "facturation",
                table: "avoirs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumerotePar",
                schema: "facturation",
                table: "avoirs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceInterne",
                schema: "facturation",
                table: "avoirs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SansNumero",
                schema: "facturation",
                table: "avoirs",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NumeroteLe",
                schema: "facturation",
                table: "avoirs");

            migrationBuilder.DropColumn(
                name: "NumerotePar",
                schema: "facturation",
                table: "avoirs");

            migrationBuilder.DropColumn(
                name: "ReferenceInterne",
                schema: "facturation",
                table: "avoirs");

            migrationBuilder.DropColumn(
                name: "SansNumero",
                schema: "facturation",
                table: "avoirs");
        }
    }
}
