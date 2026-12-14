"use client";

import { useState } from "react";
import { Check, History, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatDateHeure, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { AIDE_CHARGE, libelleCharge, trierParCharge, type Charges } from "@/lib/charge";
import { ChampLancement, Lancement, aujourdhui } from "@/components/lancement";

export type Etude = {
  dalleId: string; projetId: string; projetCode: string; projetLibelle: string; ville: string | null;
  reference: string; niveauLabel: string; surface: number; etat: "a_affecter" | "en_cours" | "terminee"; etatLabel: string;
  /** `lancement` : date de lancement de l'étude (planification, décidée le 2026-12-14). */
  ingenieurs: { userId: string; nom: string; depuis: string; lancement: string }[];
  /** Ingénieurs du projet dans ses deux rôles (décidé le 2026-12-14). */
  ingenieurDevis: string | null; ingenieurExecution: string | null;
  termineeLe: string | null; termineePar: string | null; peutTerminer: boolean; peutRouvrir: boolean; peutModifierIngenieurs: boolean; peutDeposer: boolean;
};
export type Personne = { id: string; nom: string };
type Detail = { etude: Etude; historique: { nom: string; par: string; debut: string; fin: string | null; retirePar: string | null; lancement: string }[] };

export const TON_ETUDE = { a_affecter: "orange", en_cours: "violet", terminee: "vert" } as const;

/**
 * Étude d'une dalle, dans la section Devis de la fiche projet : ingénieurs de l'étude, clôture, réouverture et historique.
 * Les quatre pièces d'étude ne s'affichent plus (décidé le 2026-12-14) ; leurs fichiers restent en base.
 * `charges` : charge des ingénieurs proposés (en cours, délai moyen), lue une fois par la page pour toutes les dalles (décidé le 2026-12-14). */
export function EtudeDalleBloc({ initiale, ingenieurs, onChange, charges = null }: {
  initiale: Etude; ingenieurs: Personne[]; onChange?: () => void; charges?: Charges | null;
}) {
  const [e, setE] = useState(initiale);
  const [historique, setHistorique] = useState<Detail["historique"] | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [confirmation, setConfirmation] = useState(false);
  const [lancement, setLancement] = useState(aujourdhui());
  const dalleId = e.dalleId;

  async function agir(chemin: string, corps?: object, method = "POST") {
    setEnvoi(true); setErreur("");
    try {
      const d = await api<Detail>(`/etudes/${dalleId}/${chemin}`, { method, body: JSON.stringify(corps ?? {}) });
      setE(d.etude);
      if (historique) setHistorique(d.historique);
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
    <section id={`dalle-${dalleId}`} className="scroll-mt-24 rounded-lg border border-bordure p-4">
      <div className="flex flex-wrap items-center gap-2">
        <h4 className="font-display text-[15px] font-bold text-marine">{e.reference}</h4>
        <span className="text-[13px] text-secondaire">{[e.niveauLabel, e.surface > 0 ? formatSurface(e.surface) : "Surface à renseigner"].join(" · ")}</span>
        <Badge ton={TON_ETUDE[e.etat]}>{e.etatLabel}</Badge>
        <span className="ml-auto flex flex-wrap gap-2">
          {e.peutRouvrir && <Button variant="outline" size="sm" disabled={envoi} onClick={() => agir("rouvrir")}>Rouvrir l&apos;étude</Button>}
          {e.peutTerminer && <Button size="sm" disabled={envoi} onClick={() => setConfirmation(true)}><Check size={15} />Déclarer l&apos;étude terminée</Button>}
        </span>
      </div>
      {e.termineeLe && <p className="mt-1 text-[13px] text-secondaire">Terminée par {e.termineePar} le {formatDateHeure(e.termineeLe)}.</p>}
      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}

      <div className="mt-3">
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
                <span className="font-normal text-secondaire">depuis le {formatDate(i.depuis)} ·{" "}
                  <Lancement date={i.lancement} modifiable={e.peutModifierIngenieurs} onEnregistrer={(date) => agir(`ingenieurs/${i.userId}/lancement`, { date }, "PUT")} />
                </span>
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
          {e.peutModifierIngenieurs && libres.length > 0 && <ChampLancement valeur={lancement} onChange={setLancement} />}
          {e.peutModifierIngenieurs && libres.length > 0 && (
            <Select className="h-9 w-full max-w-full text-[13px] sm:w-auto" value="" disabled={envoi} aria-label={`Affecter un ingénieur à l'étude de ${e.reference}`}
              onChange={(ev) => { if (ev.target.value) agir("ingenieurs", { userId: ev.target.value, lancement }); }}>
              <option value="">Affecter un ingénieur à l&apos;étude de la dalle</option>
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
                  <span className="font-semibold">{h.nom}</span>, affecté par {h.par} le {formatDate(h.debut)}, lancé le {formatDate(h.lancement)}
                  {h.fin && <span className="text-secondaire">, retiré par {h.retirePar} le {formatDate(h.fin)}</span>}
                </li>
              ))}
            </ul>
          )
        )}
      </div>

      <Modal open={confirmation} onOpenChange={setConfirmation} title="Déclarer l'étude terminée"
        description="Les ingénieurs de l'étude ne pourront plus être changés. L'ingénieur en chef, le chef de projet ou le directeur peut rouvrir l'étude."
        footer={
          <>
            <Button variant="outline" onClick={() => setConfirmation(false)}>Annuler</Button>
            <Button disabled={envoi} onClick={() => agir("terminer")}>Déclarer terminée</Button>
          </>
        } />
    </section>
  );
}
