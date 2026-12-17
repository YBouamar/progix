"use client";

import { Suspense } from "react";
import { useParams } from "next/navigation";
import { TitreActivite } from "@/components/badge-activite";
import { ZonesAPoser } from "../zones-a-poser";

/**
 * Menu Chantier, page d'une activité de réalisation hors post-tension (décidé le 2026-12-14) : les zones de ses projets dont on suit le chantier,
 * leur avancement et la pose. Le chef de chantier n'y voit que les projets dont il suit le chantier.
 */
export default function ChantierActivitePage() {
  return <Suspense fallback={null}><ChantierActivite /></Suspense>;
}

function ChantierActivite() {
  const { activite } = useParams<{ activite: string }>();
  const code = decodeURIComponent(activite);
  return (
    <div>
      <TitreActivite code={code} titre="Chantiers" aide="Zones à poser de cette activité. La pose se clôt par le procès-verbal de fin de pose." />
      <ZonesAPoser key={code} activite={code} vide="Aucune zone de cette activité dans vos chantiers pour l'instant." />
    </div>
  );
}
