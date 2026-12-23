"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { ArrowRight, FileCheck2, Pencil, Play, RotateCcw, Send, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutLire, useAuth } from "@/lib/auth";
import { AvisActualisation, useActualisation } from "@/lib/temps-reel";
import { formatDate, formatDateHeure } from "@/lib/utils";
import { Documents } from "@/components/documents";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { ProjetSheet } from "../projets/projet-sheet";
import type { Referentiel } from "../projets/types";
import { DemandeForm } from "./demande-form";
import { TEXTE_ALERTE, TON_ETAT, type DemandeDetail, type ReferentielPlanning } from "./types";

/** Panneau d'une demande : état, gestes, affectation, informations et fichiers. */
export function DemandeSheet({ id, referentiel, aujourdhui, manques, onClose }: { id: string; referentiel: ReferentielPlanning; aujourdhui: string; manques: string[]; onClose: () => void }) {
  const router = useRouter();
  const { user } = useAuth();
  const [d, setD] = useState<DemandeDetail | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [edition, setEdition] = useState(false);
  const [annulation, setAnnulation] = useState(false);
  const [motif, setMotif] = useState("");
  const [projet, setProjet] = useState<Referentiel | null>(null);
  const [fichiers, setFichiers] = useState(0);
  const [affectationModifiee, setAffectationModifiee] = useState(false);

  const charger = useCallback(() => api<DemandeDetail>(`/planning/${id}`).then((x) => { setD(x); setErreur(""); })
    .catch((e) => { setErreur(e instanceof ApiError && e.status === 404 ? "Cette demande n'existe pas, ou elle ne vous est pas ouverte." : e instanceof ApiError ? e.message : "Chargement impossible."); if (e instanceof ApiError && e.status === 404) setD(null); }), [id]);
  useEffect(() => { void charger(); }, [charger]);
  const { enAttente, actualiser } = useActualisation([`DemandePlanning:${id}`, `cible:${id}`], (dIci) => { void charger(); if (!dIci) setFichiers((n) => n + 1); },
    { retenir: () => affectationModifiee || edition || !!projet });

  async function agir(chemin: string, corps?: object) {
    setEnvoi(true); setErreur("");
    try {
      setD(await api<DemandeDetail>(`/planning/${id}/${chemin}`, { method: "POST", body: JSON.stringify(corps ?? {}) }));
      setAnnulation(false); setMotif("");
    } catch (e) { setErreur(e instanceof ApiError ? e.errors?.motif?.[0] ?? e.message : "Action impossible."); }
    finally { setEnvoi(false); }
  }

  async function transformer() {
    setErreur("");
    try { setProjet(await api<Referentiel>("/projets/referentiel")); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Chargement impossible."); }
  }

  const ddv = d?.demandeDevis;
  const infos: [string, string | null][] = d ? [
    ["Client", d.client], ["Ville", d.ville], ["Commercial", d.commercial], ["Société", d.entite && `${d.entite} · ${d.entiteLabel}`],
    ["Date d'entrée", formatDate(d.dateEntree)], ["Enregistrée par", `${d.creePar}, le ${formatDateHeure(d.creeLe)}`],
    ...(d.commenceLe ? [["Commencée par", `${d.commencePar}, le ${formatDateHeure(d.commenceLe)}`] as [string, string]] : []),
    ...(d.envoyeeLe ? [["Envoyée par", `${d.envoyeePar}, le ${formatDateHeure(d.envoyeeLe)}${d.envoyeeParDevis ? " (envoi du devis)" : ""}`] as [string, string]] : []),
    ["Description", d.description], ["Remarque", d.remarque],
  ] : [];
  const g = d?.gestes;

  return (
    <>
      <Sheet open onOpenChange={(o) => !o && onClose()} title={d?.libelle ?? "Demande"} description={d ? [d.client, d.ville].filter(Boolean).join(" · ") || "Client non renseigné" : undefined}
        footer={g && (g.decider || g.annuler || g.retablir || g.annulerEnvoi || g.transformer || g.envoyer || g.commencer) ? <>
          {g.decider && ddv && <Button asChild><Link href={`/demandes-devis/${ddv.id}`}><FileCheck2 size={15} />Valider ou annuler la demande de devis</Link></Button>}
          {g.annuler && <Button variant="outline" disabled={envoi} className="sm:mr-auto" onClick={() => { setErreur(""); setAnnulation(true); }}><X size={15} />Annuler la demande</Button>}
          {g.retablir && <Button disabled={envoi} onClick={() => agir("retablir")}><RotateCcw size={15} />Rétablir</Button>}
          {g.annulerEnvoi && <Button variant="outline" disabled={envoi} onClick={() => agir("annuler-envoi")}><RotateCcw size={15} />Annuler l&apos;envoi</Button>}
          {g.envoyer && <Button variant="outline" disabled={envoi} onClick={() => agir("envoyer")}><Send size={15} />Marquer envoyée</Button>}
          {g.transformer && <Button disabled={envoi} onClick={transformer}><ArrowRight size={15} />Transformer en projet</Button>}
          {g.commencer && <Button disabled={envoi} onClick={() => agir("commencer")}><Play size={15} />Commencer</Button>}
        </> : undefined}>
        {erreur && !annulation && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
        {manques.length > 0 && <div role="alert" className="mb-4 rounded-lg bg-orange-fond px-4 py-3 text-orange-texte">La demande est enregistrée, mais ces fichiers n&apos;ont pas été déposés : {manques.join(", ")}. Déposez-les à nouveau ci-dessous.</div>}
        {!d && !erreur && <AttenteLignes lignes={5} />}
        {d && (
          <div className="space-y-6">
            <AvisActualisation visible={enAttente} onActualiser={() => { setAffectationModifiee(false); actualiser(); }} sujet="cette demande" />
            <div className="flex flex-wrap items-center gap-2">
              <Badge ton={TON_ETAT[d.etat]}>{d.etatLabel}</Badge>
              {d.alerte !== "aucune" && <Badge ton={d.alerte === "retard" ? "rouge" : "orange"}>{TEXTE_ALERTE[d.alerte]}</Badge>}
              <span className="text-[13px] text-secondaire">{!d.dateLimite ? "Sans date limite" : ["envoyee", "annulee"].includes(d.etat) ? `Date limite : ${formatDate(d.dateLimite)}` : `À envoyer le ${formatDate(d.dateLimite)} au plus tard`}</span>
            </div>

            {ddv && (
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg bg-violet-fond px-4 py-3 text-violet-texte">
                <div className="min-w-0 flex-1 basis-56">
                  <div className="font-semibold">Demande de devis <span className="font-display">{ddv.code}</span></div>
                  <div className="text-[13px]">{ddv.enAttente ? "Elle attend la décision du chef de projet, sur l'écran de la demande de devis. Ingénieur et date limite s'y fixent à la validation."
                    : "Ses informations et ses plans se tiennent sur l'écran de la demande de devis."}</div>
                </div>
                {ddv.visible && !d.gestes.decider && <Button asChild variant="outline" size="sm"><Link href={`/demandes-devis/${ddv.id}`}>Ouvrir la demande de devis</Link></Button>}
              </div>
            )}

            {d.etat === "annulee" && (
              <div className="rounded-lg border border-bordure-forte bg-fond px-4 py-3">
                <div className="font-semibold">Demande annulée</div>
                <div className="text-[13px] text-secondaire">Par {d.annuleePar} le {formatDateHeure(d.annuleeLe)}. Motif : {d.annulationMotif}</div>
              </div>
            )}

            {d.projet && (
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg bg-marine/5 px-4 py-3">
                <div className="min-w-0">
                  <div className="font-semibold">Devenue le projet <span className="font-display text-marine">{d.projet.code}</span></div>
                  <div className="text-[13px] text-secondaire">
                    {d.projet.supprime ? "Ce projet a été supprimé depuis ; la demande reste consultable." : `Par ${d.transformeePar} le ${formatDateHeure(d.transformeeLe)}.`}
                  </div>
                </div>
                {peutLire(user, "projets") && <Button asChild variant="outline" size="sm"><Link href={`/projets/${d.projet.id}`}>Ouvrir le projet</Link></Button>}
              </div>
            )}

            {d.projetCache && <div className="rounded-lg bg-marine/5 px-4 py-3 text-[13px] text-secondaire">Devenue un projet, passé depuis à l&apos;autre société : la demande reste consultable ici.</div>}

            {!ddv?.enAttente && <Affectation key={`affectation-${d.version}`} d={d} referentiel={referentiel} onModifie={setAffectationModifiee} onSaved={(x) => { setAffectationModifiee(false); setD(x); }} />}

            <section>
              <div className="mb-3 flex items-center justify-between gap-3">
                <h3 className="text-[15px] font-bold">Informations</h3>
                {d.gestes.modifier && <Button variant="outline" size="sm" onClick={() => setEdition(true)}><Pencil size={14} />Modifier</Button>}
              </div>
              <dl className="grid gap-x-6 gap-y-3 sm:grid-cols-2">
                {infos.map(([k, val]) => (
                  <div key={k} className={k === "Description" || k === "Remarque" ? "sm:col-span-2" : undefined}>
                    <dt className="text-[12px] font-semibold text-secondaire">{k}</dt>
                    <dd className="mt-0.5 whitespace-pre-line break-words">{val || <span className="text-attenue">Non renseigné</span>}</dd>
                  </div>
                ))}
              </dl>
            </section>

            {/* Devenue un projet, la demande montre ses documents ; ils se déposent alors sur la fiche du projet. */}
            {d.projet
              ? <Documents key={`projet-${fichiers}`} compact contexte="projet" cibleId={d.projet.id} lectureSeule titre="Documents du projet" />
              : d.projetCache ? null
              : ddv ? <Documents key={`plans-${fichiers}`} compact contexte={ddv.contexteFichiers} cibleId={ddv.id} lectureSeule titre="Plans du client" />
              : <Documents key={`demande-${fichiers}-${d.etat === "annulee"}`} compact contexte="demande_planning" cibleId={d.id} lectureSeule={d.etat === "annulee"} titre="Fichiers" />}
          </div>
        )}
      </Sheet>

      {edition && d && <DemandeForm demande={d} referentiel={referentiel} aujourdhui={aujourdhui} onClose={() => setEdition(false)} onSaved={(x) => { setD(x); setEdition(false); }} />}
      {projet && d && (
        <ProjetSheet projet={null} referentiel={projet} depuis={d} onClose={() => { setProjet(null); void charger(); }} onSaved={(p) => router.push(`/projets/${p.id}`)} />
      )}
      <Modal open={annulation} onOpenChange={(o) => { if (!o) { setAnnulation(false); setMotif(""); setErreur(""); } }} title="Annuler la demande"
        description="Elle quitte le planning et ses alertes. Le chef de projet ou le directeur peut la rétablir."
        footer={<>
          <Button variant="outline" onClick={() => { setAnnulation(false); setMotif(""); setErreur(""); }}>Fermer</Button>
          <Button variant="danger" disabled={envoi || !motif.trim()} onClick={() => agir("annuler", { motif })}>Annuler la demande</Button>
        </>}>
        <label className="block">
          <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Motif<span className="text-rouge-vif"> *</span></span>
          <textarea rows={3} autoFocus maxLength={500} value={motif} onChange={(e) => setMotif(e.target.value)}
            className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
        </label>
        {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    </>
  );
}

/** Ingénieurs et date limite : en lecture, ou modifiables par le chef de projet et le directeur. */
function Affectation({ d, referentiel, onModifie, onSaved }: { d: DemandeDetail; referentiel: ReferentielPlanning; onModifie: (m: boolean) => void; onSaved: (d: DemandeDetail) => void }) {
  const [choisis, setChoisis] = useState(d.ingenieurs.map((i) => ({ id: i.id, nom: i.nom })));
  const [limite, setLimite] = useState(d.dateLimite ?? "");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const modifie = limite !== (d.dateLimite ?? "") || choisis.map((i) => i.id).join() !== d.ingenieurs.map((i) => i.id).join();
  useEffect(() => { onModifie(modifie); }, [modifie, onModifie]);

  async function enregistrer() {
    setEnvoi(true); setErreur("");
    try {
      onSaved(await api<DemandeDetail>(`/planning/${d.id}/affectation`, { method: "PUT", body: JSON.stringify({ ingenieurIds: choisis.map((i) => i.id), dateLimite: limite || null, version: d.version }) }));
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); }
    finally { setEnvoi(false); }
  }

  if (!d.gestes.affecter) {
    return (
      <section>
        <h3 className="mb-2 text-[15px] font-bold">Ingénieurs</h3>
        {d.ingenieurs.length === 0 ? <p className="text-secondaire">Aucun ingénieur affecté.</p> : (
          <ul className="space-y-1">
            {d.ingenieurs.map((i) => <li key={i.id}><span className="font-semibold">{i.nom}</span> <span className="text-[12px] text-secondaire">affecté par {i.affectePar} le {formatDate(i.affecteLe)}</span></li>)}
          </ul>
        )}
      </section>
    );
  }

  const libres = referentiel.ingenieurs.filter((i) => i.actif && !choisis.some((c) => c.id === i.id));
  return (
    <section className="rounded-xl border border-bordure bg-fond p-4">
      <h3 className="mb-3 text-[15px] font-bold">Affectation</h3>
      {choisis.length > 0 && (
        <ul className="mb-3 flex flex-wrap gap-2">
          {choisis.map((i) => (
            <li key={i.id} className="inline-flex max-w-full items-center gap-1 rounded-full border border-bordure-forte bg-white py-0.5 pl-3 pr-1 text-[13px] font-semibold">
              <span className="truncate">{i.nom}</span>
              <button type="button" aria-label={`Retirer ${i.nom}`} onClick={() => setChoisis((l) => l.filter((x) => x.id !== i.id))}
                className="cursor-pointer rounded-full p-1.5 text-secondaire hover:bg-neutre-fond hover:text-texte"><X size={14} /></button>
            </li>
          ))}
        </ul>
      )}
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Ajouter un ingénieur">
          <Select value="" onChange={(e) => { const i = libres.find((x) => x.id === e.target.value); if (i) setChoisis((l) => [...l, { id: i.id, nom: i.nom }]); }}>
            <option value="">{libres.length > 0 ? "Choisir" : "Tous sont affectés"}</option>
            {libres.map((i) => <option key={i.id} value={i.id}>{i.nom}</option>)}
          </Select>
        </Field>
        <Field label="Date limite d'envoi"><Input type="date" value={limite} onChange={(e) => setLimite(e.target.value)} /></Field>
      </div>
      {limite && limite < d.dateEntree && <p role="status" className="mt-2 text-[13px] text-orange-texte">Cette date précède la date d&apos;entrée ({formatDate(d.dateEntree)}). Vous pouvez quand même l&apos;enregistrer.</p>}
      {erreur && <p role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</p>}
      <div className="mt-3 flex flex-wrap items-center justify-end gap-3">
        {choisis.length > 1 && <span className="mr-auto text-[12px] text-secondaire">Le premier sera proposé comme ingénieur du devis.</span>}
        <Button size="sm" disabled={!modifie || envoi} onClick={enregistrer}>{envoi ? "Enregistrement..." : "Enregistrer l'affectation"}</Button>
      </div>
    </section>
  );
}
