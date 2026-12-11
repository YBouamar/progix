using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FonctionsDynamiques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AccesComplet",
                schema: "identity",
                table: "roles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "DroitsInitialises",
                schema: "identity",
                table: "roles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PageArrivee",
                schema: "identity",
                table: "roles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "Qualites",
                schema: "identity",
                table: "roles",
                type: "text[]",
                nullable: false,
                // Les fonctions existantes partent sans qualité : la reprise des droits les renseigne au démarrage.
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.AddColumn<bool>(
                name: "SeulementAffectations",
                schema: "identity",
                table: "roles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "droits",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Fonctionnalite = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Niveau = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_droits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_droits_roles_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "identity",
                        principalTable: "roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_droits_RoleId_Fonctionnalite",
                schema: "identity",
                table: "droits",
                columns: new[] { "RoleId", "Fonctionnalite" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "droits",
                schema: "identity");

            migrationBuilder.DropColumn(
                name: "AccesComplet",
                schema: "identity",
                table: "roles");

            migrationBuilder.DropColumn(
                name: "DroitsInitialises",
                schema: "identity",
                table: "roles");

            migrationBuilder.DropColumn(
                name: "PageArrivee",
                schema: "identity",
                table: "roles");

            migrationBuilder.DropColumn(
                name: "Qualites",
                schema: "identity",
                table: "roles");

            migrationBuilder.DropColumn(
                name: "SeulementAffectations",
                schema: "identity",
                table: "roles");
        }
    }
}
