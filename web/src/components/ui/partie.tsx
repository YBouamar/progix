"use client";

import { useEffect, useId } from "react";
import { ChevronDown, ChevronsDownUp, ChevronsUpDown } from "lucide-react";
import { usePartie, useToutesParties } from "@/lib/parties";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";

/**
 * Partie d'un onglet qui se plie et se déplie par son titre (2026-12-24). Pliée, elle garde son compteur et ses alertes ; son contenu reste
 * en place, caché : une saisie en cours n'est pas perdue.
 */
export function Partie({ code, titre, nb, badges, aide, actions, simple, className, corps, children }: {
  /** Identifiant stable, « onglet/partie » : le choix de l'appareil y est attaché. */
  code: string; titre: React.ReactNode; nb?: number | string;
  /** Alertes et états, visibles même pliée. */
  badges?: React.ReactNode; aide?: React.ReactNode; actions?: React.ReactNode;
  /** Dans une autre partie : ni cadre ni marges. */
  simple?: boolean; className?: string; corps?: string; children: React.ReactNode;
}) {
  const { ouvert, basculer, monter } = usePartie(code);
  const id = useId();
  useEffect(() => monter(), [monter]);
  const Titre = simple ? "h4" : "h3";
  return (
    <section data-partie={code} className={cn(!simple && "mt-5 rounded-xl border border-bordure bg-white", className)}>
      <div className={cn("flex flex-wrap items-center gap-x-3 gap-y-2", !simple && "px-4 py-3.5 md:px-6")}>
        <Titre className="text-[15px] font-bold">
          <button type="button" aria-expanded={ouvert} aria-controls={id} onClick={basculer} className="-ml-1.5 flex min-h-9 cursor-pointer items-center gap-2 rounded-lg px-1.5 text-left hover:text-marine max-md:min-h-11">
            <ChevronDown size={17} aria-hidden className={cn("shrink-0 text-secondaire transition-transform", !ouvert && "-rotate-90")} />
            <span>{titre}{nb !== undefined && nb !== "" && <span className="ml-2 font-display text-attenue">{nb}</span>}</span>
          </button>
        </Titre>
        {badges && <span className="flex flex-wrap items-center gap-1.5">{badges}</span>}
        {actions && ouvert && <div className="ml-auto flex flex-wrap items-center gap-2 max-md:ml-0 max-md:w-full max-md:[&>button]:h-11 max-md:[&>button]:flex-1">{actions}</div>}
      </div>
      <div id={id} hidden={!ouvert}>
        {aide && <p className={cn("text-[13px] text-secondaire", simple ? "mt-0.5" : "px-4 pb-4 md:px-6")}>{aide}</p>}
        <div className={corps}>{children}</div>
      </div>
    </section>
  );
}

/** « Tout plier » ou « Tout déplier » les parties de l'onglet ouvert, dès qu'il en a deux. */
export function PlierTout() {
  const { nombre, ouvertes, tout } = useToutesParties();
  if (nombre < 2) return null;
  return (
    <div className="-mb-2 mt-3 flex justify-end">
      {ouvertes > 0
        ? <Button variant="ghost" size="sm" className="max-md:h-11" onClick={() => tout(true)}><ChevronsDownUp size={15} />Tout plier</Button>
        : <Button variant="ghost" size="sm" className="max-md:h-11" onClick={() => tout(false)}><ChevronsUpDown size={15} />Tout déplier</Button>}
    </div>
  );
}
