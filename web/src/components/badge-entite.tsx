"use client";

import { cn } from "@/lib/utils";
import { useCouleursEntite, type Couleurs } from "@/lib/themes-entite";

/**
 * Société d'une pièce (APT, BBR) dans sa couleur (décidé le 2026-12-14). Badge contour sur fond blanc, pastille pleine devant :
 * il ne se confond ni avec le type (fond clair, angles peu arrondis) ni avec le statut (pilule pleine foncée).
 * `long` affiche le nom de la société après son code ; `apercu` impose des couleurs (aperçu d'un modèle pas encore enregistré).
 */
export function BadgeEntite({ entite, long = false, apercu, className }: { entite: string | null | undefined; long?: boolean; apercu?: Couleurs; className?: string }) {
  const enregistrees = useCouleursEntite(entite);
  const c = apercu ?? enregistrees;
  if (!entite) return null;
  return (
    <span title={c.libelle} style={{ color: c.fonce, borderColor: c.fonce }}
      className={cn("inline-flex items-center gap-1.5 whitespace-nowrap rounded-full border-[1.5px] bg-white px-2 py-px font-display text-[12px] font-bold leading-[18px]", className)}>
      <span aria-hidden className="h-[7px] w-[7px] shrink-0 rounded-full" style={{ backgroundColor: c.fonce }} />
      {entite}{long && c.libelle && c.libelle !== entite && <span className="font-sans font-semibold">· {c.libelle}</span>}
    </span>
  );
}
