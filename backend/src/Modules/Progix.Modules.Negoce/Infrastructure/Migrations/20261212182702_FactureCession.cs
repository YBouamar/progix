using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FactureCession : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CessionFactureId",
                schema: "negoce",
                table: "factures_fournisseur",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_factures_fournisseur_CessionFactureId",
                schema: "negoce",
                table: "factures_fournisseur",
                column: "CessionFactureId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_factures_fournisseur_CessionFactureId",
                schema: "negoce",
                table: "factures_fournisseur");

            migrationBuilder.DropColumn(
                name: "CessionFactureId",
                schema: "negoce",
                table: "factures_fournisseur");
        }
    }
}
