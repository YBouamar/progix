"use client";

import { Suspense } from "react";
import { useParams } from "next/navigation";
import { TitreActivite } from "@/components/badge-activite";
import { ZonesAPoser } from "../../chantier/zones-a-poser";
import { ListeInterventions } from "../liste";

/**
 * Page d'une activité de service (décidé le 2026-12-14) : ses interventions par date prévue, sous Technique pour l'inspection et sous Chantier
 * pour les travaux (renforcement, réparation). Si l'activité a une étape de pose, ses zones à poser s'affichent aussi pour qui a le droit Chantier.
 */
export default function InterventionsActivitePage() {
  return <Suspense fallback={null}><InterventionsActivite /></Suspense>;
}

function InterventionsActivite() {
  const { activite } = useParams<{ activite: string }>();
  const code = decodeURIComponent(activite);
  return (
    <div>
      <TitreActivite code={code} titre="Interventions" />
      <ZonesAPoser key={`pose-${code}`} activite={code} />
      <ListeInterventions key={code} activite={code} />
    </div>
  );
}
