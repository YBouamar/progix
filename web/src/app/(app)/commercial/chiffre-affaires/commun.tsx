import { cn } from "@/lib/utils";

/** Carte titrée des écrans du CA. */
export function Carte({ titre, aide, children, className }: { titre: string; aide?: string; children: React.ReactNode; className?: string }) {
  return (
    <section className={cn("rounded-xl border border-bordure bg-white p-4 sm:p-5", className)}>
      <h3 className="font-display text-[16px] font-bold">{titre}</h3>
      {aide ? <p className="mb-3 mt-0.5 text-[12px] text-secondaire">{aide}</p> : <div className="mb-3" />}
      {children}
    </section>
  );
}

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

/** En-tête de colonne numérique, aligné à droite. */
export const TH = "px-3 py-2 font-semibold";
export const THEAD = "sticky top-0 border-b border-bordure bg-fond text-[11px] text-secondaire";
