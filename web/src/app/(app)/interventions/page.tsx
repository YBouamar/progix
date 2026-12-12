"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { cn, formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";

type Intervention = {
  projetId: string; projet: string; ville: string | null; bloque: boolean; activite: string; dalleId: string; reference: string; emplacement: string;
  datePrevue: string | null; faites: number; total: number; courante: string | null; equipe: string[];
};

const aujourdhui = () => new Date().toLocaleDateString("fr-CA");

/**
 * Interventions des services (renforcement, réparation, inspection) : zones à traiter, par date prévue. Un ingénieur ou un technicien
 * ne voit que les projets de son équipe. Une ligne ouvre la fiche du projet sur ses zones.
 */
export default function InterventionsPage() {
  const [liste, setListe] = useState<Intervention[] | null>(null);
  const [terminees, setTerminees] = useState(false);
  const [erreur, setErreur] = useState("");
  useEffect(() => {
    api<Intervention[]>(`/interventions${terminees ? "?terminees=true" : ""}`).then((r) => { setListe(r); setErreur(""); }).catch(() => setErreur("Chargement impossible."));
  }, [terminees]);
  const jour = aujourdhui();
  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <p className="mr-auto text-[13px] text-secondaire">Zones des projets de service, par date d&apos;intervention prévue. Les zones sans date viennent en dernier.</p>
        <label className="flex cursor-pointer items-center gap-2 text-[13px] text-secondaire">
          <input type="checkbox" className="h-4 w-4 accent-marine" checked={terminees} onChange={(e) => setTerminees(e.target.checked)} />Montrer les zones terminées
        </label>
      </div>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {liste && liste.length === 0 && <p className="rounded-xl border border-bordure bg-white p-10 text-center text-secondaire">Aucune intervention à venir.</p>}
      {liste && liste.length > 0 && (
        <ul className="divide-y divide-bordure rounded-xl border border-bordure bg-white">
          {liste.map((z) => {
            const retard = !!z.datePrevue && z.datePrevue < jour && !!z.courante;
            return (
              <li key={z.dalleId}>
                <Link href={`/projets/${z.projetId}#execution`} className="flex flex-col gap-1 px-4 py-3 hover:bg-fond md:flex-row md:items-center md:gap-4 md:px-5">
                  <span className={cn("w-32 shrink-0 font-display text-[14px] font-bold", retard ? "text-rouge-texte" : z.datePrevue ? "text-texte" : "text-attenue")}>
                    {z.datePrevue ? formatDate(z.datePrevue) : "Sans date"}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block font-display font-bold text-marine">{z.reference}</span>
                    <span className="block text-[13px] text-secondaire">{[z.projet.split(" · ").slice(1).join(" · "), z.ville, z.activite, z.emplacement].filter(Boolean).join(" · ")}</span>
                    <span className="block text-[12px] text-attenue">Équipe : {z.equipe.join(", ") || "aucun ingénieur ni technicien affecté"}</span>
                  </span>
                  <span className="flex items-center gap-2 text-[13px]">
                    <span className="font-display text-secondaire">{z.faites}/{z.total}</span>
                    {z.courante ? <Badge ton={retard ? "rouge" : "violet"}>{z.courante}</Badge> : <Badge ton="vert">Terminée</Badge>}
                    {z.bloque && <Badge ton="orange">Projet bloqué</Badge>}
                  </span>
                </Link>
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}
