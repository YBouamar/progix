"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { useActualisation } from "@/lib/temps-reel";
import { formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { TEXTE_ALERTE, type Alerte } from "../../planning/types";
import { Partie } from "@/components/ui/partie";

export type Origine = { id: string; ingenieurs: { id: string; nom: string }[]; dateLimite: string | null; etatLabel: string; alerte: Alerte; visible: boolean; valideeLe: string | null; valideePar: string | null };

/** Demande du planning dont vient le projet, ou null. Relue quand une demande change ou quand le projet est relu. */
export function useDemandeOrigine(projetId: string, version: number) {
  const [d, setD] = useState<Origine | null>(null);
  const charger = useCallback(() => { api<{ demande: Origine | null }>(`/projets/${projetId}/demande`).then((r) => setD(r.demande)).catch(() => undefined); }, [projetId]);
  useEffect(() => { charger(); }, [charger, version]);
  useActualisation((sujets) => sujets.includes("type:DemandePlanning"), charger, { forcer: true });
  return d;
}

/** Demande d'origine : son premier ingénieur actif est devenu l'ingénieur d'étude (2026-12-26). La date prévue se lit dans les informations du projet. */
export function DemandeOrigine({ d }: { d: Origine | null }) {
  if (!d) return null;
  return (
    <Partie code="informations/demande" titre="Demande d'origine" corps="px-4 pb-4 md:px-6 md:pb-6"
      badges={<><Badge>{d.etatLabel}</Badge>{d.alerte !== "aucune" && <Badge ton={d.alerte === "retard" ? "rouge" : "orange"}>{TEXTE_ALERTE[d.alerte]}</Badge>}</>}
      actions={d.visible && <Link href={`/planning?demande=${d.id}`} className="text-[13px] font-semibold text-marine hover:underline">Ouvrir la demande</Link>}>
      <dl className="grid gap-x-8 gap-y-4 sm:grid-cols-2">
        <div><dt className="text-[12px] font-semibold text-secondaire">Ingénieurs de la demande</dt><dd className="mt-0.5">{d.ingenieurs.map((i) => i.nom).join(", ") || "Aucun"}</dd></div>
        <div><dt className="text-[12px] font-semibold text-secondaire">Validation au planning</dt><dd className="mt-0.5">{d.valideeLe ? `${d.valideePar}, le ${formatDate(d.valideeLe)}` : "Pas encore validée"}</dd></div>
      </dl>
    </Partie>
  );
}
