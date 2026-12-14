import { cn } from "@/lib/utils";

const TONS = {
  neutre: "bg-neutre-fond text-neutre-texte",
  orange: "bg-orange-fond text-orange-texte",
  vert: "bg-vert-fond text-vert-texte",
  rouge: "bg-rouge-fond text-rouge-texte",
  violet: "bg-violet-fond text-violet-texte",
} as const;

/** Variante pleine (statut d'un projet) : fond foncé, texte blanc, contraste d'au moins 4,5:1. Les fonds reprennent les couleurs de texte des tons clairs. */
const PLEINS = {
  neutre: "bg-neutre-texte text-white",
  orange: "bg-orange-texte text-white",
  vert: "bg-vert-texte text-white",
  rouge: "bg-rouge-texte text-white",
  violet: "bg-violet-texte text-white",
} as const;

export function Badge({ ton = "neutre", plein = false, className, children }: {
  ton?: keyof typeof TONS; plein?: boolean; className?: string; children: React.ReactNode;
}) {
  return (
    <span className={cn("inline-flex items-center rounded-full px-2.5 py-0.5 text-[12px] font-semibold", (plein ? PLEINS : TONS)[ton], className)}>
      {children}
    </span>
  );
}
