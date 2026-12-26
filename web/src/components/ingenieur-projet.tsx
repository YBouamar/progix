"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Input, Select } from "@/components/ui/input";
import { Partie } from "@/components/ui/partie";
import { NouvellePersonne, peutAjouterPersonnel } from "@/app/(app)/projets/nouvelle-personne";

/**
 * Ingénieurs d'un projet (2026-12-26) : l'ingénieur d'étude, avec la date de livraison de l'étude, et l'ingénieur d'exécution. Un seul de chaque, choisis de la même façon
 * partout où ils s'affichent : une liste, dont le choix s'enregistre aussitôt ; « Non affecté » retire.
 */
export type Personne = { id: string; nom: string };
export type SituationDate = "sans_date" | "nouvelle_date" | "attente_client" | "retard" | "proche" | "a_venir" | "terminee";
export type EtapeEtude = "dalles_a_saisir" | "devis_a_faire" | "devis_en_cours" | "chez_client" | "pre_execution" | "fichiers" | "terminee";
/** Étude d'un projet, telle que l'API la donne à la page Étude, à la fiche et à la répartition. */
export type EtudeProjet = {
  projetId: string; version: number; ingenieur: (Personne & { depuis: string; par: string | null; actif: boolean }) | null;
  /** Date en vigueur ; `ancienneDate` : celle fixée pour le devis, que le client a accepté depuis. */
  date: string | null; ancienneDate: string | null; fixeePar: string | null;
  situation: SituationDate; situationLabel: string; etape: EtapeEtude; etapeLabel: string;
};
export type DetailEtude = { etude: EtudeProjet; peutAffecter: boolean; ingenieurs: Personne[]; historique: Passage[] };
type Passage = { id: string; nom: string; debut: string; fin: string | null; par: string | null; retirePar: string | null };

export const TON_ETAPE: Record<EtapeEtude, "neutre" | "orange" | "violet" | "vert"> = {
  dalles_a_saisir: "neutre", devis_a_faire: "orange", devis_en_cours: "violet", chez_client: "neutre", pre_execution: "violet", fichiers: "orange", terminee: "vert",
};
const TON_SITUATION: Partial<Record<SituationDate, "neutre" | "orange" | "rouge">> = { nouvelle_date: "orange", attente_client: "neutre", retard: "rouge", proche: "orange" };

/** Ce que dit la date, en toutes lettres ; rien quand elle court normalement. */
export function BadgeDate({ etude, sansDate }: { etude: EtudeProjet; /** Le signaler aussi quand aucune date n'est fixée. */ sansDate?: boolean }) {
  const ton = TON_SITUATION[etude.situation] ?? (sansDate && etude.situation === "sans_date" ? "neutre" : undefined);
  return ton ? <Badge ton={ton} className="whitespace-nowrap">{etude.situationLabel}</Badge> : null;
}

export const enregistrerIngenieurEtude = (e: EtudeProjet, userId: string | null) =>
  api<DetailEtude>(`/etudes/projets/${e.projetId}/ingenieur`, { method: "PUT", body: JSON.stringify({ userId, version: e.version }) }, { garderSaisie: true });
export const enregistrerDateEtude = (e: EtudeProjet, date: string | null) =>
  api<DetailEtude>(`/etudes/projets/${e.projetId}/date`, { method: "PUT", body: JSON.stringify({ date, version: e.version }) }, { garderSaisie: true });

const CHAMP = "max-md:h-11 max-md:text-[16px]";

/** Choix de l'ingénieur : le nom affecté, ou « Non affecté ». Sans le droit, le nom seul. */
export function ChoixIngenieur({ libelle, cle, actuel, candidats, peut, occupe, onChoisir, className }: {
  /** Nom du champ pour un lecteur d'écran : « Ingénieur d'étude, Villa Anfa ». */
  libelle: string; cle?: string; actuel: (Personne & { actif?: boolean }) | null; candidats: Personne[]; peut: boolean; occupe?: boolean;
  onChoisir: (userId: string | null) => void; className?: string;
}) {
  const { user } = useAuth();
  const [nouveau, setNouveau] = useState(false);
  if (!peut) return actuel ? <span className="font-semibold">{actuel.nom}{actuel.actif === false && <span className="font-normal text-secondaire"> (inactif)</span>}</span> : <span className="text-orange-texte">Non affecté</span>;
  return (
    <>
      <Select aria-label={libelle} data-cle={cle} disabled={occupe} value={actuel?.id ?? ""} className={cn("h-9 text-[13px]", CHAMP, !actuel && "font-semibold text-orange-texte", className)}
        onChange={(e) => { if (e.target.value === "__nouveau") setNouveau(true); else onChoisir(e.target.value || null); }}>
        <option value="">Non affecté</option>
        {candidats.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
        {actuel && !candidats.some((c) => c.id === actuel.id) && <option value={actuel.id}>{actuel.nom} (inactif)</option>}
        {peutAjouterPersonnel(user) && <option value="__nouveau">+ Nouvel ingénieur...</option>}
      </Select>
      {nouveau && <NouvellePersonne fonction="ingenieur" onClose={() => setNouveau(false)} onCree={(p) => { setNouveau(false); onChoisir(p.id); }} />}
    </>
  );
}

/** Date de livraison de l'étude : enregistrée à la sortie du champ, à Entrée ou au choix dans le calendrier. */
export function ChampDateEtude({ etude, libelle, cle, peut, onDate, erreur, className }: {
  etude: EtudeProjet; libelle: string; cle?: string; peut: boolean; onDate: (date: string | null) => Promise<void>; erreur?: boolean; className?: string;
}) {
  const [saisie, setSaisie] = useState<string | null>(null);
  const teinte = etude.situation === "retard" ? "font-bold text-rouge-texte" : etude.situation === "proche" ? "font-bold text-orange-texte" : "";
  if (!peut) return etude.date ? <span className={cn("font-display", teinte)}>{formatDate(etude.date)}</span> : <span className="text-secondaire">Sans date</span>;
  return (
    <Input type="date" auLacher aria-label={libelle} data-cle={cle} aria-invalid={erreur} value={saisie ?? etude.date ?? ""} className={cn("h-9 px-2 font-display text-[13px]", CHAMP, teinte, className)}
      onChange={async (e) => { setSaisie(e.target.value); await onDate(e.target.value || null); setSaisie(null); }} />
  );
}

/** « Fixée au 12/01 pour le devis » : la date qui ne vaut plus se lit encore. */
export const AncienneDate = ({ etude }: { etude: EtudeProjet }) =>
  etude.ancienneDate ? <span className="text-[12px] text-secondaire">Fixée au {formatDate(etude.ancienneDate)} pour le devis, accepté depuis.</span> : null;

type Affectation = { etat: string; actuel: (Personne & { actif?: boolean; depuis: string; par: string | null }) | null; candidats: Personne[]; peut: boolean; passes: Passage[]; choisir: (id: string | null) => Promise<void>; erreur: string; occupe: boolean; etude: EtudeProjet | null; dater?: (d: string | null) => Promise<void> };

/** Ingénieur d'étude du projet et sa date, tenus à jour en direct. */
function useEtude(projetId: string, onChange?: () => void): Affectation | null {
  const [d, setD] = useState<DetailEtude | null>(null);
  const [erreur, setErreur] = useState("");
  const [occupe, setOccupe] = useState(false);
  const relire = useCallback(() => api<DetailEtude>(`/projets/${projetId}/etude`).then(setD).catch(() => undefined), [projetId]);
  useEffect(() => { void relire(); }, [relire]);
  useActualisation([`projet:${projetId}`], () => void relire(), { forcer: true });
  const suite = useRef(onChange);
  suite.current = onChange;
  if (!d) return null;
  const agir = async (f: () => Promise<DetailEtude>) => {
    setOccupe(true); setErreur("");
    // Un refus relit la fiche : on voit aussitôt ce qu'une autre personne a changé.
    try { setD(await f()); suite.current?.(); } catch (e) { await relire(); setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); } finally { setOccupe(false); }
  };
  return {
    etat: d.etude.etapeLabel, actuel: d.etude.ingenieur, candidats: d.ingenieurs, peut: d.peutAffecter, passes: d.historique, erreur, occupe, etude: d.etude,
    choisir: (id) => agir(() => enregistrerIngenieurEtude(d.etude, id)), dater: (date) => agir(() => enregistrerDateEtude(d.etude, date)),
  };
}

type Membre = Passage & { userId: string };
type Equipe = { ingenieurs: Membre[]; candidats: { ingenieurs: Personne[] }; droits: { ingenieurs: boolean } };

/** Ingénieur d'exécution du projet : en affecter un autre clôt l'affectation du précédent. */
export function useExecution(projetId: string): Affectation | null {
  const [d, setD] = useState<Equipe | null>(null);
  const [erreur, setErreur] = useState("");
  const [occupe, setOccupe] = useState(false);
  const base = `/projets/${projetId}/equipe`;
  useEffect(() => { api<Equipe>(base).then(setD).catch(() => undefined); }, [base]);
  if (!d) return null;
  const m = d.ingenieurs.find((x) => !x.fin) ?? null;
  const poster = async (chemin: string, corps: object) => {
    setOccupe(true); setErreur("");
    try { setD(await api<Equipe>(`${base}${chemin}`, { method: "POST", body: JSON.stringify(corps) }, { garderSaisie: true })); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Affectation impossible."); } finally { setOccupe(false); }
  };
  const actif = !m || d.candidats.ingenieurs.some((c) => c.id === m.userId);
  return {
    etat: "", actuel: m && { id: m.userId, nom: m.nom, actif, depuis: m.debut, par: m.par }, candidats: d.candidats.ingenieurs, peut: d.droits.ingenieurs, passes: d.ingenieurs.filter((x) => x.fin), erreur, occupe, etude: null,
    choisir: (id) => id ? poster("", { fonction: "ingenieur", userId: id }) : m ? poster(`/${m.id}/retirer`, {}) : Promise.resolve(),
  };
}

/** Une ligne de champs : l'ingénieur, puis la date pour l'étude ; dessous, depuis quand et par qui, et les affectations passées. */
function Bloc({ a, titre, aide, lectureSeule }: { a: Affectation; titre: string; aide?: React.ReactNode; lectureSeule: boolean }) {
  const [passes, setPasses] = useState(false);
  const peut = a.peut && !lectureSeule;
  return (
    <div>
      <div className="flex flex-wrap items-end gap-x-4 gap-y-3">
        <div className="w-64 max-md:w-full">
          <span aria-hidden className="mb-1 block text-[12px] font-semibold text-secondaire">{titre}</span>
          <ChoixIngenieur libelle={titre} actuel={a.actuel} candidats={a.candidats} peut={peut} occupe={a.occupe} onChoisir={(id) => void a.choisir(id)} />
        </div>
        {a.etude && a.dater && (
          <div className="w-44 max-md:w-full">
            <span aria-hidden className="mb-1 block text-[12px] font-semibold text-secondaire">Livraison de l&apos;étude</span>
            <ChampDateEtude etude={a.etude} libelle="Date de livraison de l'étude" peut={peut} onDate={a.dater} />
          </div>
        )}
      </div>
      {a.erreur && <p role="alert" className="mt-2 text-[13px] text-rouge-texte">{a.erreur}</p>}
      <p className="mt-2 text-[12px] text-secondaire">
        {a.actuel && <>Affecté depuis le {formatDate(a.actuel.depuis)}{a.actuel.par ? ` par ${a.actuel.par}` : ""}. </>}
        {a.etude?.date && a.etude.fixeePar && <>Date fixée par {a.etude.fixeePar}. </>}{a.etude && <AncienneDate etude={a.etude} />} {aide}
        {a.passes.length > 0 && <button type="button" aria-expanded={passes} onClick={() => setPasses(!passes)} className="ml-1 min-h-6 cursor-pointer font-semibold text-marine hover:underline max-md:block max-md:min-h-11">{passes ? "Masquer l'historique" : `Historique (${a.passes.length})`}</button>}
      </p>
      {passes && (
        <ul className="mt-1 space-y-1 text-[12px] text-secondaire">
          {a.passes.map((m) => <li key={m.id}><span className="font-semibold text-texte">{m.nom}</span>, du {formatDate(m.debut)} au {formatDate(m.fin)}{m.par && m.par !== "Reprise" ? `, affecté par ${m.par}` : ""}{m.retirePar ? `, retiré par ${m.retirePar}` : ""}</li>)}
        </ul>
      )}
    </div>
  );
}

const AIDE_EXECUTION = "Il déclare les plans bons pour envoi au bureau de contrôle.";
const AIDE_ETUDE = "C'est aussi l'ingénieur des devis en brouillon du projet.";

/** Partie « Ingénieur d'étude » d'un onglet de la fiche. */
export function IngenieurEtude({ projetId, code, lectureSeule, onChange }: { projetId: string; code: string; lectureSeule: boolean; onChange?: () => void }) {
  const a = useEtude(projetId, onChange);
  if (!a?.etude) return null;
  return (
    <Partie code={code} titre="Ingénieur d'étude" corps="px-4 pb-4 md:px-6"
      badges={<><Badge ton={a.actuel ? "violet" : "orange"}>{a.actuel?.nom ?? "Non affecté"}</Badge><Badge ton={TON_ETAPE[a.etude.etape]}>{a.etude.etape === "terminee" ? "Étude terminée" : a.etat}</Badge>{a.etude.situation !== "terminee" && <BadgeDate etude={a.etude} />}</>}>
      <Bloc a={a} titre="Ingénieur d'étude" aide={AIDE_ETUDE} lectureSeule={lectureSeule} />
    </Partie>
  );
}

/** Partie « Ingénieur d'exécution » de l'onglet Exécution. */
export function IngenieurExecution({ projetId, lectureSeule }: { projetId: string; lectureSeule: boolean }) {
  const a = useExecution(projetId);
  if (!a) return null;
  return (
    <Partie code="execution/ingenieur" titre="Ingénieur d'exécution" corps="px-4 pb-4 md:px-6" badges={<Badge ton={a.actuel ? "violet" : "orange"}>{a.actuel?.nom ?? "Non affecté"}</Badge>}>
      <Bloc a={a} titre="Ingénieur d'exécution" aide={AIDE_EXECUTION} lectureSeule={lectureSeule} />
    </Partie>
  );
}

/** Les deux ingénieurs côte à côte, dans l'onglet Équipe et partenaires. */
export function IngenieursProjet({ projetId, lectureSeule }: { projetId: string; lectureSeule: boolean }) {
  const etude = useEtude(projetId), execution = useExecution(projetId);
  return (
    <div className="grid gap-6 lg:grid-cols-2">
      {etude && <Bloc a={etude} titre="Ingénieur d'étude" aide={AIDE_ETUDE} lectureSeule={lectureSeule} />}
      {execution && <Bloc a={execution} titre="Ingénieur d'exécution" aide={AIDE_EXECUTION} lectureSeule={lectureSeule} />}
    </div>
  );
}
