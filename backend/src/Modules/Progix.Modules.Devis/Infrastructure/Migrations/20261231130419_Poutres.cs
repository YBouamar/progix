using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Devis.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Poutres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CoefficientPoutre",
                schema: "devis",
                table: "pre_executions",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "ParPoutres",
                schema: "devis",
                table: "pre_executions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "CoefficientPoutre",
                schema: "devis",
                table: "parametres",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: false,
                defaultValue: 2.5m);

            migrationBuilder.AddColumn<string>(
                name: "Poutres",
                schema: "devis",
                table: "lignes_pre_execution",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "ParPoutres",
                schema: "devis",
                table: "lignes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Poutres",
                schema: "devis",
                table: "lignes",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<decimal>(
                name: "CoefficientPoutre",
                schema: "devis",
                table: "devis",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "ParPoutres",
                schema: "devis",
                table: "devis",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CoefficientPoutre",
                schema: "devis",
                table: "pre_executions");

            migrationBuilder.DropColumn(
                name: "ParPoutres",
                schema: "devis",
                table: "pre_executions");

            migrationBuilder.DropColumn(
                name: "CoefficientPoutre",
                schema: "devis",
                table: "parametres");

            migrationBuilder.DropColumn(
                name: "Poutres",
                schema: "devis",
                table: "lignes_pre_execution");

            migrationBuilder.DropColumn(
                name: "ParPoutres",
                schema: "devis",
                table: "lignes");

            migrationBuilder.DropColumn(
                name: "Poutres",
                schema: "devis",
                table: "lignes");

            migrationBuilder.DropColumn(
                name: "CoefficientPoutre",
                schema: "devis",
                table: "devis");

            migrationBuilder.DropColumn(
                name: "ParPoutres",
                schema: "devis",
                table: "devis");
        }
    }
}
