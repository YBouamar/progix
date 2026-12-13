"use client";

import { useCallback, useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { AttenteFiche } from "@/components/ui/attente";
import { ConcurrentsParam } from "./concurrents";
import { DelaisParam } from "./delais";
import { EquipeParam } from "./equipe";
import { ListesParam } from "./listes";
import { RegionsParam } from "./regions";
import { ServicesParam } from "./services";
import type { Vue } from "./types";

const ONGLETS = [
  { code: "regions", label: "Régions" },
  { code: "equipe", label: "Équipe" },
  { code: "listes", label: "Listes de choix" },
  { code: "services", label: "Services des réclamations" },
  { code: "concurrents", label: "Concurrents" },
  { code: "delais", label: "Délais" },
] as const;
type Onglet = (typeof ONGLETS)[number]["code"];

/**
 * Paramètres commerciaux : régions, équipe, listes, services des réclamations, concurrents et délais. Réglés par le directeur commercial
 * avec la seule fonctionnalité « Paramètres commerciaux », sans passer par le paramétrage général.
 */
export default function ParametresCommerciauxPage() {
  const [vue, setVue] = useState<Vue | null>(null);
  const [erreur, setErreur] = useState("");
  const [actif, setActif] = useState<Onglet>("regions");

  const recharger = useCallback(async () => { setVue(await api<Vue>("/commercial/parametres")); }, []);
  useEffect(() => {
    recharger().catch((e) => setErreur(e instanceof ApiError ? e.message : "Les paramètres n'ont pas pu être chargés."));
  }, [recharger]);

  // L'onglet demandé par l'adresse (#listes) s'ouvre directement.
  useEffect(() => {
    const voulu = window.location.hash.slice(1);
    if (ONGLETS.some((o) => o.code === voulu)) setActif(voulu as Onglet);
  }, []);
  const choisir = (code: Onglet) => { setActif(code); window.history.replaceState(null, "", `#${code}`); };

  if (!vue) return erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div> : <AttenteFiche />;

  const m = vue.modifiable;
  return (
    <div className="max-w-5xl">
      <h1 className="font-display text-2xl font-bold">Paramètres commerciaux</h1>
      <p className="mt-1 max-w-3xl text-[13px] text-secondaire">
        Les réglages de l&apos;activité commerciale : régions, équipe, listes de choix, services chargés des réclamations, concurrents et délais.
        {!m && " Consultation seule : ils sont réglés par le directeur commercial ou le chef de projet."}
      </p>

      <div role="tablist" aria-label="Rubriques des paramètres commerciaux" className="mb-5 mt-5 flex gap-6 overflow-x-auto border-b border-bordure">
        {ONGLETS.map((o) => (
          <button key={o.code} id={`onglet-${o.code}`} role="tab" aria-selected={actif === o.code} aria-controls={`panneau-${o.code}`} onClick={() => choisir(o.code)}
            className={cn("-mb-px cursor-pointer whitespace-nowrap border-b-2 pb-2.5 text-[14px] font-semibold",
              actif === o.code ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {o.label}
          </button>
        ))}
      </div>

      <div id={`panneau-${actif}`} role="tabpanel" aria-labelledby={`onglet-${actif}`}>
        {actif === "regions" && <RegionsParam regions={vue.regions} modifiable={m} recharger={recharger} />}
        {actif === "equipe" && <EquipeParam membres={vue.equipe.membres} disponibles={vue.equipe.disponibles} regions={vue.regions} modifiable={m} recharger={recharger} />}
        {actif === "listes" && <ListesParam listes={vue.listes} modifiable={m} recharger={recharger} activites={vue.activites ?? []} categories={vue.categories ?? []} />}
        {actif === "services" && <ServicesParam services={vue.services} fonctions={vue.fonctions} modifiable={m} recharger={recharger} />}
        {actif === "concurrents" && <ConcurrentsParam concurrents={vue.concurrents} modifiable={m} recharger={recharger} />}
        {actif === "delais" && <DelaisParam delais={vue.delais} modifiable={m} recharger={recharger} />}
      </div>
    </div>
  );
}
