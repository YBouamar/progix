"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Sheet } from "@/components/ui/sheet";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatDH, formatNombre } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Erreur, Indicateur, sansZero, TH, THEAD } from "./commun";
import { libelleMode, TYPES_PIECE, type VueRelance } from "./types";

/** Fiche de relance d'un client : solde par société avec plafond, pièces ouvertes (âge, échéance, retard) et retours impayés. */
export function Relance({ partenaireId, entite, tranches, onFerme }: { partenaireId: string; entite: string; tranches: { code: string; libelle: string }[]; onFerme: () => void }) {
  const [vue, setVue] = useState<VueRelance | null>(null);
  const [erreur, setErreur] = useState("");

  useEffect(() => {
    const q = new URLSearchParams();
    if (entite) q.set("entite", entite);
    api<VueRelance>(`/commercial/recouvrement/clients/${partenaireId}?${q}`).then(setVue)
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "La fiche de relance n'a pas pu être chargée."));
  }, [partenaireId, entite]);

  const libelleTranche = (code: string | null) => tranches.find((t) => t.code === code)?.libelle ?? "";

  return (
    <Sheet large open onOpenChange={(o) => !o && onFerme()} title={vue ? `Relance : ${vue.client}` : "Fiche de relance"} description="Pièces ouvertes du client, TTC.">
      <Erreur message={erreur} />
      {!vue ? (erreur ? null : <AttenteFiche />) : (
        <div className="flex flex-col gap-5">
          {vue.ficheId && <Link href={`/commercial/fiches/${vue.ficheId}`} className="w-fit text-[13px] font-semibold text-marine hover:underline">Ouvrir la fiche commerciale</Link>}

          <div className="grid gap-3 md:grid-cols-2">
            {vue.societes.map((s) => (
              <div key={s.entite} className="rounded-xl border border-bordure bg-white p-4">
                <div className="flex items-center justify-between gap-2">
                  <h3 className="font-display text-[15px] font-bold">{SOCIETES[s.entite] ?? s.entite}</h3>
                  {s.depassePlafond && <Badge ton="rouge">Plafond dépassé</Badge>}
                </div>
                <div className="text-[12px] text-secondaire">{s.codeClient ? `Code client ${s.codeClient}` : "Sans code client"}</div>
                <dl className="mt-3 grid grid-cols-2 gap-x-4 gap-y-1 text-[13px]">
                  <dt className="text-secondaire">Solde total</dt><dd className="text-right font-display font-bold">{formatDH(s.solde.total)}</dd>
                  <dt className="text-secondaire">Échu</dt><dd className="text-right font-display">{formatDH(s.solde.echu)}</dd>
                  <dt className="text-secondaire">Plus de 60 jours</dt><dd className="text-right font-display">{formatDH(s.solde.plus60)}</dd>
                  <dt className="text-secondaire">dont impayés</dt><dd className="text-right font-display text-rouge-texte">{formatDH(s.solde.dontImpayes)}</dd>
                  <dt className="text-secondaire">dont effets</dt><dd className="text-right font-display">{formatDH(s.solde.dontEffets)}</dd>
                  <dt className="text-secondaire">Plafond</dt><dd className="text-right font-display">{s.plafond ? formatDH(s.plafond) : "Non fixé"}</dd>
                </dl>
              </div>
            ))}
          </div>

          <section>
            <h3 className="mb-2 font-display text-[15px] font-bold">Pièces ouvertes</h3>
            {vue.pieces.length === 0 ? <p className="text-[13px] text-secondaire">Aucune pièce ouverte.</p> : (
              <div className="overflow-auto rounded-xl border border-bordure">
                <table className="tableau-cartes w-full min-w-[760px] text-left text-[13px]">
                  <thead className={THEAD}>
                    <tr><th className={TH}>Pièce</th><th className={TH}>Date</th><th className={TH}>Échéance</th><th className={`${TH} text-right`}>Âge</th><th className={TH}>Tranche</th>
                      <th className={`${TH} text-right`}>Retard</th><th className={`${TH} text-right`}>Reste TTC</th><th className={`${TH} text-right`}>dont effets</th></tr>
                  </thead>
                  <tbody>
                    {vue.pieces.map((p) => (
                      <tr key={`${p.source}|${p.type}|${p.id}`} className="border-b border-bordure last:border-0">
                        <td className="px-3 py-2"><span className="font-semibold">{p.numero}</span><div className="text-[12px] text-secondaire">{TYPES_PIECE[p.type] ?? p.type} · {SOCIETES[p.entite] ?? p.entite}</div></td>
                        <td className="px-3 py-2" data-label="Date">{formatDate(p.date)}</td>
                        <td className="px-3 py-2" data-label="Échéance">{p.echeance ? formatDate(p.echeance) : ""}</td>
                        <td className="px-3 py-2 text-right font-display" data-label="Âge">{p.type === "facture" ? `${p.age} j` : ""}</td>
                        <td className="px-3 py-2" data-label="Tranche">{libelleTranche(p.tranche)}</td>
                        <td className={`px-3 py-2 text-right font-display ${p.joursRetard > 0 ? "text-rouge-texte" : ""}`} data-label="Retard">{p.joursRetard > 0 ? `${p.joursRetard} j` : ""}</td>
                        <td className="px-3 py-2 text-right font-display font-semibold" data-label="Reste TTC">{formatNombre(p.reste)}</td>
                        <td className="px-3 py-2 text-right font-display text-secondaire" data-label="dont effets">{sansZero(p.effetsEnPortefeuille, formatNombre)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>

          {vue.retours.length > 0 && (
            <section>
              <h3 className="mb-2 font-display text-[15px] font-bold">Retours impayés</h3>
              <ul className="flex flex-col gap-2">
                {vue.retours.map((r) => (
                  <li key={`${r.source}|${r.id}`} className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-bordure px-4 py-2.5 text-[13px]">
                    <span>{libelleMode(r.mode)}{r.reference ? ` ${r.reference}` : ""}, retourné le {formatDate(r.retourneLe)}{r.motif ? ` (${r.motif})` : ""}</span>
                    <span className="flex items-center gap-2"><span className="font-display font-semibold">{formatDH(r.montant)}</span>
                      <Badge ton={r.regularise ? "vert" : "rouge"}>{r.regularise ? "Régularisé" : "Non régularisé"}</Badge></span>
                  </li>
                ))}
              </ul>
            </section>
          )}
          <Indicateur label="Total des soldes" valeur={formatDH(vue.societes.reduce((s, x) => s + x.solde.total, 0))} />
        </div>
      )}
    </Sheet>
  );
}
