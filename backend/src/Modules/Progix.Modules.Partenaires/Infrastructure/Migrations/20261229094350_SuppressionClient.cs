using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Partenaires.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SuppressionClient : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "SuppressionLe",
                schema: "partenaires",
                table: "partenaires",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuppressionMotif",
                schema: "partenaires",
                table: "partenaires",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuppressionPar",
                schema: "partenaires",
                table: "partenaires",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Supprime",
                schema: "partenaires",
                table: "partenaires",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SuppressionLe",
                schema: "partenaires",
                table: "partenaires");

            migrationBuilder.DropColumn(
                name: "SuppressionMotif",
                schema: "partenaires",
                table: "partenaires");

            migrationBuilder.DropColumn(
                name: "SuppressionPar",
                schema: "partenaires",
                table: "partenaires");

            migrationBuilder.DropColumn(
                name: "Supprime",
                schema: "partenaires",
                table: "partenaires");
        }
    }
}
