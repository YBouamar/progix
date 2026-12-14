"use client";

import { useState } from "react";
import { Check, History, Wand2, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate, formatDateHeure, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Documents } from "@/components/documents";
import { AIDE_CHARGE, libelleCharge, trierParCharge, type Charges } from "@/lib/charge";
import { GenerationFondPlan } from "./fond-plan";

export type Etude = {
  dalleId: string; projetId: string; projetCode: string; projetLibelle: string; ville: string | null;
  reference: string; niveauLabel: string; surface: number; etat: "a_affecter" | "en_cours" | "terminee"; etatLabel: string;
  ingenieurs: { userId: string; nom: string; depuis: string }[]; pieces: string[];
  /** Ingénieurs du projet dans ses deux rôles (décidé le 2026-12-14). */
  ingenieurDevis: string | null; ingenieurExecution: string | null;
  termineeLe: string | null; termineePar: string | null; peutTerminer: boolean; peutRouvrir: boolean; peutModifierIngenieurs: boolean; peutDeposer: boolean;
};
export type Piece = { code: string; label: string };
export type Personne = { id: string; nom: string };
type Detail = { etude: Etude; historique: { nom: string; par: string; debut: string; fin: string | null; retirePar: string | null }[] };

export const TON_ETUDE = { a_affecter: "orange", en_cours: "violet", terminee: "vert" } as const;

/** Les quatre pièces de l'étude, dans l'ordre du travail : pleine quand un fichier est déposé. */
export function Pieces({ pieces, deposees }: { pieces: Piece[]; deposees: string[] }) {
  const nb = pieces.filter((p) => deposees.includes(p.code)).length;
  return (
    <div className="flex items-center gap-0.5" title={pieces.map((p) => `${p.label} : ${deposees.includes(p.code) ? "déposé" : "manquant"}`).join("\n")}>
      {pieces.map((p) => (
        <span key={p.code} aria-hidden className={cn("h-2 w-5 rounded-sm", deposees.includes(p.code) ? "bg-[#1e9e58]" : "bg-bordure")} />
      ))}
      <span className="ml-1.5 font-display text-[12px] font-bold text-secondaire">{nb}/{pieces.length}</span>
    </div>
  );
}

/**
 * Étude d'une dalle dans le dossier d'étude du projet : ingénieurs de l'étude, les quatre pièces dans l'ordre du travail
 * (plan de coffrage, fond de plan avec sa génération, sortie ADAPT, plan de principe), clôture et réouverture.
 */
/** `charges` : charge des ingénieurs proposés (en cours, délai moyen), lue une fois par la page pour toutes les dalles (décidé le 2026-12-14). */
export function EtudeDalleBloc({ initiale, pieces, ingenieurs, onChange, charges = null }: {
  initiale: Etude; pieces: Piece[]; ingenieurs: Personne[]; onChange?: () => void; charges?: Charges | null;
}) {
  const [e, setE] = useState(initiale);
  const [historique, setHistorique] = useState<Detail["historique"] | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [confirmation, setConfirmation] = useState(false);
  // Les blocs de pièces sont rechargés après chaque action : leurs droits de dépôt en dépendent.
  const [version, setVersion] = useState(0);
  const [generation, setGeneration] = useState(false);
  const dalleId = e.dalleId;

  async function agir(chemin: string, corps?: object) {
    setEnvoi(true); setErreur("");
    try {
      const d = await api<Detail>(`/etudes/${dalleId}/${chemin}`, { method: "POST", body: JSON.stringify(corps ?? {}) });
      setE(d.etude);
      if (historique) setHistorique(d.historique);
      setVersion((v) => v + 1);
      onChange?.();
    } catch (err) {
      setErreur(err instanceof ApiError ? err.message : "Action impossible.");
    } finally {
      setEnvoi(false); setConfirmation(false);
    }
  }

  async function basculerHistorique() {
    if (historique) { setHistorique(null); return; }
    try { setHistorique((await api<Detail>(`/etudes/${dalleId}`)).historique); }
    catch (err) { setErreur(err instanceof ApiError ? err.message : "Chargement impossible."); }
  }

  const libres = trierParCharge(ingenieurs.filter((i) => !e.ingenieurs.some((x) => x.userId === i.id)), charges);

  return (
    <section id={`dalle-${dalleId}`} className="scroll-mt-24 rounded-xl border border-bordure bg-white p-4 md:p-6">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="font-display text-[16px] font-bold text-marine">{e.reference}</h3>
        <span className="text-[13px] text-secondaire">{[e.niveauLabel, e.surface > 0 ? formatSurface(e.surface) : "Surface à renseigner"].join(" · ")}</span>
        <Badge ton={TON_ETUDE[e.etat]}>{e.etatLabel}</Badge>
        <span className="ml-auto flex flex-wrap gap-2">
          {e.peutRouvrir && <Button variant="outline" size="sm" disabled={envoi} onClick={() => agir("rouvrir")}>Rouvrir l&apos;étude</Button>}
          {e.peutTerminer && <Button size="sm" disabled={envoi} onClick={() => setConfirmation(true)}><Check size={15} />Déclarer l&apos;étude terminée</Button>}
        </span>
      </div>
      {e.termineeLe && <p className="mt-1 text-[13px] text-secondaire">Terminée par {e.termineePar} le {formatDateHeure(e.termineeLe)}. Les pièces sont figées.</p>}
      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}

      <div className="mt-4">
        <div className="text-[12px] font-semibold text-attenue">Ingénieurs de l&apos;étude de la dalle</div>
        {e.ingenieurs.length === 0 ? (
          <p className="mt-1 text-[13px] text-secondaire">
            Aucun ingénieur n&apos;est affecté. {e.peutModifierIngenieurs ? "Choisissez-en un ci-dessous." : "L'ingénieur en chef, le chef de projet ou le directeur affecte les ingénieurs."}
          </p>
        ) : (
          <ul className="mt-2 flex flex-wrap gap-2">
            {e.ingenieurs.map((i) => (
              <li key={i.userId} className="flex items-center gap-1.5 rounded-full border border-bordure-forte bg-fond py-1 pl-3 pr-1.5 text-[13px] font-semibold">
                {i.nom}
                <span className="font-normal text-secondaire">depuis le {formatDate(i.depuis)}</span>
                {e.peutModifierIngenieurs ? (
                  <button type="button" disabled={envoi} aria-label={`Retirer ${i.nom} de l'étude`} title="Retirer de l'étude"
                    onClick={() => agir(`ingenieurs/${i.userId}/retirer`)}
                    className="cursor-pointer rounded-full p-1 text-secondaire hover:bg-rouge-fond hover:text-rouge-texte"><X size={14} /></button>
                ) : <span className="w-1.5" />}
              </li>
            ))}
          </ul>
        )}
        <div className="mt-2 flex flex-wrap items-center gap-3">
          {e.peutModifierIngenieurs && libres.length > 0 && (
            <Select className="h-9 w-full max-w-full text-[13px] sm:w-auto" value="" disabled={envoi} aria-label={`Affecter un ingénieur à l'étude de ${e.reference}`}
              onChange={(ev) => { if (ev.target.value) agir("ingenieurs", { userId: ev.target.value }); }}>
              <option value="">Affecter un ingénieur</option>
              {libres.map((i) => <option key={i.id} value={i.id}>{libelleCharge(i.nom, charges?.get(i.id))}</option>)}
            </Select>
          )}
          {e.peutModifierIngenieurs && libres.length > 0 && charges && <span className="text-[12px] text-attenue">{AIDE_CHARGE}</span>}
          <button type="button" onClick={basculerHistorique} aria-expanded={!!historique}
            className="inline-flex cursor-pointer items-center gap-1.5 text-[13px] font-semibold text-marine hover:underline">
            <History size={14} />{historique ? "Masquer l'historique" : "Historique des affectations"}
          </button>
        </div>
        {historique && (
          historique.length === 0 ? <p className="mt-2 text-[13px] text-attenue">Aucune affectation pour l&apos;instant.</p> : (
            <ul className="mt-2 divide-y divide-bordure text-[13px]">
              {historique.map((h, i) => (
                <li key={i} className="py-1.5">
                  <span className="font-semibold">{h.nom}</span>, affecté par {h.par} le {formatDate(h.debut)}
                  {h.fin && <span className="text-secondaire">, retiré par {h.retirePar} le {formatDate(h.fin)}</span>}
                </li>
              ))}
            </ul>
          )
        )}
      </div>

      <div className="mt-5">
        <div className="text-[12px] font-semibold text-attenue">Pièces de l&apos;étude</div>
        <p className="mt-0.5 text-[13px] text-secondaire">Dans l&apos;ordre du travail : le plan reçu du client, le fond de plan préparé pour ADAPT, la sortie du calcul, puis le plan de principe.</p>
        <ol className="mt-3 grid gap-3 lg:grid-cols-2">
          {pieces.map((p, i) => (
            <li key={p.code} className="rounded-lg border border-bordure p-4">
              <Documents compact key={`${p.code}-${version}`} contexte="etude_dalle" cibleId={dalleId} categorie={p.code} titre={`${i + 1}. ${p.label}`} />
              {p.code === "fond_plan" && e.peutDeposer && (
                <div className="mt-3 flex flex-wrap items-center gap-3">
                  <Button variant="outline" size="sm" onClick={() => setGeneration(true)}><Wand2 size={15} />Générer depuis le plan de coffrage</Button>
                  <span className="text-[12px] text-attenue">Dalle, poteaux, voiles et réservations proposés, à vérifier avant le dépôt.</span>
                </div>
              )}
            </li>
          ))}
        </ol>
      </div>

      {generation && (
        <GenerationFondPlan dalleId={dalleId} reference={e.reference} onClose={() => setGeneration(false)}
          onDepose={() => { setGeneration(false); setVersion((v) => v + 1); onChange?.(); }} />
      )}

      <Modal open={confirmation} onOpenChange={setConfirmation} title="Déclarer l'étude terminée"
        description="Les pièces de l'étude seront figées et ses ingénieurs ne pourront plus être changés. L'ingénieur en chef, le chef de projet ou le directeur peut rouvrir l'étude."
        footer={
          <>
            <Button variant="outline" onClick={() => setConfirmation(false)}>Annuler</Button>
            <Button disabled={envoi} onClick={() => agir("terminer")}>Déclarer terminée</Button>
          </>
        } />
    </section>
  );
}
