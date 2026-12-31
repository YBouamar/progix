"use client";

import { useState } from "react";
import { Check, Pencil, Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import type { DemandeDetail, Etiquette, ReferentielPlanning } from "./types";

/** Palette fixe (mêmes codes que l'API) : la couleur enregistrée ne sert qu'à choisir une classe, jamais à écrire un style. */
const PALETTE: Record<string, { nom: string; classe: string }> = {
  rouge: { nom: "Rouge", classe: "bg-[#c62828] text-white" },
  orange: { nom: "Orange", classe: "bg-[#f57c00] text-texte" },
  jaune: { nom: "Jaune", classe: "bg-[#fdd835] text-texte" },
  vert: { nom: "Vert", classe: "bg-[#2e7d32] text-white" },
  turquoise: { nom: "Turquoise", classe: "bg-[#00796b] text-white" },
  bleu: { nom: "Bleu", classe: "bg-[#1565c0] text-white" },
  violet: { nom: "Violet", classe: "bg-[#6a1b9a] text-white" },
  rose: { nom: "Rose", classe: "bg-[#c2185b] text-white" },
  marron: { nom: "Marron", classe: "bg-[#6d4c41] text-white" },
  gris: { nom: "Gris", classe: "bg-[#616161] text-white" },
};
const teinte = (couleur: string) => (PALETTE[couleur] ?? PALETTE.gris).classe;
const noms = (liste: Etiquette[]) => `Étiquette${liste.length > 1 ? "s" : ""} : ${liste.map((e) => e.libelle).join(", ")}`;

/** Rectangles verticaux de couleur, à poser dans un parent « relative » : un seul prend toute la hauteur, plusieurs se la partagent. */
export function Bandes({ liste, className }: { liste: Etiquette[]; className?: string }) {
  if (liste.length === 0) return null;
  return (
    <span role="img" aria-label={noms(liste)} data-bandes className={cn("absolute inset-y-0 left-0 flex w-1.5 flex-col gap-px", className)}>
      {liste.map((e) => <span key={e.id} title={e.libelle} className={cn("min-h-0 flex-1", teinte(e.couleur))} />)}
    </span>
  );
}

/** Petits rectangles côte à côte, dans une pastille de l'agenda. */
export function Marques({ liste }: { liste: Etiquette[] }) {
  if (liste.length === 0) return null;
  return (
    <span role="img" aria-label={noms(liste)} title={noms(liste)} className="mr-1 inline-flex gap-px align-[-1px]">
      {liste.map((e) => <span key={e.id} className={cn("h-3 w-1", teinte(e.couleur))} />)}
    </span>
  );
}

export function Puce({ e, className }: { e: Etiquette; className?: string }) {
  return <span className={cn("inline-flex max-w-full items-center rounded-full px-2.5 py-0.5 text-[12px] font-semibold break-words", teinte(e.couleur), className)}>{e.libelle}</span>;
}

/** Étiquettes dans la fiche d'une demande : en lecture, ou posées et retirées d'un clic par qui les gère. */
export function EtiquettesDemande({ d, referentiel, onSaved }: { d: DemandeDetail; referentiel: ReferentielPlanning; onSaved: (d: DemandeDetail) => void }) {
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const posees = new Set(d.etiquettes.map((e) => e.id));

  async function basculer(id: string) {
    setEnvoi(true); setErreur("");
    try { onSaved(await api<DemandeDetail>(`/planning/${d.id}/etiquettes/${id}`, { method: posees.has(id) ? "DELETE" : "PUT" })); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); }
    finally { setEnvoi(false); }
  }

  if (!d.gestes.etiqueter) {
    return d.etiquettes.length === 0 ? null : (
      <ul aria-label="Étiquettes" className="flex flex-wrap gap-2">{d.etiquettes.map((e) => <li key={e.id} className="max-w-full"><Puce e={e} /></li>)}</ul>
    );
  }
  return (
    <section>
      <h3 className="mb-2 text-[15px] font-bold">Étiquettes</h3>
      <div className="flex flex-wrap gap-2">
        {referentiel.etiquettes.map((e) => (
          <button key={e.id} type="button" aria-pressed={posees.has(e.id)} disabled={envoi} onClick={() => void basculer(e.id)}
            className={cn("inline-flex min-h-9 max-w-full cursor-pointer items-center gap-1.5 rounded-full border px-3 text-[13px] font-semibold",
              posees.has(e.id) ? cn("border-transparent", teinte(e.couleur)) : "border-bordure-forte bg-white hover:bg-fond")}>
            {posees.has(e.id) ? <Check size={14} aria-hidden /> : <span aria-hidden className={cn("h-3 w-3 shrink-0 rounded-full", teinte(e.couleur))} />}
            <span className="break-words">{e.libelle}</span>
          </button>
        ))}
        {referentiel.etiquettes.length === 0 && <p className="text-[13px] text-secondaire">Aucune étiquette : créez-en depuis le bouton « Étiquettes » du planning.</p>}
      </div>
      {erreur && <p role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</p>}
    </section>
  );
}

/** Fenêtre « Étiquettes » : créer, renommer, recolorer, supprimer. */
export function GestionEtiquettes({ referentiel, onChange, onClose }: { referentiel: ReferentielPlanning; onChange: () => Promise<void>; onClose: () => void }) {
  /** Étiquette en cours de modification ; null : la saisie crée une étiquette. */
  const [modifiee, setModifiee] = useState<string | null>(null);
  const [libelle, setLibelle] = useState("");
  const [couleur, setCouleur] = useState("bleu");
  const [aSupprimer, setASupprimer] = useState<ReferentielPlanning["etiquettes"][number] | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const vider = () => { setModifiee(null); setLibelle(""); setCouleur("bleu"); };

  async function agir(chemin: string, method: string, corps?: object) {
    setEnvoi(true); setErreur("");
    try {
      await api(`/planning/etiquettes${chemin}`, { method, body: corps && JSON.stringify(corps) });
      vider(); setASupprimer(null);
      await onChange();
    } catch (e) { setErreur(e instanceof ApiError ? e.errors?.libelle?.[0] ?? e.errors?.couleur?.[0] ?? e.message : "Enregistrement impossible."); }
    finally { setEnvoi(false); }
  }
  const enregistrer = () => agir(modifiee ? `/${modifiee}` : "", modifiee ? "PUT" : "POST", { libelle, couleur });

  if (aSupprimer) {
    const n = aSupprimer.demandes;
    return (
      <Modal open onOpenChange={(o) => !o && setASupprimer(null)} title={`Supprimer l'étiquette « ${aSupprimer.libelle} » ?`}
        description={n === 0 ? "Aucune demande ne la porte." : `${n} demande${n > 1 ? "s la portent : elle en sera retirée" : " la porte : elle en sera retirée"}.`}
        footer={<>
          <Button variant="outline" onClick={() => setASupprimer(null)}>Annuler</Button>
          <Button variant="danger" disabled={envoi} onClick={() => agir(`/${aSupprimer.id}`, "DELETE")}>Supprimer</Button>
        </>}>
        {erreur && <div role="alert" className="text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    );
  }
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title="Étiquettes" description="Elles se posent sur une demande depuis sa fiche."
      footer={<Button variant="outline" onClick={onClose}>Fermer</Button>}>
      <ul className="divide-y divide-bordure rounded-lg border border-bordure px-3">
        {referentiel.etiquettes.map((e) => (
          <li key={e.id} className="flex items-center gap-2 py-1.5">
            <span className="min-w-0 flex-1"><Puce e={e} /></span>
            <span className="shrink-0 text-[12px] text-secondaire">{e.demandes} demande{e.demandes > 1 ? "s" : ""}</span>
            <Button variant="ghost" size="icon" title="Modifier" aria-label={`Modifier ${e.libelle}`} onClick={() => { setModifiee(e.id); setLibelle(e.libelle); setCouleur(e.couleur); setErreur(""); }}><Pencil size={15} /></Button>
            <Button variant="ghost" size="icon" title="Supprimer" aria-label={`Supprimer ${e.libelle}`} onClick={() => { setErreur(""); vider(); setASupprimer(e); }}><Trash2 size={15} /></Button>
          </li>
        ))}
        {referentiel.etiquettes.length === 0 && <li className="py-3 text-[13px] text-secondaire">Aucune étiquette.</li>}
      </ul>
      <form className="mt-4 rounded-xl border border-bordure bg-fond p-3" onSubmit={(ev) => { ev.preventDefault(); void enregistrer(); }}>
        <Field label={modifiee ? "Libellé de l'étiquette" : "Nouvelle étiquette"}><Input maxLength={40} value={libelle} placeholder="Libellé" onChange={(e) => setLibelle(e.target.value)} /></Field>
        <div role="radiogroup" aria-label="Couleur" className="mt-3 flex flex-wrap gap-2">
          {Object.entries(PALETTE).map(([code, c]) => (
            <button key={code} type="button" role="radio" aria-checked={couleur === code} aria-label={c.nom} title={c.nom} onClick={() => setCouleur(code)}
              className={cn("flex h-9 w-9 cursor-pointer items-center justify-center rounded-full", c.classe, couleur === code && "ring-2 ring-marine ring-offset-2")}>
              {couleur === code && <Check size={16} aria-hidden />}
            </button>
          ))}
        </div>
        {erreur && <p role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</p>}
        <div className="mt-3 flex justify-end gap-2">
          {modifiee && <Button type="button" size="sm" variant="outline" onClick={() => { vider(); setErreur(""); }}>Abandonner</Button>}
          <Button size="sm" type="submit" disabled={envoi || !libelle.trim()}>{modifiee ? "Enregistrer" : "Ajouter"}</Button>
        </div>
      </form>
    </Modal>
  );
}
