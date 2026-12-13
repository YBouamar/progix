"use client";

import { useEffect, useState } from "react";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Field, Input } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatDH, formatNombre } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Erreur, Indicateur, TH, THEAD } from "./commun";
import { libelleMode, type VueReglements } from "./types";

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;

/** Règlements des clients sur une période (sept jours par défaut, un an au plus). Les effets reçus de la post-tension ne comptent pas dans le recouvré : pas encore encaissés. */
export function Reglements({ entite }: { entite: string }) {
  const fin = new Date();
  const debut = new Date(); debut.setDate(debut.getDate() - 6);
  const [du, setDu] = useState(iso(debut));
  const [au, setAu] = useState(iso(fin));
  const [vue, setVue] = useState<VueReglements | null>(null);
  const [erreur, setErreur] = useState("");

  useEffect(() => {
    if (!du || !au) return;
    let annule = false;
    const q = new URLSearchParams({ du, au });
    if (entite) q.set("entite", entite);
    setVue(null);
    api<VueReglements>(`/commercial/recouvrement/reglements?${q}`).then((v) => { if (!annule) { setVue(v); setErreur(""); } })
      .catch((e) => { if (!annule) setErreur(e instanceof ApiError ? e.message : "Les règlements n'ont pas pu être chargés."); });
    return () => { annule = true; };
  }, [du, au, entite]);

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-end gap-3">
        <Field label="Du"><Input type="date" className="w-auto" value={du} max={au} onChange={(e) => setDu(e.target.value)} /></Field>
        <Field label="Au"><Input type="date" className="w-auto" value={au} min={du} onChange={(e) => setAu(e.target.value)} /></Field>
      </div>
      <Erreur message={erreur} />
      {!vue ? (erreur ? null : <AttenteFiche />) : (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <Indicateur label="Recouvré" valeur={formatDH(vue.recouvre)} aide={`du ${formatDate(vue.du)} au ${formatDate(vue.au)}`} />
            <Indicateur label="Effets reçus" valeur={formatDH(vue.effetsRecus)} aide="pas encore encaissés, hors recouvré" />
            <Indicateur label="Règlements" valeur={String(vue.items.length)} />
          </div>
          {vue.items.length === 0 ? (
            <p className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">Aucun règlement sur cette période.</p>
          ) : (
            <div className="overflow-auto rounded-xl border border-bordure bg-white">
              <table className="tableau-cartes w-full min-w-[720px] text-left text-[13px]">
                <thead className={THEAD}>
                  <tr><th className={TH}>Client</th><th className={TH}>Date</th><th className={TH}>Mode</th><th className={TH}>Société</th><th className={`${TH} text-right`}>Montant</th><th className={TH} /></tr>
                </thead>
                <tbody>
                  {vue.items.map((r) => (
                    <tr key={`${r.source}|${r.id}`} className="border-b border-bordure last:border-0">
                      <td className="px-3 py-2 font-semibold">{r.client}</td>
                      <td className="px-3 py-2" data-label="Date">{formatDate(r.date)}</td>
                      <td className="px-3 py-2" data-label="Mode">{libelleMode(r.mode)}</td>
                      <td className="px-3 py-2 text-secondaire" data-label="Société">{SOCIETES[r.entite] ?? r.entite}</td>
                      <td className="px-3 py-2 text-right font-display font-semibold" data-label="Montant">{formatNombre(r.montant)}</td>
                      <td className="px-3 py-2 text-right" data-label="">{!r.compteDansRecouvre && <Badge ton="orange">Effet reçu</Badge>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </div>
  );
}
