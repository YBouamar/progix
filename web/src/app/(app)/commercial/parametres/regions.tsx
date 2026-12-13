"use client";

import { useState } from "react";
import { ArrowDown, ArrowUp, Plus, Trash2 } from "lucide-react";
import { api } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import type { Region } from "./types";
import { BandeauMessage, Carte, CaseProposee, deplacerIds, useEnvoi } from "./utilitaires";

const RACINE = "/commercial/parametres/regions";

function LigneRegion({ region, i, total, modifiable, envoi, agir, liste }: {
  region: Region; i: number; total: number; modifiable: boolean; envoi: boolean;
  agir: (a: () => Promise<unknown>, ok?: string) => Promise<boolean>; liste: Region[];
}) {
  const [nom, setNom] = useState(region.nom);
  const modifie = nom.trim() !== region.nom;
  const enregistrer = (champs: { nom?: string; actif?: boolean }) =>
    agir(() => api(`${RACINE}/${region.id}`, { method: "PUT", body: JSON.stringify({ nom: region.nom, actif: region.actif, ...champs }) }));
  return (
    <div className="flex flex-wrap items-center gap-2">
      <Input className="h-9 min-w-48 flex-1" disabled={!modifiable} maxLength={100} aria-label={`Nom de la région ${region.nom}`} value={nom}
        onChange={(e) => setNom(e.target.value)} onKeyDown={(e) => e.key === "Enter" && modifie && enregistrer({ nom: nom.trim() })} />
      {modifiable && modifie && <Button size="sm" disabled={envoi || nom.trim() === ""} onClick={() => enregistrer({ nom: nom.trim() })}>Renommer</Button>}
      <span className="w-24 shrink-0 text-right text-[12px] text-attenue">{region.usages > 0 ? `${region.usages} usage${region.usages > 1 ? "s" : ""}` : ""}</span>
      <CaseProposee actif={region.actif} disabled={!modifiable || envoi} onChange={(actif) => enregistrer({ actif })} label="Active" />
      {modifiable && (
        <>
          <Button variant="ghost" size="icon" aria-label={`Monter ${region.nom}`} disabled={envoi || i === 0}
            onClick={() => agir(() => api(`${RACINE}/ordre`, { method: "PUT", body: JSON.stringify({ ids: deplacerIds(liste, i, -1) }) }))}><ArrowUp size={15} /></Button>
          <Button variant="ghost" size="icon" aria-label={`Descendre ${region.nom}`} disabled={envoi || i === total - 1}
            onClick={() => agir(() => api(`${RACINE}/ordre`, { method: "PUT", body: JSON.stringify({ ids: deplacerIds(liste, i, 1) }) }))}><ArrowDown size={15} /></Button>
          <Button variant="ghost" size="icon" aria-label={`Supprimer ${region.nom}`} disabled={envoi || region.usages > 0}
            title={region.usages > 0 ? "Utilisée : décochez « Active »" : undefined}
            onClick={() => agir(() => api(`${RACINE}/${region.id}`, { method: "DELETE" }))}><Trash2 size={15} /></Button>
        </>
      )}
    </div>
  );
}

/** Régions commerciales (portefeuille, prévisions de CA), distinctes des régions de chantier. */
export function RegionsParam({ regions, modifiable, recharger }: { regions: Region[]; modifiable: boolean; recharger: () => Promise<void> }) {
  const { envoi, message, agir } = useEnvoi(recharger);
  const [nouvelle, setNouvelle] = useState("");
  return (
    <Carte titre="Régions commerciales"
      aide="Servent au portefeuille des clients et aux prévisions de chiffre d'affaires. Elles sont distinctes des régions de chantier. Une région utilisée ne se supprime pas : décochez « Active ».">
      <BandeauMessage message={message} />
      <div className="space-y-2">
        {regions.length === 0 && <p className="text-[13px] text-secondaire">Aucune région pour l&apos;instant.</p>}
        {regions.map((r, i) => (
          <LigneRegion key={`${r.id}-${r.nom}`} region={r} i={i} total={regions.length} modifiable={modifiable} envoi={envoi} agir={agir} liste={regions} />
        ))}
      </div>
      {modifiable && (
        <form className="mt-4 flex flex-wrap gap-2" onSubmit={(e) => { e.preventDefault(); agir(() => api(RACINE, { method: "POST", body: JSON.stringify({ nom: nouvelle.trim() }) })).then((ok) => ok && setNouvelle("")); }}>
          <Input className="w-72" maxLength={100} placeholder="Nom de la nouvelle région" aria-label="Nom de la nouvelle région" value={nouvelle} onChange={(e) => setNouvelle(e.target.value)} />
          <Button type="submit" variant="outline" disabled={envoi || nouvelle.trim() === ""}><Plus size={15} />Ajouter la région</Button>
        </form>
      )}
    </Carte>
  );
}
