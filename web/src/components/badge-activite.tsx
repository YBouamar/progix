"use client";

import { cn } from "@/lib/utils";
import { libelleActivite, useActivites, type ActiviteResume } from "@/lib/activites";

/** Classes complètes (Tailwind ne lit pas les noms construits) ; teintes définies dans globals.css. */
const TEINTES = {
  bleu: "bg-type-bleu-fond text-type-bleu-texte",
  sarcelle: "bg-type-sarcelle-fond text-type-sarcelle-texte",
  rose: "bg-type-rose-fond text-type-rose-texte",
  ciel: "bg-type-ciel-fond text-type-ciel-texte",
  brun: "bg-type-brun-fond text-type-brun-texte",
  ardoise: "bg-type-ardoise-fond text-type-ardoise-texte",
  citron: "bg-type-citron-fond text-type-citron-texte",
  prune: "bg-type-prune-fond text-type-prune-texte",
  olive: "bg-type-olive-fond text-type-olive-texte",
} as const;

/** Couleur fixe par activité connue. */
const PAR_CODE: Record<string, keyof typeof TEINTES> = {
  post_tension: "bleu",
  dalles_alveolees: "sarcelle",
  plancher_reticule: "rose",
  charpente_beton: "ciel",
  renforcement: "brun",
  reparation: "ardoise",
  inspection: "citron",
};

/** Activité ajoutée dans le paramétrage : teinte stable déduite du code (le bleu reste réservé à la post-tension). */
const AUTRES: (keyof typeof TEINTES)[] = ["prune", "olive", "sarcelle", "rose", "ciel", "brun", "ardoise", "citron"];

export function teinteActivite(code: string): keyof typeof TEINTES {
  if (PAR_CODE[code]) return PAR_CODE[code];
  let h = 0;
  for (let i = 0; i < code.length; i++) h = (h * 31 + code.charCodeAt(i)) >>> 0;
  return AUTRES[h % AUTRES.length];
}

/** Type du projet (son activité), en badge à angles peu arrondis pour ne pas se confondre avec le statut. */
export function BadgeActivite({ code, activites, className }: { code: string; activites: ActiviteResume[]; className?: string }) {
  return (
    <span className={cn("inline-flex items-center whitespace-nowrap rounded-md px-2.5 py-0.5 text-[12px] font-semibold", TEINTES[teinteActivite(code)], className)}>
      {libelleActivite(activites, code)}
    </span>
  );
}

/** Titre d'une page propre à une activité (décidé le 2026-12-14) : le titre, puis le badge du type, une fois les activités lues. */
export function TitreActivite({ code, titre, aide }: { code: string; titre: string; aide?: string }) {
  const activites = useActivites();
  return (
    <div className="mb-4">
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="font-display text-[20px] font-bold leading-tight">{titre}</h2>
        {activites.length > 0 && <BadgeActivite code={code} activites={activites} />}
      </div>
      {aide && <p className="mt-0.5 text-[13px] text-secondaire">{aide}</p>}
    </div>
  );
}
