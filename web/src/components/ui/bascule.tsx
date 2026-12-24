import { cn } from "@/lib/utils";

/** Choix entre quelques affichages, en boutons accolés. */
export function Bascule<T extends string>({ label, valeur, options, onChange }: {
  label: string; valeur: T | null; options: { code: T; label: string; icone?: React.ReactNode }[]; onChange: (v: T) => void;
}) {
  return (
    <div className="inline-flex rounded-lg border border-bordure-forte bg-white p-0.5" role="group" aria-label={label}>
      {options.map((o) => (
        <button key={o.code} type="button" aria-pressed={valeur === o.code} onClick={() => onChange(o.code)}
          className={cn("flex min-h-9 cursor-pointer items-center gap-1.5 rounded-md px-3 text-[13px] font-semibold", valeur === o.code ? "bg-marine text-white" : "text-secondaire hover:text-texte")}>
          {o.icone}{o.label}
        </button>
      ))}
    </div>
  );
}
