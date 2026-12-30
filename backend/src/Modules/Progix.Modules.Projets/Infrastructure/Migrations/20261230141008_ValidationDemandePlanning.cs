using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Projets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ValidationDemandePlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ValideeLe",
                schema: "projets",
                table: "demandes_planning",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ValideePar",
                schema: "projets",
                table: "demandes_planning",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ValideeLe",
                schema: "projets",
                table: "demandes_planning");

            migrationBuilder.DropColumn(
                name: "ValideePar",
                schema: "projets",
                table: "demandes_planning");
        }
    }
}
