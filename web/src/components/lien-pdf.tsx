import { Printer } from "lucide-react";
import { cn } from "@/lib/utils";

/** Lien d'impression d'une pièce sans signature électronique (bon de commande, ordre de fabrication) : le PDF s'ouvre dans un nouvel onglet. */
export function LienPdf({ chemin, children = "Imprimer", className }: { chemin: string; children?: React.ReactNode; className?: string }) {
  return (
    <a href={`/api${chemin}`} target="_blank" rel="noreferrer"
      className={cn("inline-flex items-center gap-2 rounded-lg border border-bordure-forte bg-white px-3.5 py-2 text-[13px] font-semibold hover:bg-fond", className)}>
      <Printer size={15} />{children}
    </a>
  );
}
