"use client";

import Link from "next/link";
import { formatDH } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { SOCIETES, STATUTS_AFFAIRE } from "../../commun/libelles";
import { Carte } from "../../parametres/utilitaires";
import type { DetailFiche } from "./identite";

/** Affaires de la fiche (celles que la personne a le droit de voir), avec leur statut et le chiffre d'affaires estimé. */
export function Affaires({ vue }: { vue: DetailFiche }) {
  const { affaires } = vue;
  return (
    <Carte titre={`Affaires (${affaires.length})`}>
      {affaires.length === 0 ? <p className="text-[13px] text-secondaire">Aucune affaire sur cette fiche.</p> : (
        <div className="overflow-x-auto">
          <table className="tableau-cartes w-full min-w-[560px] border-collapse text-sm">
            <thead>
              <tr className="border-b border-bordure text-left text-[12px] uppercase tracking-wide text-attenue">
                <th className="py-2 pr-4 font-semibold">Affaire</th><th className="py-2 pr-4 font-semibold">Société</th><th className="py-2 pr-4 font-semibold">Commercial</th>
                <th className="py-2 pr-4 font-semibold">Statut</th><th className="py-2 text-right font-semibold">CA estimé HT</th>
              </tr>
            </thead>
            <tbody>
              {affaires.map((a) => {
                const s = STATUTS_AFFAIRE[a.statut] ?? { label: a.statut, ton: "neutre" as const };
                return (
                  <tr key={a.id} className="border-b border-bordure last:border-0">
                    <td className="py-2.5 pr-4">
                      <Link href={`/commercial/affaires/${a.id}`} className="font-semibold text-marine hover:underline">{a.code}</Link>
                      <div className="text-[12px] text-secondaire">{a.projet}</div>
                    </td>
                    <td className="py-2.5 pr-4">{SOCIETES[a.entite] ?? a.entite}</td>
                    <td className="py-2.5 pr-4">{a.commercialNom}</td>
                    <td className="py-2.5 pr-4"><Badge ton={s.ton}>{s.label}</Badge></td>
                    <td className="py-2.5 text-right">{a.caEstime !== null ? formatDH(a.caEstime) : "-"}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </Carte>
  );
}
