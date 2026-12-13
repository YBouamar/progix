"use client";

import { useState } from "react";
import { ArrowDown, ArrowUp, Plus, Trash2 } from "lucide-react";
import { api } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import type { Fonction, Service } from "./types";
import { BandeauMessage, Carte, CaseProposee, deplacerIds, useEnvoi } from "./utilitaires";

const RACINE = "/commercial/parametres/services";
type Agir = (a: () => Promise<unknown>, ok?: string) => Promise<boolean>;

/** Choix des fonctions d'un service : le responsable d'une réclamation se désigne parmi les personnes de ces fonctions. */
function ChoixFonctions({ fonctions, choisies, disabled, onChange }: { fonctions: Fonction[]; choisies: string[]; disabled: boolean; onChange: (codes: string[]) => void }) {
  // Une fonction retirée du catalogue reste visible tant qu'elle est rattachée au service.
  const connues = new Set(fonctions.map((f) => f.code));
  const toutes = [...fonctions, ...choisies.filter((c) => !connues.has(c)).map((c) => ({ code: c, label: `${c} (fonction supprimée)` }))];
  return (
    <div className="flex flex-wrap gap-1.5">
      {toutes.map((f) => {
        const coche = choisies.includes(f.code);
        return (
          <label key={f.code} className={cn("flex cursor-pointer items-center gap-1.5 rounded-full border px-2.5 py-1 text-[12px]",
            coche ? "border-marine bg-marine/5 font-semibold text-marine" : "border-bordure text-secondaire", disabled && "cursor-default")}>
            <input type="checkbox" className="h-3.5 w-3.5 accent-marine" disabled={disabled} checked={coche}
              onChange={(e) => onChange(e.target.checked ? [...choisies, f.code] : choisies.filter((c) => c !== f.code))} />
            {f.label}
          </label>
        );
      })}
    </div>
  );
}

function CarteService({ service, i, total, liste, fonctions, modifiable, envoi, agir }: {
  service: Service; i: number; total: number; liste: Service[]; fonctions: Fonction[]; modifiable: boolean; envoi: boolean; agir: Agir;
}) {
  const [libelle, setLibelle] = useState(service.libelle);
  const [choisies, setChoisies] = useState(service.fonctions);
  const [actif, setActif] = useState(service.actif);
  const modifie = libelle.trim() !== service.libelle || actif !== service.actif || [...choisies].sort().join() !== [...service.fonctions].sort().join();
  return (
    <div className={cn("rounded-lg border border-bordure p-4", !actif && "opacity-80")}>
      <div className="flex flex-wrap items-center gap-2">
        <Input className="h-9 min-w-48 flex-1 font-semibold" disabled={!modifiable} maxLength={150} aria-label={`Libellé du service ${service.libelle}`} value={libelle} onChange={(e) => setLibelle(e.target.value)} />
        <span className="w-28 shrink-0 text-right text-[12px] text-attenue">{service.usages > 0 ? `${service.usages} réclamation${service.usages > 1 ? "s" : ""}` : ""}</span>
        <CaseProposee actif={actif} disabled={!modifiable} onChange={setActif} />
        {modifiable && (
          <>
            <Button variant="ghost" size="icon" aria-label={`Monter ${service.libelle}`} disabled={envoi || i === 0}
              onClick={() => agir(() => api(`${RACINE}/ordre`, { method: "PUT", body: JSON.stringify({ ids: deplacerIds(liste, i, -1) }) }))}><ArrowUp size={15} /></Button>
            <Button variant="ghost" size="icon" aria-label={`Descendre ${service.libelle}`} disabled={envoi || i === total - 1}
              onClick={() => agir(() => api(`${RACINE}/ordre`, { method: "PUT", body: JSON.stringify({ ids: deplacerIds(liste, i, 1) }) }))}><ArrowDown size={15} /></Button>
            <Button variant="ghost" size="icon" aria-label={`Supprimer ${service.libelle}`} disabled={envoi || service.usages > 0}
              title={service.usages > 0 ? "Porte des réclamations : décochez « Proposé »" : undefined}
              onClick={() => agir(() => api(`${RACINE}/${service.id}`, { method: "DELETE" }))}><Trash2 size={15} /></Button>
          </>
        )}
      </div>
      <div className="mt-3 text-[12px] font-semibold text-secondaire">Fonctions dont le responsable est choisi</div>
      <div className="mt-1.5"><ChoixFonctions fonctions={fonctions} choisies={choisies} disabled={!modifiable} onChange={setChoisies} /></div>
      {modifiable && modifie && (
        <div className="mt-3">
          <Button size="sm" disabled={envoi || libelle.trim() === "" || choisies.length === 0}
            onClick={() => agir(() => api(`${RACINE}/${service.id}`, { method: "PUT", body: JSON.stringify({ libelle: libelle.trim(), actif, fonctions: choisies }) }), `${libelle.trim()} enregistré.`)}>Enregistrer</Button>
          {choisies.length === 0 && <span className="ml-3 text-[12px] text-rouge-texte">Choisissez au moins une fonction.</span>}
        </div>
      )}
    </div>
  );
}

/** Services chargés de traiter les réclamations, chacun rattaché à des fonctions de PROGIX. */
export function ServicesParam({ services, fonctions, modifiable, recharger }: { services: Service[]; fonctions: Fonction[]; modifiable: boolean; recharger: () => Promise<void> }) {
  const { envoi, message, agir } = useEnvoi(recharger);
  const [libelle, setLibelle] = useState("");
  const [choisies, setChoisies] = useState<string[]>([]);
  return (
    <Carte titre="Services des réclamations"
      aide="Chaque service est rattaché à des fonctions : le responsable d'une réclamation se choisit parmi les personnes de ces fonctions, et il traite ses réclamations sans autre droit. Un service qui porte des réclamations ne se supprime pas, décochez « Proposé ».">
      <BandeauMessage message={message} />
      <div className="space-y-3">
        {services.map((s, i) => (
          <CarteService key={`${s.id}-${s.libelle}-${s.actif}-${s.fonctions.join()}`} service={s} i={i} total={services.length} liste={services} fonctions={fonctions} modifiable={modifiable} envoi={envoi} agir={agir} />
        ))}
      </div>
      {modifiable && (
        <div className="mt-5 rounded-lg border border-dashed border-bordure p-4">
          <div className="text-[13px] font-semibold">Nouveau service</div>
          <Input className="mt-2 max-w-sm" maxLength={150} placeholder="Libellé du service" aria-label="Libellé du nouveau service" value={libelle} onChange={(e) => setLibelle(e.target.value)} />
          <div className="mt-3"><ChoixFonctions fonctions={fonctions} choisies={choisies} disabled={false} onChange={setChoisies} /></div>
          <Button className="mt-3" variant="outline" disabled={envoi || libelle.trim() === "" || choisies.length === 0}
            onClick={() => agir(() => api(RACINE, { method: "POST", body: JSON.stringify({ libelle: libelle.trim(), fonctions: choisies }) })).then((ok) => { if (ok) { setLibelle(""); setChoisies([]); } })}>
            <Plus size={15} />Ajouter le service
          </Button>
        </div>
      )}
    </Carte>
  );
}
