namespace Progix.Modules.Projets.Infrastructure;

/// <summary>
/// Reprise de la case « Doubler les ancrages » (décidée le 2026-12-17), jouée une fois par la migration ForcageEtapesEtAncrages :
/// la case est cochée là où le doublement s'appliquait encore d'office, c'est-à-dire sur les dalles qui ont une ancienne ligne groupée
/// de commande usine (sans numéro ni ancrages saisis : 2 ancrages par câble). Ces lignes gardent leurs 2 ancrages par câble :
/// ni les quantités envoyées, ni le stock consommé, ni les montants déjà émis ne changent.
/// </summary>
public static class RepriseDoublementAncrages
{
    public const string Sql = """
        UPDATE projets.dalles d SET "DoublerAncrages" = TRUE
        WHERE EXISTS (
            SELECT 1 FROM projets.commandes_usine c, jsonb_array_elements(COALESCE(c."Lignes"::jsonb, '[]'::jsonb)) l
            WHERE c."DalleId" = d."Id" AND (l ->> 'Numero') IS NULL AND (l ->> 'AncragesSaisis') IS NULL);
        """;
}
