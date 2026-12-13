"use client";

import { useState } from "react";
import { Plus, Trash2 } from "lucide-react";
import { api } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import type { Concurrent } from "./types";
import { BandeauMessage, Carte, useEnvoi } from "./utilitaires";

const RACINE = "/commercial/parametres/concurrents";

function LigneConcurrent({ concurrent, modifiable, envoi, agir }: { concurrent: Concurrent; modifiable: boolean; envoi: boolean; agir: (a: () => Promise<unknown>, ok?: string) => Promise<boolean> }) {
  const [nom, setNom] = useState(concurrent.nom);
  const [ville, setVille] = useState(concurrent.ville ?? "");
  const modifie = nom.trim() !== concurrent.nom || ville.trim() !== (concurrent.ville ?? "");
  return (
    <div className="flex flex-wrap items-center gap-2">
      <Input className="h-9 min-w-48 flex-1" disabled={!modifiable} maxLength={150} aria-label={`Nom du concurrent ${concurrent.nom}`} value={nom} onChange={(e) => setNom(e.target.value)} />
      <Input className="h-9 w-44" disabled={!modifiable} maxLength={100} placeholder="Ville" aria-label={`Ville de ${concurrent.nom}`} value={ville} onChange={(e) => setVille(e.target.value)} />
      <span className="w-24 shrink-0 text-right text-[12px] text-attenue">{concurrent.usages > 0 ? `${concurrent.usages} affaire${concurrent.usages > 1 ? "s" : ""}` : ""}</span>
      {modifiable && (
        <>
          <Button size="sm" disabled={envoi || !modifie || nom.trim() === ""}
            onClick={() => agir(() => api(`${RACINE}/${concurrent.id}`, { method: "PUT", body: JSON.stringify({ nom: nom.trim(), ville: ville.trim() }) }))}>Enregistrer</Button>
          <Button variant="ghost" size="icon" aria-label={`Supprimer ${concurrent.nom}`} disabled={envoi || concurrent.usages > 0}
            title={concurrent.usages > 0 ? "Figure sur des affaires perdues" : undefined}
            onClick={() => agir(() => api(`${RACINE}/${concurrent.id}`, { method: "DELETE" }))}><Trash2 size={15} /></Button>
        </>
      )}
    </div>
  );
}

/** Concurrents, choisis à la clôture d'une affaire ratée. */
export function ConcurrentsParam({ concurrents, modifiable, recharger }: { concurrents: Concurrent[]; modifiable: boolean; recharger: () => Promise<void> }) {
  const { envoi, message, agir } = useEnvoi(recharger);
  const [nom, setNom] = useState("");
  const [ville, setVille] = useState("");
  return (
    <Carte titre="Concurrents" aide="Proposés à la clôture d'une affaire ratée. Un concurrent qui figure sur des affaires perdues ne se supprime pas.">
      <BandeauMessage message={message} />
      <div className="space-y-2">
        {concurrents.length === 0 && <p className="text-[13px] text-secondaire">Aucun concurrent pour l&apos;instant.</p>}
        {concurrents.map((c) => (
          <LigneConcurrent key={`${c.id}-${c.nom}-${c.ville}`} concurrent={c} modifiable={modifiable} envoi={envoi} agir={agir} />
        ))}
      </div>
      {modifiable && (
        <form className="mt-4 flex flex-wrap gap-2" onSubmit={(e) => { e.preventDefault(); agir(() => api(RACINE, { method: "POST", body: JSON.stringify({ nom: nom.trim(), ville: ville.trim() }) })).then((ok) => { if (ok) { setNom(""); setVille(""); } }); }}>
          <Input className="w-72" maxLength={150} placeholder="Nom du concurrent" aria-label="Nom du nouveau concurrent" value={nom} onChange={(e) => setNom(e.target.value)} />
          <Input className="w-44" maxLength={100} placeholder="Ville" aria-label="Ville du nouveau concurrent" value={ville} onChange={(e) => setVille(e.target.value)} />
          <Button type="submit" variant="outline" disabled={envoi || nom.trim() === ""}><Plus size={15} />Ajouter</Button>
        </form>
      )}
    </Carte>
  );
}
