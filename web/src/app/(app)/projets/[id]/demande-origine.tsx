"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { TEXTE_ALERTE, type Alerte } from "../../planning/types";

type Origine = { id: string; ingenieurs: { id: string; nom: string }[]; dateLimite: string | null; etatLabel: string; alerte: Alerte; visible: boolean };

/** Demande du planning dont vient le projet : ses ingénieurs ne sont pas ceux de l'exécution, ils s'affichent ici. */
export function DemandeOrigine({ projetId }: { projetId: string }) {
  const [d, setD] = useState<Origine | null>(null);
  useEffect(() => { api<{ demande: Origine | null }>(`/projets/${projetId}/demande`).then((r) => setD(r.demande)).catch(() => undefined); }, [projetId]);
  if (!d) return null;
  return (
    <div className="mt-5 rounded-xl border border-bordure bg-white p-4 md:p-6">
      <div className="mb-3 flex flex-wrap items-center gap-2">
        <h3 className="text-[15px] font-bold">Demande d&apos;origine</h3>
        <Badge>{d.etatLabel}</Badge>
        {d.alerte !== "aucune" && <Badge ton={d.alerte === "retard" ? "rouge" : "orange"}>{TEXTE_ALERTE[d.alerte]}</Badge>}
        {d.visible && <Link href={`/planning?demande=${d.id}`} className="ml-auto text-[13px] font-semibold text-marine hover:underline">Ouvrir la demande</Link>}
      </div>
      <dl className="grid gap-x-8 gap-y-4 sm:grid-cols-2">
        <div><dt className="text-[12px] font-semibold text-secondaire">Ingénieurs de la demande</dt><dd className="mt-0.5">{d.ingenieurs.map((i) => i.nom).join(", ") || "Aucun"}</dd></div>
        <div><dt className="text-[12px] font-semibold text-secondaire">Date limite d&apos;envoi</dt><dd className="mt-0.5">{d.dateLimite ? formatDate(d.dateLimite) : "Sans date"}</dd></div>
      </dl>
    </div>
  );
}
