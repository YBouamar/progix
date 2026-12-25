"use client";

import { useState } from "react";
import { Check } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatDateHeure, formatDH } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { niveauDalle, NomDalle } from "@/components/dalle";
import { type Ligne, signeEcart } from "./ecarts-pre-execution";

/** Accord donné sur une dalle plus chère que le devis : il ne vaut que pour ces deux montants. */
export type Accord = { id: string; par: string; le: string; commentaire: string | null; montantDevis: number; montantPreExecution: number };

/** Sous le nom d'une dalle plus chère que le devis : à valider, par qui, ou l'accord donné. Les accords passés restent lisibles. */
export function EtatDepassement({ d, peutValider, onValider }: { d: Ligne; peutValider: boolean; onValider: () => void }) {
  const passes = d.accords.filter((a) => a.id !== d.accord?.id);
  return (
    <div data-depassement={d.aValider ? "a_valider" : "valide"} className="mt-1 space-y-1 whitespace-normal text-[12px] font-normal leading-tight">
      {d.aValider ? <>
        <Badge ton="rouge" className="md:rounded-lg md:leading-tight">Plus chère que le devis&nbsp;: à&nbsp;valider</Badge>
        {peutValider
          ? <Button size="sm" className="h-auto min-h-7 whitespace-normal px-2 py-1 text-[12px] leading-tight max-md:min-h-11 max-md:w-full max-md:text-[13px]" onClick={onValider} aria-label={`Valider le dépassement de la dalle ${d.reference}`}>Valider le dépassement</Button>
          : <div className="text-secondaire">Par le responsable administratif ou le chef de projet</div>}
      </> : d.accord && <>
        <div className="font-semibold text-vert-texte">Dépassement validé par {d.accord.par} le {formatDate(d.accord.le)}</div>
        {d.accord.commentaire && <div className="line-clamp-3 break-words text-secondaire" title={d.accord.commentaire}>{d.accord.commentaire}</div>}
      </>}
      {passes.length > 0 && (
        <details>
          <summary className="cursor-pointer text-secondaire">Accords précédents ({passes.length})</summary>
          <ul className="mt-1 space-y-1 text-[11px] text-secondaire">
            {passes.map((a) => <li key={a.id} className="break-words">{formatDateHeure(a.le)}, {a.par} : devis {formatDH(a.montantDevis)}, pré-exécution {formatDH(a.montantPreExecution)}{a.commentaire ? `. ${a.commentaire}` : ""}</li>)}
          </ul>
        </details>
      )}
    </div>
  );
}

/** Accord sur une ou plusieurs dalles : montants, motif de l'ingénieur, commentaire facultatif. Les montants vus partent avec l'accord. */
export function ValiderDepassements({ base, lignes, onClose, onFait, onPerime }: {
  base: string; lignes: Ligne[]; onClose: () => void; onFait: (comparaison: unknown) => void;
  /** Accord refusé : les montants ont pu changer, la comparaison est relue. */
  onPerime: () => void;
}) {
  const [exclues, setExclues] = useState<string[]>([]);
  const [commentaire, setCommentaire] = useState("");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const plusieurs = lignes.length > 1;
  const retenues = lignes.filter((d) => !plusieurs || !exclues.includes(d.dalleId));
  const enregistrer = async () => {
    setEnvoi(true); setErreur("");
    try {
      const dalles = retenues.map((d) => ({ dalleId: d.dalleId, montantDevis: d.devis!.montantHT, montantPreExecution: d.preExecution!.montantHT }));
      onFait(await api(`${base}/depassements/valider`, { method: "POST", body: JSON.stringify({ dalles, commentaire }) }));
      onClose();
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); onPerime(); }
    finally { setEnvoi(false); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title={plusieurs ? "Valider les dépassements" : lignes[0] ? `Valider le dépassement · ${niveauDalle(lignes[0])}` : "Valider le dépassement"}
      description="La pré-exécution coûte plus cher que le devis. Votre accord vaut pour ces montants : s'ils changent, un nouvel accord sera demandé."
      footer={<><Button variant="outline" onClick={onClose}>Fermer</Button><Button disabled={envoi || retenues.length === 0} onClick={enregistrer}><Check size={15} />{plusieurs ? `Valider (${retenues.length})` : "Valider"}</Button></>}>
      {lignes.length === 0 && <p className="text-[13px] text-secondaire">Plus aucun dépassement à valider.</p>}
      <ul className="divide-y divide-bordure">
        {lignes.map((d) => {
          const motif = d.ecarts.find((e) => e.nature === "prix")?.motifs[0];
          const Cadre = plusieurs ? "label" : "div";
          return (
            <li key={d.dalleId}>
              <Cadre className={plusieurs ? "flex min-h-11 cursor-pointer items-start gap-3 py-2.5" : "py-1"}>
                {plusieurs && <input type="checkbox" className="mt-1 h-4 w-4 shrink-0 accent-marine" checked={!exclues.includes(d.dalleId)}
                  onChange={(e) => setExclues((x) => e.target.checked ? x.filter((id) => id !== d.dalleId) : [...x, d.dalleId])} />}
                <div className="min-w-0 flex-1 text-[13px]">
                  <NomDalle reference={d.reference} emplacement={d.emplacement} />
                  <div className="mt-1 text-secondaire">Devis {formatDH(d.devis!.montantHT)} HT</div>
                  <div className="text-secondaire">Pré-exécution {formatDH(d.preExecution!.montantHT)} HT</div>
                  <div className="font-display font-bold text-rouge-texte">{signeEcart(d.ecart!.montantHT, formatDH)}</div>
                  <div className="mt-0.5 whitespace-pre-line break-words">{motif ? <>Motif de {motif.par} : {motif.texte}</> : <span className="text-attenue">Aucun motif donné.</span>}</div>
                </div>
              </Cadre>
            </li>
          );
        })}
      </ul>
      <label className="mt-3 block">
        <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Commentaire (facultatif)</span>
        <textarea rows={2} maxLength={1000} value={commentaire} onChange={(e) => setCommentaire(e.target.value)}
          className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm max-md:text-[16px] focus:border-marine focus:outline-none" />
      </label>
      {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}
