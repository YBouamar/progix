"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { TEXTE_ALERTE, type Alerte } from "../../planning/types";
import { Partie } from "@/components/ui/partie";

type Origine = { id: string; ingenieurs: { id: string; nom: string }[]; dateLimite: string | null; etatLabel: string; alerte: Alerte; visible: boolean };

/** Demande du planning dont vient le projet : son premier ingénieur actif en est devenu l'ingénieur d'étude (2026-12-26). */
export function DemandeOrigine({ projetId }: { projetId: string }) {
  const [d, setD] = useState<Origine | null>(null);
  useEffect(() => { api<{ demande: Origine | null }>(`/projets/${projetId}/demande`).then((r) => setD(r.demande)).catch(() => undefined); }, [projetId]);
  if (!d) return null;
  return (
    <Partie code="informations/demande" titre="Demande d'origine" corps="px-4 pb-4 md:px-6 md:pb-6"
      badges={<><Badge>{d.etatLabel}</Badge>{d.alerte !== "aucune" && <Badge ton={d.alerte === "retard" ? "rouge" : "orange"}>{TEXTE_ALERTE[d.alerte]}</Badge>}</>}
      actions={d.visible && <Link href={`/planning?demande=${d.id}`} className="text-[13px] font-semibold text-marine hover:underline">Ouvrir la demande</Link>}>
      <dl className="grid gap-x-8 gap-y-4 sm:grid-cols-2">
        <div><dt className="text-[12px] font-semibold text-secondaire">Ingénieurs de la demande</dt><dd className="mt-0.5">{d.ingenieurs.map((i) => i.nom).join(", ") || "Aucun"}</dd></div>
        <div><dt className="text-[12px] font-semibold text-secondaire">Date limite d&apos;envoi</dt><dd className="mt-0.5">{d.dateLimite ? formatDate(d.dateLimite) : "Sans date"}</dd></div>
      </dl>
    </Partie>
  );
}
