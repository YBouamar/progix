using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Progix.Modules.Fichiers.Infrastructure.Migrations
{
    /// <summary>
    /// Pièces de l'étude d'une dalle (2026-12-26) : elles passent dans les « Fichiers de la dalle », où le dessinateur les lit. Rien n'est effacé et le contenu ne bouge pas
    /// (la clé de stockage reste la même) ; fichiers supprimés et dépôts en cours suivent aussi. Le nom dit la nature de la pièce si elle n'y est pas déjà ;
    /// l'extension est gardée. Ni avis ni changement de la validation des fichiers. Rejouable.
    /// </summary>
    public partial class PiecesEtudeVersDalles : Migration
    {
        public const string Reprise = """
            UPDATE fichiers.fichiers f SET "Contexte" = 'dalle',
                "Nom" = CASE WHEN n.label IS NULL OR f."Nom" = '' OR lower(translate(f."Nom", '_-', '  ')) ~ n.motif THEN f."Nom"
                             ELSE n.label || ' - ' || right(f."Nom", 255 - length(n.label) - 3) END
            FROM fichiers.fichiers x LEFT JOIN (VALUES
                ('coffrage', 'Plan de coffrage', 'coffrage'),
                ('fond_plan', 'Fond de plan', 'fond (de )?plan'),
                ('adapt', 'Sortie ADAPT', 'adapt'),
                ('principe', 'Plan de principe', 'principe')) AS n(code, label, motif) ON n.code = x."Categorie"
            WHERE x."Id" = f."Id" AND f."Contexte" = 'etude_dalle';
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Reprise);

        /// <summary>La clé de stockage et la catégorie disent encore quels fichiers étaient des pièces d'étude ; leur nom complété reste.</summary>
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("UPDATE fichiers.fichiers SET \"Contexte\" = 'etude_dalle' WHERE \"Contexte\" = 'dalle' AND \"Cle\" LIKE 'etude_dalle/%';");
    }
}
