"use client";

import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { formatDate } from "@/lib/utils";

/** Date du jour au format AAAA-MM-JJ, heure locale. */
export const aujourdhui = () => new Date().toLocaleDateString("fr-CA");

/**
 * Date de lancement saisie au moment d'une affectation (planification, décidée le 2026-12-14) : aujourd'hui par défaut.
 * Le délai moyen de la charge se compte de cette date à la remise.
 */
export function ChampLancement({ valeur, onChange, className = "" }: { valeur: string; onChange: (v: string) => void; className?: string }) {
  return (
    <label className={`flex items-center gap-2 text-[12px] text-secondaire ${className}`}>
      Lancement
      <Input type="date" className="h-9 w-40 text-[13px]" value={valeur} required aria-label="Date de lancement"
        onChange={(e) => onChange(e.target.value || aujourdhui())} />
    </label>
  );
}

/** Date de lancement d'une affectation, affichée, et modifiable ensuite quand `modifiable` est vrai. */
export function Lancement({ date, modifiable, onEnregistrer }: { date: string | null | undefined; modifiable: boolean; onEnregistrer: (date: string) => Promise<void> | void }) {
  const [edition, setEdition] = useState<string | null>(null);
  if (edition !== null) return (
    <span className="inline-flex items-center gap-1">
      <Input type="date" className="h-8 w-36 text-[12px]" value={edition} aria-label="Date de lancement" onChange={(e) => setEdition(e.target.value)} />
      <Button size="sm" variant="outline" disabled={!edition} onClick={async () => { await onEnregistrer(edition); setEdition(null); }}>OK</Button>
      <Button size="sm" variant="ghost" onClick={() => setEdition(null)}>Annuler</Button>
    </span>
  );
  return (
    <span className="inline-flex items-center gap-1">
      {date ? `lancé le ${formatDate(date)}` : "lancement non renseigné"}
      {modifiable && (
        <button type="button" className="text-marine underline-offset-2 hover:underline" aria-label="Modifier la date de lancement"
          onClick={() => setEdition(date ?? aujourdhui())}>modifier</button>
      )}
    </span>
  );
}
