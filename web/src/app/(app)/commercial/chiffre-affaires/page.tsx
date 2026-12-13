"use client";

import { useEffect, useState } from "react";
import { useAuth } from "@/lib/auth";
import { cn } from "@/lib/utils";
import { Select } from "@/components/ui/input";
import { SOCIETES } from "../commun/libelles";
import { Annuel } from "./annuel";
import { Historique } from "./historique";
import { Previsions } from "./previsions";
import { Realise } from "./realise";
import { Suivi } from "./suivi";
import { MOIS_LONGS, type Periode } from "./types";

const ONGLETS = [
  { code: "realise", label: "CA réalisé", mois: true, direction: false },
  { code: "previsions", label: "Prévisions", mois: true, direction: true },
  { code: "suivi", label: "Suivi", mois: true, direction: true },
  { code: "annuel", label: "CA annuel", mois: false, direction: false },
  { code: "historique", label: "Import historique", mois: false, direction: true },
] as const;
type Onglet = (typeof ONGLETS)[number]["code"];

/**
 * CA commercial HT : réalisé du mois (par client et décade, par commercial, par activité), prévisions et suivi par région, CA annuel par client
 * avec export Excel, et import du CA historique d'avant PROGIX. Le CA n'est plus saisi : il se lit sur les factures et avoirs (décision D1).
 * Un technico-commercial ne voit que le CA qui lui est attribué : les vues par région et l'historique de la société lui sont fermés.
 */
export default function ChiffreAffairesPage() {
  const { user } = useAuth();
  const mien = !!user?.seulementAffectations;
  const aujourdhui = new Date();
  const [actif, setActif] = useState<Onglet>("realise");
  const [annee, setAnnee] = useState(aujourdhui.getFullYear());
  const [mois, setMois] = useState(aujourdhui.getMonth() + 1);
  const [entite, setEntite] = useState("");

  const onglets = ONGLETS.filter((o) => !(mien && o.direction));
  useEffect(() => {
    const voulu = window.location.hash.slice(1);
    if (onglets.some((o) => o.code === voulu)) setActif(voulu as Onglet);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [mien]);
  const choisir = (code: Onglet) => { setActif(code); window.history.replaceState(null, "", `#${code}`); };

  const p: Periode = { annee, mois, entite: user?.entite ?? entite };
  const courant = ONGLETS.find((o) => o.code === actif)!;
  const annees = Array.from({ length: 8 }, (_, i) => aujourdhui.getFullYear() + 1 - i);

  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">CA commercial HT</h1>
          <p className="mt-1 max-w-3xl text-[13px] text-secondaire">
            Factures moins avoirs, post-tension et ventes directes, cessions exclues, attribué à un commercial. {mien && "Vous ne voyez que le CA qui vous est attribué."}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {courant.mois && (
            <Select className="w-auto" aria-label="Mois" value={mois} onChange={(e) => setMois(Number(e.target.value))}>
              {MOIS_LONGS.map((m, i) => <option key={m} value={i + 1}>{m}</option>)}
            </Select>
          )}
          <Select className="w-auto" aria-label={courant.mois ? "Année" : "Dernière année affichée"} value={annee} onChange={(e) => setAnnee(Number(e.target.value))}>
            {annees.map((a) => <option key={a} value={a}>{a}</option>)}
          </Select>
          {!user?.entite && (
            <Select className="w-auto" aria-label="Société" value={entite} onChange={(e) => setEntite(e.target.value)}>
              <option value="">Les deux sociétés</option>
              {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
            </Select>
          )}
        </div>
      </div>

      <div role="tablist" aria-label="Vues du CA commercial" className="mb-5 mt-5 flex gap-6 overflow-x-auto border-b border-bordure">
        {onglets.map((o) => (
          <button key={o.code} id={`onglet-${o.code}`} role="tab" aria-selected={actif === o.code} aria-controls={`panneau-${o.code}`} onClick={() => choisir(o.code)}
            className={cn("-mb-px cursor-pointer whitespace-nowrap border-b-2 pb-2.5 text-[14px] font-semibold",
              actif === o.code ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {o.label}
          </button>
        ))}
      </div>

      <div id={`panneau-${actif}`} role="tabpanel" aria-labelledby={`onglet-${actif}`}>
        {actif === "realise" && <Realise p={p} mien={mien} />}
        {actif === "previsions" && !mien && <Previsions p={p} />}
        {actif === "suivi" && !mien && <Suivi p={p} />}
        {actif === "annuel" && <Annuel p={p} />}
        {actif === "historique" && !mien && <Historique p={p} />}
      </div>
    </div>
  );
}
