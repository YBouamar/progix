"use client";

import { useEffect, useRef, useState } from "react";
import { X } from "lucide-react";
import { api } from "@/lib/api";
import { Input } from "@/components/ui/input";
import type { ProjetChoix } from "./types";

/** Recherche d'un projet parmi ceux que la personne peut consulter. */
export function ProjetCombo({ valeur, onChange, invalid }: { valeur: ProjetChoix | null; onChange: (p: ProjetChoix | null) => void; invalid?: boolean }) {
  const [texte, setTexte] = useState("");
  const [ouvert, setOuvert] = useState(false);
  const [options, setOptions] = useState<ProjetChoix[] | null>(null);
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!ouvert) return;
    let actuel = true;
    const t = setTimeout(() => {
      api<ProjetChoix[]>(`/taches/projets?q=${encodeURIComponent(texte.trim())}`).then((r) => { if (actuel) setOptions(r); }).catch(() => { if (actuel) setOptions([]); });
    }, 200);
    return () => { actuel = false; clearTimeout(t); };
  }, [texte, ouvert]);
  useEffect(() => {
    const clic = (e: MouseEvent) => { if (!ref.current?.contains(e.target as Node)) setOuvert(false); };
    document.addEventListener("mousedown", clic);
    return () => document.removeEventListener("mousedown", clic);
  }, []);

  if (valeur) {
    return (
      <div className="flex min-h-10 items-center gap-2 rounded-lg border border-bordure-forte bg-white pl-3 pr-1">
        <span className="min-w-0 flex-1 truncate text-sm"><span className="font-display font-semibold">{valeur.code}</span> {valeur.libelle}</span>
        <button type="button" aria-label="Retirer le projet" onClick={() => { onChange(null); setTexte(""); }} className="cursor-pointer rounded-lg p-2 text-secondaire hover:bg-neutre-fond hover:text-texte"><X size={15} /></button>
      </div>
    );
  }
  return (
    <div ref={ref} className="relative">
      <Input value={texte} aria-label="Projet" aria-invalid={invalid} placeholder="Code ou libellé" autoComplete="off"
        onFocus={() => setOuvert(true)} onBlur={() => setOuvert(false)} onChange={(e) => { setTexte(e.target.value); setOuvert(true); }} />
      {ouvert && options && (
        <ul className="absolute z-20 mt-1 max-h-64 w-full overflow-y-auto rounded-lg border border-bordure-forte bg-white py-1 shadow-lg">
          {options.map((o) => (
            <li key={o.id}>
              <button type="button" onMouseDown={(e) => { e.preventDefault(); onChange(o); setOuvert(false); }} className="block w-full cursor-pointer px-3 py-2 text-left hover:bg-fond">
                <span className="block font-display text-[12px] text-secondaire">{o.code}</span>
                <span className="block truncate font-semibold">{o.libelle}</span>
              </button>
            </li>
          ))}
          {options.length === 0 && <li className="px-3 py-2 text-[13px] text-secondaire">Aucun projet ne correspond.</li>}
        </ul>
      )}
    </div>
  );
}
