"use client";

import { useState } from "react";
import { Plus, X } from "lucide-react";
import { api } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import type { Disponible, MembreEquipe, Region } from "./types";
import { BandeauMessage, Carte, CaseProposee, useEnvoi } from "./utilitaires";

const RACINE = "/commercial/parametres/equipe";

function LigneMembre({ membre, regions, modifiable, envoi, agir }: {
  membre: MembreEquipe; regions: Region[]; modifiable: boolean; envoi: boolean; agir: (a: () => Promise<unknown>, ok?: string) => Promise<boolean>;
}) {
  const [regionId, setRegionId] = useState(membre.regionId ?? "");
  const [initiales, setInitiales] = useState(membre.initiales ?? "");
  const [stats, setStats] = useState(membre.dansStatistiques);
  const modifie = regionId !== (membre.regionId ?? "") || initiales.trim().toUpperCase() !== (membre.initiales ?? "") || stats !== membre.dansStatistiques;
  return (
    <tr className="border-t border-bordure">
      <td className="py-2 pr-3 font-semibold">{membre.nom}</td>
      <td className="py-2 pr-3">
        <Select className="h-9 min-w-40" disabled={!modifiable} aria-label={`Région de ${membre.nom}`} value={regionId} onChange={(e) => setRegionId(e.target.value)}>
          <option value="">Sans région</option>
          {regions.filter((r) => r.actif || r.id === membre.regionId).map((r) => <option key={r.id} value={r.id}>{r.nom}{r.actif ? "" : " (désactivée)"}</option>)}
        </Select>
      </td>
      <td className="py-2 pr-3">
        <Input className="h-9 w-20 uppercase" maxLength={3} disabled={!modifiable} aria-label={`Initiales de ${membre.nom}`} value={initiales} onChange={(e) => setInitiales(e.target.value)} />
      </td>
      <td className="py-2 pr-3"><CaseProposee actif={stats} disabled={!modifiable} onChange={setStats} label="Comptée" /></td>
      <td className="py-2 text-right">
        {modifiable && (
          <span className="inline-flex items-center gap-1">
            <Button size="sm" disabled={envoi || !modifie}
              onClick={() => agir(() => api(`${RACINE}/${membre.userId}`, { method: "PUT", body: JSON.stringify({ regionId: regionId || null, initiales: initiales.trim(), dansStatistiques: stats }) }), `${membre.nom} enregistré.`)}>Enregistrer</Button>
            <Button variant="ghost" size="icon" aria-label={`Retirer ${membre.nom} de l'équipe`} disabled={envoi}
              onClick={() => agir(() => api(`${RACINE}/${membre.userId}`, { method: "DELETE" }))}><X size={15} /></Button>
          </span>
        )}
      </td>
    </tr>
  );
}

/** Équipe commerciale : région, initiales et présence dans les statistiques, réglées par le directeur commercial. */
export function EquipeParam({ membres, disponibles, regions, modifiable, recharger }: {
  membres: MembreEquipe[]; disponibles: Disponible[]; regions: Region[]; modifiable: boolean; recharger: () => Promise<void>;
}) {
  const { envoi, message, agir } = useEnvoi(recharger);
  const [choix, setChoix] = useState("");
  return (
    <Carte titre="Équipe commerciale"
      aide="Comptes et fonctions se gèrent dans Paramétrage, par le directeur ou le chef de projet. Ici, le directeur commercial règle la région et les initiales de chacun, et décide s'il compte dans les statistiques.">
      <BandeauMessage message={message} />
      {membres.length === 0 ? <p className="text-[13px] text-secondaire">Aucun membre dans l&apos;équipe. Ajoutez une personne ci-dessous.</p> : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-[14px]">
            <thead><tr className="text-[12px] text-secondaire">
              <th className="pb-1.5 pr-3 font-semibold">Personne</th><th className="pb-1.5 pr-3 font-semibold">Région</th>
              <th className="pb-1.5 pr-3 font-semibold">Initiales</th><th className="pb-1.5 pr-3 font-semibold">Statistiques</th><th />
            </tr></thead>
            <tbody>
              {membres.map((m) => (
                <LigneMembre key={`${m.userId}-${m.regionId}-${m.initiales}-${m.dansStatistiques}`} membre={m} regions={regions} modifiable={modifiable} envoi={envoi} agir={agir} />
              ))}
            </tbody>
          </table>
        </div>
      )}
      {modifiable && (
        <div className="mt-4 flex flex-wrap gap-2">
          <Select className="w-72" aria-label="Personne à ajouter à l'équipe" value={choix} onChange={(e) => setChoix(e.target.value)}>
            <option value="">{disponibles.length === 0 ? "Aucune personne commerciale à ajouter" : "Choisir une personne"}</option>
            {disponibles.map((d) => <option key={d.id} value={d.id}>{d.nom}</option>)}
          </Select>
          <Button variant="outline" disabled={envoi || !choix}
            onClick={() => agir(() => api(`${RACINE}/${choix}`, { method: "PUT", body: JSON.stringify({ regionId: null, initiales: "", dansStatistiques: true }) })).then((ok) => ok && setChoix(""))}>
            <Plus size={15} />Ajouter à l&apos;équipe
          </Button>
        </div>
      )}
    </Carte>
  );
}
