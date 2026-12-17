"use client";

import { Suspense, useEffect, useState } from "react";
import { Select } from "@/components/ui/input";
import { api } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { cn } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Balance } from "./balance";
import { Impayes } from "./impayes";
import { Reglements } from "./reglements";
import { Relance } from "./relance";

const ONGLETS = [
  { code: "balance", label: "Balance âgée" },
  { code: "impayes", label: "Impayés" },
  { code: "reglements", label: "Règlements" },
] as const;
type Onglet = (typeof ONGLETS)[number]["code"];

/**
 * Recouvrement : balance âgée par tranche (échu, impayés et effets en « dont »), retours impayés avec commentaire de suivi, règlements d'une période,
 * et fiche de relance d'un client (ouverte depuis la balance). Un technico-commercial ne voit que ses clients ; un compte limité, sa société.
 */

export default function RecouvrementPage() {
  return <Suspense fallback={null}><Recouvrement /></Suspense>;
}

function Recouvrement() {
  const { user } = useAuth();
  const [actif, setActif] = useState<Onglet>("balance");
  const [entite, setEntite] = useState("");
  const [relance, setRelance] = useState<{ partenaireId: string; entite: string } | null>(null);
  const [tranches, setTranches] = useState<{ code: string; libelle: string }[]>([]);
  const societe = user?.entite ?? entite;

  useEffect(() => {
    const voulu = window.location.hash.slice(1);
    if (ONGLETS.some((o) => o.code === voulu)) setActif(voulu as Onglet);
  }, []);
  // Libellés des tranches, repris de la balance pour la fiche de relance.
  useEffect(() => { api<{ tranches: { code: string; libelle: string }[] }>("/commercial/recouvrement").then((v) => setTranches(v.tranches)).catch(() => setTranches([])); }, []);
  const choisir = (code: Onglet) => { setActif(code); window.history.replaceState(null, "", `#${code}`); };

  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">Recouvrement</h1>
          <p className="mt-1 max-w-3xl text-[13px] text-secondaire">Créances clients TTC, post-tension et ventes directes, cessions exclues. Alerte de plafond de crédit par société.</p>
        </div>
        {!user?.entite && (
          <Select className="w-auto" aria-label="Société" value={entite} onChange={(e) => setEntite(e.target.value)}>
            <option value="">Les deux sociétés</option>
            {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
          </Select>
        )}
      </div>

      <div role="tablist" aria-label="Vues du recouvrement" className="mb-5 mt-5 flex gap-6 overflow-x-auto border-b border-bordure">
        {ONGLETS.map((o) => (
          <button key={o.code} id={`onglet-${o.code}`} role="tab" aria-selected={actif === o.code} aria-controls={`panneau-${o.code}`} onClick={() => choisir(o.code)}
            className={cn("-mb-px cursor-pointer whitespace-nowrap border-b-2 pb-2.5 text-[14px] font-semibold",
              actif === o.code ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {o.label}
          </button>
        ))}
      </div>

      <div id={`panneau-${actif}`} role="tabpanel" aria-labelledby={`onglet-${actif}`}>
        {actif === "balance" && <Balance entite={societe} ouvrir={(partenaireId, e) => setRelance({ partenaireId, entite: e })} />}
        {actif === "impayes" && <Impayes entite={societe} />}
        {actif === "reglements" && <Reglements entite={societe} />}
      </div>
      {relance && <Relance partenaireId={relance.partenaireId} entite={societe} tranches={tranches} onFerme={() => setRelance(null)} />}
    </div>
  );
}
