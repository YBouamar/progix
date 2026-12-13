"use client";

import { useCallback, useEffect, useState } from "react";
import { AttenteFiche } from "@/components/ui/attente";
import { Select } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { formatDate } from "@/lib/utils";
import { useRelecture } from "@/lib/temps-reel";
import { RapportHebdomadaire, SyntheseCommerciale, type VueSynthese } from "../tableau-de-bord/synthese-commerciale";
import { SOCIETES } from "./commun/libelles";
import { MOIS_LONGS } from "./objectifs/types";

/**
 * Synthèse commerciale : accueil de la direction commerciale (toute l'équipe, rapport hebdomadaire) ou « Bonjour » du technico-commercial
 * (son portefeuille). Chaque bloc suit les droits renvoyés par l'API ; les chiffres sont ceux des écrans détaillés (lot 9b).
 */
export default function SyntheseCommercialePage() {
  const { user } = useAuth();
  const relecture = useRelecture();
  const [entite, setEntite] = useState("");
  const [vue, setVue] = useState<VueSynthese | null>(null);
  const [erreur, setErreur] = useState("");

  const charger = useCallback(async () => {
    const e = user?.entite ?? entite;
    try { setVue(await api<VueSynthese>(`/commercial/tableau-de-bord${e ? `?entite=${e}` : ""}`)); setErreur(""); }
    catch (x) { setErreur(x instanceof ApiError ? x.message : "La synthèse commerciale n'a pas pu être chargée."); }
  }, [user?.entite, entite]);
  useEffect(() => { charger(); }, [charger, relecture]);

  const mien = vue?.profil === "portefeuille";
  const prenom = user?.fullName.split(" ")[0] ?? "";

  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">{mien ? `Bonjour ${prenom}` : "Synthèse commerciale"}</h1>
          <p className="mt-1 text-[13px] text-secondaire">
            {vue ? `Semaine ${vue.semaine}, ${MOIS_LONGS[vue.mois - 1].toLowerCase()} ${vue.annee}, arrêté au ${formatDate(vue.arreteAu)}${mien ? ", votre portefeuille" : ""}.` : "Activité commerciale."}
          </p>
        </div>
        {!user?.entite && (
          <Select className="w-auto" aria-label="Société" value={entite} onChange={(e) => { setEntite(e.target.value); setVue(null); }}>
            <option value="">Les deux sociétés</option>
            {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
          </Select>
        )}
      </div>

      <div className="mt-5">
        {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
        {!vue ? (erreur ? null : <AttenteFiche />) : (
          <div className="flex flex-col gap-4">
            <SyntheseCommerciale vue={vue} />
            {vue.peutRapport && <RapportHebdomadaire entite={user?.entite ?? entite} semaine={vue.semaine} />}
          </div>
        )}
      </div>
    </div>
  );
}
