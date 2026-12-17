"use client";

import { Suspense } from "react";
import { ListeInterventions } from "./liste";

/**
 * Toutes les interventions des services, page d'arrivée d'origine du technicien. Chaque activité de service a aussi sa page dans le menu
 * (décidé le 2026-12-14) : l'inspection sous Technique, le renforcement et la réparation sous Chantier.
 */
export default function InterventionsPage() {
  return <Suspense fallback={null}><Interventions /></Suspense>;
}

function Interventions() {
  return <ListeInterventions />;
}
