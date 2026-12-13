import type { Coordonnee } from "./types";

/**
 * Téléphone ou courriel d'un client, d'un contact, d'un prescripteur ou d'un décideur. Le masquage est fait par le serveur :
 * l'écran affiche seulement « Masqué » quand une valeur existe sans être lisible, et un tiret quand elle est vide.
 */
export function AffichageCoordonnee({ c, lien }: { c: Coordonnee; lien?: "tel" | "mailto" }) {
  if (c.masquee) return <span className="text-attenue italic">Masqué</span>;
  if (!c.valeur) return <span className="text-attenue">-</span>;
  return lien ? <a href={`${lien}:${c.valeur}`} className="underline-offset-2 hover:underline">{c.valeur}</a> : <span>{c.valeur}</span>;
}
