"use client";

import { useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, optionsDepuis, OPTIONS_SOCIETES, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Field, Input } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatDH, formatNombre } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Erreur, Indicateur, TH, THEAD } from "./commun";
import { libelleMode, type Reglement, type VueReglements } from "./types";

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;

/** Règlements des clients sur une période (sept jours par défaut, un an au plus). Les effets reçus de la post-tension ne comptent pas dans le recouvré : pas encore encaissés. */
export function Reglements({ entite }: { entite: string }) {
  const fin = new Date();
  const debut = new Date(); debut.setDate(debut.getDate() - 6);
  const [du, setDu] = useState(iso(debut));
  const [au, setAu] = useState(iso(fin));
  const [vue, setVue] = useState<VueReglements | null>(null);
  const [erreur, setErreur] = useState("");
  // Filtres par colonne (décidé le 2026-12-17), sur la période chargée ; clés « reg... » propres à cet onglet.
  const colonnes = useMemo<ColonneFiltre<Reglement>[]>(() => [
    { cle: "regClient", libelle: "Client", type: "texte", valeur: (r) => r.client },
    { cle: "regDate", libelle: "Date", type: "date", valeur: (r) => r.date },
    { cle: "regMode", libelle: "Mode", type: "choix", options: optionsDepuis(vue?.items, (r) => r.mode, (r) => libelleMode(r.mode)), valeur: (r) => r.mode },
    { cle: "regSociete", libelle: "Société", type: "choix", options: OPTIONS_SOCIETES, valeur: (r) => r.entite },
    { cle: "regMontant", libelle: "Montant", type: "nombre", valeur: (r) => r.montant },
    { cle: "regEffet", libelle: "Effet reçu (hors recouvré)", type: "booleen", valeur: (r) => !r.compteDansRecouvre },
  ], [vue]);
  const barre = useFiltres(colonnes);
  const lignes = useMemo(() => filtrerLignes(vue?.items, barre), [vue, barre]);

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
      <BarreFiltres filtres={barre} className="mb-0" />
      <Erreur message={erreur} />
      {!vue ? (erreur ? null : <AttenteFiche />) : (
        <>
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <Indicateur label="Recouvré" valeur={formatDH(vue.recouvre)} aide={`du ${formatDate(vue.du)} au ${formatDate(vue.au)}`} />
            <Indicateur label="Effets reçus" valeur={formatDH(vue.effetsRecus)} aide="pas encore encaissés, hors recouvré" />
            <Indicateur label="Règlements" valeur={String(vue.items.length)} />
          </div>
          {lignes.length === 0 ? (
            <p className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">{vue.items.length > 0 ? "Aucun règlement ne correspond aux filtres." : "Aucun règlement sur cette période."}</p>
          ) : (
            <div className="overflow-auto rounded-xl border border-bordure bg-white">
              <table className="tableau-cartes w-full min-w-[720px] text-left text-[13px]">
                <thead className={THEAD}>
                  <tr><th className={TH}>Client</th><th className={TH}>Date</th><th className={TH}>Mode</th><th className={TH}>Société</th><th className={`${TH} text-right`}>Montant</th><th className={TH} /></tr>
                </thead>
                <tbody>
                  {lignes.map((r) => (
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
