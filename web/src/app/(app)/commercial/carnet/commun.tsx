import { cn } from "@/lib/utils";

/** Indicateur chiffré du carnet. */
export function Indicateur({ label, valeur, aide, alerte }: { label: string; valeur: string; aide?: string; alerte?: boolean }) {
  return (
    <div className="rounded-xl border border-bordure bg-white px-4 py-3">
      <div className="text-[12px] text-secondaire">{label}</div>
      <div className={cn("font-display text-xl font-bold", alerte && "text-rouge-texte")}>{valeur}</div>
      {aide && <div className="text-[11px] text-attenue">{aide}</div>}
    </div>
  );
}

export function Erreur({ message }: { message: string }) {
  return message ? <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{message}</div> : null;
}

export const TH = "px-3 py-2 font-semibold";
export const THEAD = "sticky top-0 border-b border-bordure bg-fond text-[11px] text-secondaire";
