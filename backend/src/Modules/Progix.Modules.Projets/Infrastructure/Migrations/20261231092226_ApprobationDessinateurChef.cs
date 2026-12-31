using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ApprobationDessinateurChef : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RapportId",
                schema: "projets",
                table: "etapes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Niveau",
                schema: "projets",
                table: "controles_plans",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "ingenieur");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RapportId",
                schema: "projets",
                table: "etapes");

            migrationBuilder.DropColumn(
                name: "Niveau",
                schema: "projets",
                table: "controles_plans");
        }
    }
}
