"use client";

import { useEffect, useState } from "react";
import { api } from "@/lib/api";

/** Activité d'un projet (lot 4 BECOMAR) : la post-tension, ou une activité suivie par ses propres étapes. */
export type ActiviteResume = { code: string; libelle: string; actif: boolean; postTension: boolean };
export const POST_TENSION = "post_tension";

/** Activités réglées dans le Paramétrage, dans leur ordre ; la liste se lit sans droit particulier. */
export function useActivites() {
  const [liste, setListe] = useState<ActiviteResume[]>([]);
  useEffect(() => { api<{ activites: ActiviteResume[] }>("/parametres/activites").then((r) => setListe(r.activites)).catch(() => setListe([])); }, []);
  return liste;
}

export const libelleActivite = (liste: ActiviteResume[], code: string) => liste.find((a) => a.code === code)?.libelle ?? code;
