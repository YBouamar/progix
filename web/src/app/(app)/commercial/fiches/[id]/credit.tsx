"use client";

import { useCallback, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { api } from "@/lib/api";
import { filtrerDecimal, formatDate, formatDH, lireNombre } from "@/lib/utils";
import { Documents } from "@/components/documents";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { ETAPES_OUVERTURE, STATUTS_PLAFOND } from "../../commun/libelles";
import { BandeauMessage, Carte, texteErreur } from "../../parametres/utilitaires";
import { type Conflit, lireConflit, PanneauDoublons } from "../../prospects/prospect-sheet";

// ---------- Types des réponses de /commercial/credit, /commercial/ouvertures et /commercial/plafonds

export type Ouverture = {
  id: string; ficheId: string; entite: string; entiteLibelle: string; etape: string; etapeLibelle: string;
  demandeParNom: string | null; demandeLe: string; commentaire: string | null;
  validationLe: string | null; revueLe: string | null; saisieLe: string | null;
  validationParNom?: string | null; revueParNom?: string | null; saisieParNom?: string | null;
  droits: { peutTraiter: boolean };
};

export type DemandePlafond = {
  id: string; ficheId: string; entite: string; entiteLibelle: string; statut: string; demandeurNom: string | null; demandeLe: string;
  plafondActuel: number | null; montantDemande: number; modaliteDemandee: string | null; garantie: string; garantieLibelle: string; garantieDetail: string | null;
  motif: string | null; avisDC: string | null; avisDCFavorable: boolean | null; avisDCLe: string | null; avisDCParNom?: string | null;
  montantAccorde: number | null; modaliteAccordee: string | null; conditions: string | null; decisionLe: string | null; decisionParNom?: string | null;
  droits: { peutDonnerAvis: boolean; peutDecider: boolean };
};

type SocieteCredit = {
  entite: string; libelle: string;
  conditions: { plafondCredit: number | null; plafondModalite: string | null; codeClient: string | null; compteOuvertLe: string | null };
  ouverture: Ouverture | null;
  demandesPlafond: DemandePlafond[];
  droits: { peutDemanderOuverture: boolean; peutDemanderPlafond: boolean };
};

type SyntheseCredit = { identiteManquante: string[]; societes: SocieteCredit[] };
type OptionsCredit = { garanties: { code: string; libelle: string }[] };

const CHAMP_TEXTE = "w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15 aria-[invalid=true]:border-rouge-vif";

const Valeur = ({ label, children }: { label: string; children?: React.ReactNode }) => (
  <div>
    <dt className="text-[12px] font-semibold uppercase tracking-wide text-attenue">{label}</dt>
    <dd className="mt-0.5 text-sm">{children || <span className="text-attenue">-</span>}</dd>
  </div>
);

/** Les trois étapes de l'ouverture de compte, dans l'ordre, avec la date et l'auteur de celles qui sont faites. */
function EtapesOuverture({ o }: { o: Ouverture }) {
  const etapes: [string, string, string | null, string | null | undefined][] = [
    ["validation_manager", "Manager commercial", o.validationLe, o.validationParNom],
    ["revue_ressources", "Direction des ressources", o.revueLe, o.revueParNom],
    ["saisie_comptabilite", "Comptabilité client", o.saisieLe, o.saisieParNom],
  ];
  return (
    <ol className="mt-3 grid gap-2 sm:grid-cols-3">
      {etapes.map(([code, label, le, par]) => {
        const courante = o.etape === code;
        return (
          <li key={code} className={`rounded-lg border px-3 py-2 text-[13px] ${le ? "border-vert-texte/30 bg-vert-fond" : courante ? "border-orange-texte/40 bg-orange-fond" : "border-bordure"}`}>
            <div className="font-semibold">{label}</div>
            <div className="text-[12px] text-secondaire">{le ? `Fait le ${formatDate(le)}${par ? ` par ${par}` : ""}` : courante ? "En attente" : "À venir"}</div>
          </li>
        );
      })}
    </ol>
  );
}

/**
 * Crédit client par société (D13) : plafond et code en vigueur, ouverture de compte avec ses étapes, demandes de plafond avec avis et décision.
 * Chaque action se juge côté serveur par sa fonctionnalité ; les boutons ne s'affichent que si l'API dit que la personne peut agir.
 */
export function Credit({ ficheId, recharger }: { ficheId: string; recharger: () => Promise<void> }) {
  const [synthese, setSynthese] = useState<SyntheseCredit | null>(null);
  const [options, setOptions] = useState<OptionsCredit | null>(null);
  const [actif, setActif] = useState(false);
  const [ouvertureDe, setOuvertureDe] = useState<string | null>(null);
  const [plafondDe, setPlafondDe] = useState<string | null>(null);
  const [traiter, setTraiter] = useState<Ouverture | null>(null);
  const [avis, setAvis] = useState<DemandePlafond | null>(null);
  const [decision, setDecision] = useState<DemandePlafond | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);

  const charger = useCallback(async () => {
    try { setSynthese(await api<SyntheseCredit>(`/commercial/credit/fiches/${ficheId}`)); setActif(true); }
    catch { setActif(false); }
  }, [ficheId]);
  useEffect(() => { charger(); }, [charger]);
  useEffect(() => { api<OptionsCredit>("/commercial/credit/options").then(setOptions).catch(() => setOptions(null)); }, []);

  // Après une action : la synthèse, puis la fiche (conditions, chronologie, statut client).
  const apres = async (texte: string) => { setMessage({ ok: true, texte }); await charger(); await recharger(); };

  if (!actif || !synthese) return null;
  return (
    <Carte titre="Crédit client" aide="Ouverture de compte et plafond de crédit, chez chaque société. Rien ne se bloque : ces demandes alimentent les alertes et les conditions.">
      <BandeauMessage message={message} />
      {synthese.identiteManquante.length > 0 && synthese.societes.some((s) => s.droits.peutDemanderOuverture === false && !s.ouverture) && (
        <p className="mb-3 rounded-lg bg-orange-fond px-4 py-2.5 text-[13px] text-orange-texte">
          Pour demander l&apos;ouverture d&apos;un compte, renseignez d&apos;abord dans la fiche : {synthese.identiteManquante.join(", ")}.
        </p>
      )}
      <div className="grid gap-4 lg:grid-cols-2">
        {synthese.societes.map((s) => {
          const o = s.ouverture;
          const enCours = o && ["validation_manager", "revue_ressources", "saisie_comptabilite"].includes(o.etape);
          return (
            <div key={s.entite} className="rounded-xl border border-bordure p-4">
              <h3 className="text-[14px] font-bold">{s.libelle}</h3>
              <dl className="mt-3 grid gap-3 sm:grid-cols-2">
                <Valeur label="Plafond en vigueur">
                  {s.conditions.plafondCredit != null ? <>{formatDH(s.conditions.plafondCredit)}{s.conditions.plafondModalite && <span className="text-secondaire"> · {s.conditions.plafondModalite}</span>}</> : null}
                </Valeur>
                <Valeur label="Code client">{s.conditions.codeClient}</Valeur>
              </dl>

              <div className="mt-4 border-t border-bordure pt-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <h4 className="text-[13px] font-bold">Ouverture de compte</h4>
                  <span className="flex flex-wrap gap-2">
                    {s.droits.peutDemanderOuverture && <Button size="sm" variant="outline" onClick={() => setOuvertureDe(s.entite)}>{o?.etape === "refusee" ? "Redemander l'ouverture" : "Demander l'ouverture"}</Button>}
                    {o?.droits.peutTraiter && <Button size="sm" onClick={() => setTraiter(o)}>Traiter l&apos;étape</Button>}
                  </span>
                </div>
                {s.conditions.compteOuvertLe ? (
                  <>
                    <p className="mt-2 text-[13px]"><Badge ton="vert">Compte ouvert le {formatDate(s.conditions.compteOuvertLe)}</Badge></p>
                    {/* Les trois intervenants (noms et dates) restent visibles une fois le compte ouvert. */}
                    {o && o.etape !== "refusee" && <EtapesOuverture o={o} />}
                  </>
                ) : o ? (
                  <>
                    <p className="mt-2 flex flex-wrap items-center gap-2 text-[13px]">
                      <Badge ton={o.etape === "refusee" ? "rouge" : enCours ? "orange" : "vert"}>{ETAPES_OUVERTURE[o.etape] ?? o.etapeLibelle}</Badge>
                      <span className="text-secondaire">demandée par {o.demandeParNom ?? "?"} le {formatDate(o.demandeLe)}</span>
                    </p>
                    {o.etape !== "refusee" && <EtapesOuverture o={o} />}
                    {o.commentaire && <p className="mt-2 text-[13px] text-secondaire">{o.etape === "refusee" ? "Motif du refus : " : "Commentaire : "}{o.commentaire}</p>}
                  </>
                ) : <p className="mt-2 text-[13px] text-secondaire">Aucune demande d&apos;ouverture.</p>}
              </div>

              <div className="mt-4 border-t border-bordure pt-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <h4 className="text-[13px] font-bold">Plafond de crédit</h4>
                  {s.droits.peutDemanderPlafond && <Button size="sm" variant="outline" onClick={() => setPlafondDe(s.entite)}>Demander un plafond</Button>}
                </div>
                {s.demandesPlafond.length === 0 ? <p className="mt-2 text-[13px] text-secondaire">Aucune demande de plafond.</p> : (
                  <ul className="mt-2 flex flex-col gap-3">
                    {s.demandesPlafond.map((d) => <LignePlafond key={d.id} d={d} onAvis={() => setAvis(d)} onDecision={() => setDecision(d)} />)}
                  </ul>
                )}
              </div>
            </div>
          );
        })}
      </div>

      <div className="mt-5 grid gap-4 lg:grid-cols-2">
        <Documents compact contexte="commercial_fiche" cibleId={ficheId} categorie="ouverture_compte" titre="Pièces de l'ouverture de compte" />
        <Documents compact contexte="commercial_fiche" cibleId={ficheId} categorie="plafond" titre="Pièces du plafond de crédit" />
      </div>

      {ouvertureDe && <DemandeOuverture ficheId={ficheId} entite={ouvertureDe} onFermer={() => setOuvertureDe(null)} apres={apres} />}
      {plafondDe && <DemandePlafondModal ficheId={ficheId} entite={plafondDe} garanties={options?.garanties ?? []} onFermer={() => setPlafondDe(null)} apres={apres} />}
      {traiter && <TraiterOuverture ouvertureId={traiter.id} etape={traiter.etape} contexte={`${traiter.entiteLibelle}`} onFermer={() => setTraiter(null)} apres={apres} />}
      {avis && <AvisPlafond demandeId={avis.id} montant={avis.montantDemande} contexte={avis.entiteLibelle} onFermer={() => setAvis(null)} apres={apres} />}
      {decision && <DecisionPlafond demandeId={decision.id} montant={decision.montantDemande} modalite={decision.modaliteDemandee} contexte={decision.entiteLibelle} onFermer={() => setDecision(null)} apres={apres} />}
    </Carte>
  );
}

function LignePlafond({ d, onAvis, onDecision }: { d: DemandePlafond; onAvis: () => void; onDecision: () => void }) {
  const st = STATUTS_PLAFOND[d.statut] ?? { label: d.statut, ton: "neutre" as const };
  return (
    <li className="rounded-lg border border-bordure px-3 py-2.5 text-[13px]">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-semibold">{formatDH(d.montantDemande)} demandés</span>
        <Badge ton={st.ton}>{st.label}</Badge>
      </div>
      <p className="mt-1 text-secondaire">
        Par {d.demandeurNom ?? "?"} le {formatDate(d.demandeLe)}
        {d.plafondActuel != null && ` · plafond alors en vigueur ${formatDH(d.plafondActuel)}`}
        {` · garantie : ${d.garantieLibelle}`}{d.garantieDetail ? ` (${d.garantieDetail})` : ""}
        {d.modaliteDemandee && ` · modalité : ${d.modaliteDemandee}`}
      </p>
      {d.motif && <p className="mt-1">Motif : {d.motif}</p>}
      {d.avisDC && <p className="mt-1">Avis du directeur commercial ({d.avisDCFavorable ? "favorable" : "défavorable ou refus"}{d.avisDCParNom ? `, ${d.avisDCParNom}` : ""}{d.avisDCLe ? `, le ${formatDate(d.avisDCLe)}` : ""}) : {d.avisDC}</p>}
      {d.statut === "accordee" && <p className="mt-1 font-semibold text-vert-texte">Accordé : {d.montantAccorde != null ? formatDH(d.montantAccorde) : ""}{d.modaliteAccordee ? ` · ${d.modaliteAccordee}` : ""}</p>}
      {d.decisionLe && (d.statut === "accordee" || d.statut === "refusee") && <p className="mt-1 text-secondaire">Décision le {formatDate(d.decisionLe)}{d.decisionParNom ? ` par ${d.decisionParNom}` : ""}</p>}
      {d.conditions && <p className="mt-1">Conditions ou motif : {d.conditions}</p>}
      {(d.droits.peutDonnerAvis || d.droits.peutDecider) && (
        <div className="mt-2 flex flex-wrap gap-2">
          {d.droits.peutDonnerAvis && <Button size="sm" onClick={onAvis}>Donner mon avis</Button>}
          {d.droits.peutDecider && <Button size="sm" onClick={onDecision}>Décider</Button>}
        </div>
      )}
    </li>
  );
}

// ---------- Fenêtres d'action (réutilisées par l'écran « Validations »)

type Apres = (texte: string) => Promise<void>;

const Zone = ({ label, valeur, onChange, requis, max, erreur }: { label: string; valeur: string; onChange: (v: string) => void; requis?: boolean; max: number; erreur?: string }) => (
  <Field label={label} required={requis} error={erreur}>
    <textarea rows={3} maxLength={max} aria-invalid={!!erreur} value={valeur} onChange={(e) => onChange(e.target.value)} className={CHAMP_TEXTE} />
  </Field>
);

function DemandeOuverture({ ficheId, entite, onFermer, apres }: { ficheId: string; entite: string; onFermer: () => void; apres: Apres }) {
  const router = useRouter();
  const [commentaire, setCommentaire] = useState("");
  const [erreur, setErreur] = useState("");
  const [conflit, setConflit] = useState<Conflit | null>(null);
  const [envoi, setEnvoi] = useState(false);

  // Un doublon probable ou un partenaire choisi se rejoue avec les mêmes champs : le serveur rattache la fiche avant d'ouvrir la demande.
  const envoyer = async (partenaireId: string | null, malgre: boolean) => {
    setEnvoi(true); setErreur(""); setConflit(null);
    try {
      const o = await api<Ouverture>("/commercial/ouvertures", {
        method: "POST",
        body: JSON.stringify({ ficheId, entite, commentaire: commentaire.trim() || null, partenaireId, malgreDoublonsProbables: malgre || undefined }),
      });
      onFermer();
      // Fiche réunie à celle du partenaire : on suit la fiche finale.
      if (o.ficheId !== ficheId) router.push(`/commercial/fiches/${o.ficheId}`);
      else await apres("Demande d'ouverture de compte envoyée au manager commercial.");
    } catch (e) {
      const c = lireConflit(e);
      if (c && (c.partenaires || c.fiche)) setConflit(c); else setErreur(texteErreur(e));
    } finally { setEnvoi(false); }
  };

  return (
    <Modal open onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} large title="Demander l'ouverture d'un compte" description="La demande passe par le manager commercial, la direction des ressources, puis la comptabilité client."
      footer={<>
        <Button variant="outline" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button disabled={envoi} onClick={() => envoyer(null, false)}>{envoi ? "Envoi..." : "Envoyer la demande"}</Button>
      </>}>
      <div className="flex flex-col gap-4">
        {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
        {conflit && <PanneauDoublons conflit={conflit} envoi={envoi} texteConfirmer="Rattacher quand même" onConfirmer={() => envoyer(null, true)} onOuvert={(id) => envoyer(id, false)} />}
        <Zone label="Commentaire" valeur={commentaire} onChange={setCommentaire} max={1000} />
      </div>
    </Modal>
  );
}

function DemandePlafondModal({ ficheId, entite, garanties, onFermer, apres }: { ficheId: string; entite: string; garanties: { code: string; libelle: string }[]; onFermer: () => void; apres: Apres }) {
  const [s, setS] = useState({ montant: "", modalite: "", garantie: "aucune", detail: "", motif: "" });
  const [erreurs, setErreurs] = useState<Record<string, string>>({});
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const montant = lireNombre(s.montant);

  const envoyer = async () => {
    setEnvoi(true); setErreur(""); setErreurs({});
    try {
      await api("/commercial/plafonds", {
        method: "POST",
        body: JSON.stringify({
          ficheId, entite, montantDemande: montant, modaliteDemandee: s.modalite.trim() || null, garantie: s.garantie,
          garantieDetail: s.garantie === "aucune" ? null : s.detail.trim() || null, motif: s.motif.trim() || null,
        }),
      });
      onFermer();
      await apres("Demande de plafond envoyée.");
    } catch (e) {
      const champs = (e as { errors?: Record<string, string[]> }).errors;
      if (champs) setErreurs(Object.fromEntries(Object.entries(champs).map(([k, v]) => [k, v[0]])));
      else setErreur(texteErreur(e));
    } finally { setEnvoi(false); }
  };

  return (
    <Modal open onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} large title="Demander un plafond de crédit" description="Le directeur commercial donne son avis, puis la direction générale décide."
      footer={<>
        <Button variant="outline" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button disabled={envoi || !(montant > 0)} onClick={envoyer}>{envoi ? "Envoi..." : "Envoyer la demande"}</Button>
      </>}>
      <div className="grid gap-4 sm:grid-cols-2">
        {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte sm:col-span-2">{erreur}</div>}
        <Field label="Montant demandé (DH)" required error={erreurs.montantDemande}>
          <Input inputMode="decimal" value={s.montant} onChange={(e) => setS({ ...s, montant: filtrerDecimal(e.target.value, true) })} />
        </Field>
        <Field label="Modalité" error={erreurs.modaliteDemandee}>
          <Input value={s.modalite} maxLength={200} placeholder="60 jours fin de mois..." onChange={(e) => setS({ ...s, modalite: e.target.value })} />
        </Field>
        <Field label="Garantie" error={erreurs.garantie}>
          <Select value={s.garantie} onChange={(e) => setS({ ...s, garantie: e.target.value })}>
            {garanties.length === 0 && <option value="aucune">Aucune</option>}
            {garanties.map((g) => <option key={g.code} value={g.code}>{g.libelle}</option>)}
          </Select>
        </Field>
        {s.garantie !== "aucune" && (
          <Field label="Détail de la garantie" error={erreurs.garantieDetail}>
            <Input value={s.detail} maxLength={500} onChange={(e) => setS({ ...s, detail: e.target.value })} />
          </Field>
        )}
        <div className="sm:col-span-2"><Zone label="Motif de la demande" valeur={s.motif} onChange={(v) => setS({ ...s, motif: v })} max={1000} erreur={erreurs.motif} /></div>
      </div>
    </Modal>
  );
}

/** Étape en cours d'une ouverture : valider (validation, revue), saisir le code client (dernière étape) ou refuser avec un motif. */
export function TraiterOuverture({ ouvertureId, etape, contexte, onFermer, apres }: { ouvertureId: string; etape: string; contexte: string; onFermer: () => void; apres: Apres }) {
  const saisie = etape === "saisie_comptabilite";
  const [code, setCode] = useState("");
  const [commentaire, setCommentaire] = useState("");
  const [refus, setRefus] = useState(false);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);

  const envoyer = async (decision: "valider" | "refuser") => {
    setEnvoi(true); setErreur("");
    try {
      await api(`/commercial/ouvertures/${ouvertureId}/traiter`, {
        method: "POST", body: JSON.stringify({ decision, commentaire: commentaire.trim() || null, code: decision === "valider" && saisie ? code.trim() : null }),
      });
      onFermer();
      await apres(decision === "refuser" ? "Ouverture de compte refusée." : saisie ? "Compte client ouvert." : "Étape validée.");
    } catch (e) { setErreur(texteErreur(e)); }
    finally { setEnvoi(false); }
  };

  return (
    <Modal open onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} title={ETAPES_OUVERTURE[etape] ?? "Ouverture de compte"} description={`Ouverture de compte chez ${contexte}.`}
      footer={<>
        <Button variant="outline" disabled={envoi} onClick={onFermer}>Annuler</Button>
        {refus
          ? <Button variant="danger" disabled={envoi || commentaire.trim().length === 0} onClick={() => envoyer("refuser")}>Confirmer le refus</Button>
          : <>
              <Button variant="outline" disabled={envoi} onClick={() => setRefus(true)}>Refuser</Button>
              <Button disabled={envoi || (saisie && code.trim().length === 0)} onClick={() => envoyer("valider")}>{saisie ? "Ouvrir le compte" : "Valider"}</Button>
            </>}
      </>}>
      <div className="flex flex-col gap-4">
        {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
        {saisie && !refus && <Field label="Code client attribué" required><Input value={code} maxLength={40} className="uppercase" onChange={(e) => setCode(e.target.value)} /></Field>}
        <Zone label={refus ? "Motif du refus" : "Commentaire"} valeur={commentaire} onChange={setCommentaire} requis={refus} max={1000} />
      </div>
    </Modal>
  );
}

/** Avis du directeur commercial : favorable ou défavorable (la demande part à la direction générale), ou refus direct. */
export function AvisPlafond({ demandeId, montant, contexte, onFermer, apres }: { demandeId: string; montant: number; contexte: string; onFermer: () => void; apres: Apres }) {
  const [decision, setDecision] = useState("favorable");
  const [avis, setAvis] = useState("");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);

  const envoyer = async () => {
    setEnvoi(true); setErreur("");
    try {
      await api(`/commercial/plafonds/${demandeId}/avis`, { method: "POST", body: JSON.stringify({ decision, avis: avis.trim() }) });
      onFermer();
      await apres(decision === "refuser" ? "Demande de plafond refusée." : "Avis enregistré : la demande part à la direction générale.");
    } catch (e) { setErreur(texteErreur(e)); }
    finally { setEnvoi(false); }
  };

  return (
    <Modal open onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} title="Avis sur le plafond" description={`${formatDH(montant)} demandés chez ${contexte}.`}
      footer={<>
        <Button variant="outline" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button disabled={envoi || avis.trim().length === 0} onClick={envoyer}>{envoi ? "Envoi..." : "Enregistrer l'avis"}</Button>
      </>}>
      <div className="flex flex-col gap-4">
        {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
        <Field label="Avis">
          <Select value={decision} onChange={(e) => setDecision(e.target.value)}>
            <option value="favorable">Favorable</option>
            <option value="defavorable">Défavorable (la direction générale tranche)</option>
            <option value="refuser">Refuser directement</option>
          </Select>
        </Field>
        <Zone label="Votre avis" valeur={avis} onChange={setAvis} requis max={1000} />
      </div>
    </Modal>
  );
}

/** Décision de la direction générale : accorder (montant obligatoire, modalité et conditions facultatives) ou refuser. */
export function DecisionPlafond({ demandeId, montant, modalite, contexte, onFermer, apres }: { demandeId: string; montant: number; modalite: string | null; contexte: string; onFermer: () => void; apres: Apres }) {
  const [decision, setDecision] = useState("accorder");
  const [accorde, setAccorde] = useState(String(montant).replace(".", ","));
  const [modaliteAccordee, setModaliteAccordee] = useState(modalite ?? "");
  const [conditions, setConditions] = useState("");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const accord = decision === "accorder";

  const envoyer = async () => {
    setEnvoi(true); setErreur("");
    try {
      await api(`/commercial/plafonds/${demandeId}/decision`, {
        method: "POST",
        body: JSON.stringify({ decision, montantAccorde: accord ? lireNombre(accorde) : null, modaliteAccordee: accord ? modaliteAccordee.trim() || null : null, conditions: conditions.trim() || null }),
      });
      onFermer();
      await apres(accord ? "Plafond accordé : il devient le plafond de la société." : "Plafond refusé.");
    } catch (e) { setErreur(texteErreur(e)); }
    finally { setEnvoi(false); }
  };

  return (
    <Modal open onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} large title="Décision sur le plafond" description={`${formatDH(montant)} demandés chez ${contexte}.`}
      footer={<>
        <Button variant="outline" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button variant={accord ? "default" : "danger"} disabled={envoi || (accord && !(lireNombre(accorde) > 0))} onClick={envoyer}>{envoi ? "Envoi..." : accord ? "Accorder" : "Refuser"}</Button>
      </>}>
      <div className="grid gap-4 sm:grid-cols-2">
        {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte sm:col-span-2">{erreur}</div>}
        <Field label="Décision" className="sm:col-span-2">
          <Select value={decision} onChange={(e) => setDecision(e.target.value)}>
            <option value="accorder">Accorder</option>
            <option value="refuser">Refuser</option>
          </Select>
        </Field>
        {accord && <>
          <Field label="Montant accordé (DH)" required><Input inputMode="decimal" value={accorde} onChange={(e) => setAccorde(filtrerDecimal(e.target.value, true))} /></Field>
          <Field label="Modalité"><Input value={modaliteAccordee} maxLength={200} onChange={(e) => setModaliteAccordee(e.target.value)} /></Field>
        </>}
        <div className="sm:col-span-2"><Zone label={accord ? "Conditions" : "Motif"} valeur={conditions} onChange={setConditions} max={1000} /></div>
      </div>
    </Modal>
  );
}
