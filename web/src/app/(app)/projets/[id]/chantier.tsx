"use client";

import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { formatSurface } from "@/lib/utils";
import { type DalleSuivie, emplacement } from "./execution";
import { SuiviDalle } from "./suivi";
import { Partie } from "@/components/ui/partie";

/** Étapes du chantier : de la réception du coffrage à la réception finale. */
const PREMIERE = 3, DERNIERE = 11;

/**
 * Onglet Chantier (décidé le 2026-12-22) : le suivi de chaque dalle, des étapes 3 à 11, avec ses fiches, photos, commandes et validations.
 * Les étapes 1 et 2 sont dans l'onglet Exécution ; l'ordre strict des onze étapes et les rôles ne changent pas.
 */
export function ChantierProjet({ projetId, dalles, ouverte, onOuvrir, onChange }: {
  projetId: string; dalles: DalleSuivie[] | null; ouverte: string | null; onOuvrir: (dalleId: string | null) => void; onChange: () => void;
}) {
  const total = DERNIERE - PREMIERE + 1;
  return (
    <Partie code="chantier/suivi" titre="Suivi du chantier" nb={dalles?.length} aide="De la réception du coffrage à la réception finale, dalle par dalle. Ouvrez une dalle pour réaliser ou valider son étape en cours."
      badges={dalles?.some((d) => d.etapesFaites >= PREMIERE - 1 && d.etapesFaites < DERNIERE) && <Badge ton="orange">{dalles.filter((d) => d.etapesFaites >= PREMIERE - 1 && d.etapesFaites < DERNIERE).length} en cours</Badge>}>
      {!dalles ? <AttenteLignes /> : dalles.length === 0 ? (
        <div className="border-t border-bordure px-6 py-10 text-center text-secondaire">Aucune dalle pour ce projet.</div>
      ) : (
        <ul className="divide-y divide-bordure border-t border-bordure">
          {dalles.map((d) => {
            const faites = Math.max(0, Math.min(d.etapesFaites, DERNIERE) - (PREMIERE - 1));
            const ouvert = d.etapesFaites >= PREMIERE - 1;
            return (
              <li key={d.id} data-dalle={d.id}>
                <button type="button" onClick={() => onOuvrir(d.id)} aria-label={`Suivi du chantier de la dalle ${d.reference}`}
                  className="grid w-full cursor-pointer items-center gap-x-5 gap-y-2 px-4 py-3.5 text-left hover:bg-fond md:grid-cols-[minmax(220px,1.2fr)_minmax(220px,1fr)_auto] md:px-6">
                  <span>
                    <span className="block font-display font-bold text-marine">{d.reference}</span>
                    <span className="block text-[13px] text-secondaire">{emplacement(d)}{d.surface > 0 ? ` · ${formatSurface(d.surface)}` : ""}</span>
                  </span>
                  <span>
                    <span className="flex items-center gap-[3px]" role="img" aria-label={`${faites} étape${faites > 1 ? "s" : ""} de chantier sur ${total}`}>
                      {Array.from({ length: total }, (_, k) => <span key={k} className={`h-2 flex-1 rounded-sm ${k < faites ? "bg-[#1e9e58]" : ouvert && k === faites ? "bg-marine" : "bg-bordure"}`} />)}
                      <span className="ml-1.5 font-display text-[12px] font-bold text-secondaire">{faites}/{total}</span>
                    </span>
                    <span className="mt-1 block text-[13px] font-semibold">{d.etape}</span>
                  </span>
                  <span className="md:text-right">
                    {d.etapesFaites >= DERNIERE ? <Badge ton="vert">Réalisée</Badge> : ouvert ? <Badge ton="orange">Chantier en cours</Badge> : <Badge>Avant chantier</Badge>}
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      )}
      {ouverte && dalles?.some((d) => d.id === ouverte) && (
        <SuiviDalle projetId={projetId} dalleId={ouverte} etapes={[PREMIERE, DERNIERE]} onClose={() => onOuvrir(null)} onChange={onChange} />
      )}
    </Partie>
  );
}
