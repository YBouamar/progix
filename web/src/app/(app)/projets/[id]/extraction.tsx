"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { api, ApiError } from "@/lib/api";
import { peut, type User } from "@/lib/auth";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import type { Ref } from "../types";

/** Réception du coffrage : à partir de cette étape, le chantier de la dalle a commencé et elle reste dans son projet. */
const RECEPTION_COFFRAGE = 3;

export type DalleExtraite = { id: string; reference: string; emplacement?: string; etapesFaites: number };

/** Extraction de dalles : direction, administratif et ingénieurs (contrôlé par le serveur). */
/** Extraction de dalles vers un nouveau devis : qui crée et modifie les devis. */
export const peutExtraire = (u: User | null) => peut(u, "devis", 2);

/**
 * Extraction de dalles vers un nouveau projet (décidé le 2026-12-01) : seulement les dalles dont le chantier n'a pas commencé.
 * Le nouveau projet reprend la fiche de celui-ci, dans l'entité choisie ; les dalles gardent toutes leurs informations.
 */
export function ExtraireDalles({ projet, entites, dalles, onClose }: {
  projet: { id: string; code: string; libelle: string; entite: string }; entites: Ref[]; dalles: DalleExtraite[]; onClose: () => void;
}) {
  const router = useRouter();
  const [choix, setChoix] = useState<string[]>([]);
  const [entite, setEntite] = useState(projet.entite);
  const [libelle, setLibelle] = useState(projet.libelle);
  const [envoi, setEnvoi] = useState(false);
  const [erreur, setErreur] = useState("");
  const libres = dalles.filter((d) => d.etapesFaites < RECEPTION_COFFRAGE);

  async function extraire() {
    setEnvoi(true); setErreur("");
    try {
      const r = await api<{ id: string; code: string }>(`/projets/${projet.id}/extraire`, { method: "POST", body: JSON.stringify({ dalles: choix, entite, libelle }) });
      router.push(`/projets/${r.id}`);
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Extraction impossible.");
      setEnvoi(false);
    }
  }

  return (
    <Modal large open onOpenChange={(o) => !o && onClose()} title="Extraire des dalles vers un nouveau projet"
      description={`Le nouveau projet reprend la fiche de ${projet.code} (client, adresse, type, commercial). Les dalles partent avec toutes leurs informations et reçoivent de nouvelles références. Les devis non validés de ce projet les perdent ; un devis validé garde ses lignes.`}
      footer={
        <>
          <Button variant="outline" onClick={onClose}>Annuler</Button>
          <Button disabled={envoi || choix.length === 0 || libelle.trim().length < 2} onClick={extraire}>
            Extraire {choix.length > 0 ? `${choix.length} dalle${choix.length > 1 ? "s" : ""}` : ""}
          </Button>
        </>
      }>
      <fieldset>
        <legend className="mb-2 text-[13px] font-semibold text-secondaire">Dalles à extraire</legend>
        <ul className="max-h-64 divide-y divide-bordure overflow-y-auto rounded-lg border border-bordure">
          {dalles.map((d) => {
            const commencee = d.etapesFaites >= RECEPTION_COFFRAGE;
            return (
              <li key={d.id}>
                <label className={cn("flex items-center gap-3 px-3 py-2", commencee ? "cursor-not-allowed text-attenue" : "cursor-pointer hover:bg-fond")}>
                  <input type="checkbox" className="h-4 w-4 accent-marine" disabled={commencee} checked={choix.includes(d.id)}
                    onChange={(e) => setChoix((c) => e.target.checked ? [...c, d.id] : c.filter((x) => x !== d.id))} />
                  <span className="font-display font-semibold">{d.reference}</span>
                  {d.emplacement && <span className="text-[13px] text-secondaire">{d.emplacement}</span>}
                  {commencee && <span className="ml-auto text-[12px]">Chantier commencé : reste dans le projet</span>}
                </label>
              </li>
            );
          })}
        </ul>
        {libres.length > 1 && (
          <button type="button" className="mt-1.5 cursor-pointer text-[13px] font-semibold text-marine hover:underline"
            onClick={() => setChoix(choix.length === libres.length ? [] : libres.map((d) => d.id))}>
            {choix.length === libres.length ? "Tout décocher" : "Tout cocher"}
          </button>
        )}
      </fieldset>
      <div className="mt-4 grid gap-3 sm:grid-cols-2">
        <Field label="Libellé du nouveau projet"><Input value={libelle} onChange={(e) => setLibelle(e.target.value)} /></Field>
        <div>
          <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Entité du nouveau projet</div>
          <div className="flex gap-2" role="radiogroup" aria-label="Entité du nouveau projet">
            {entites.map((e) => (
              <button key={e.code} type="button" role="radio" aria-checked={entite === e.code} onClick={() => setEntite(e.code)}
                className={cn("h-9 flex-1 cursor-pointer rounded-lg border px-3 text-[13px]", entite === e.code ? "border-marine bg-marine/5 font-semibold text-marine ring-1 ring-marine" : "border-bordure-forte")}>
                {e.label}
              </button>
            ))}
          </div>
        </div>
      </div>
      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}
