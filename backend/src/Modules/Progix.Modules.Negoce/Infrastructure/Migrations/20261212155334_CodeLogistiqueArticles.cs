using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Negoce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CodeLogistiqueArticles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CodeLogistique",
                schema: "negoce",
                table: "articles",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_articles_CodeLogistique",
                schema: "negoce",
                table: "articles",
                column: "CodeLogistique",
                unique: true,
                filter: "\"CodeLogistique\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_articles_CodeLogistique",
                schema: "negoce",
                table: "articles");

            migrationBuilder.DropColumn(
                name: "CodeLogistique",
                schema: "negoce",
                table: "articles");
        }
    }
}
