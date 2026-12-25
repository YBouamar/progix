"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Check, Plus, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatDateHeure, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { AttenteFiche } from "@/components/ui/attente";
import { Documents } from "@/components/documents";
import { AIDE_CHARGE, libelleCharge, trierParCharge, useCharge } from "@/lib/charge";
import { ChampLancement, Lancement, aujourdhui } from "@/components/lancement";
import { Partie } from "@/components/ui/partie";
import { niveauDalle } from "@/components/dalle";

export type Etat = "a_affecter" | "a_lancer" | "en_cours" | "termine" | "arrete";
/** Où en est une dalle de post-tension avec le bureau de contrôle ; le libellé vient du serveur. */
export type SituationBct = { code: "a_generer" | "a_signer" | "pret" | "envoyee" | "non_validee" | "validee"; label: string };
export type Execution = {
  dalleId: string; projetId: string; projetCode: string; projetLibelle: string; ville: string | null;
  reference: string; niveauLabel: string; emplacement: string; surface: number; etat: Etat; etatLabel: string;
  dossier: { id: string; lettre: string; type: string; typeLabel: string; termineLe: string | null } | null;
  dossiers: number; dessinateurs: { userId: string; nom: string; depuis: string; lancement: string }[];
  prevue: string | null; enRetard: boolean; fige: boolean; bct: SituationBct | null; /** L'ingénieur n'a pas encore validé les fichiers de la dalle dans la pré-exécution. */ fichiersAValider: boolean; peutAffecter: boolean; peutOuvrir: boolean;
};
export type Dossier = {
  id: string; lettre: string; reference: string; type: "exe" | "modif"; typeLabel: string; etat: Etat; etatLabel: string; commentaire: string | null;
  ouvertLe: string; ouvertPar: string; termineLe: string | null; terminePar: string | null; surface: number | null; dessinateurs: string | null;
  arretMotif: string | null; bct: SituationBct | null; pieces: string[]; dernier: boolean;
  peutDeposer: boolean; peutTerminer: boolean; peutRouvrir: boolean; peutArreter: boolean; peutReprendre: boolean;
};
export type Personne = { id: string; nom: string };
export type DetailExecution = { execution: Execution; dossiers: Dossier[]; historique: { nom: string; par: string; debut: string; fin: string | null; retirePar: string | null; lancement: string }[] };

export const TON = { a_affecter: "orange", a_lancer: "neutre", en_cours: "violet", termine: "vert", arrete: "rouge" } as const;
export const TON_BCT = { a_generer: "neutre", a_signer: "orange", pret: "orange", envoyee: "violet", non_validee: "rouge", validee: "vert" } as const;
const PIECES: [string, string][] = [["plan", "Plan d'exécution"], ["modele", "Modèle de calcul"], ["cablage_x", "Plan de câblage X (DXF)"], ["cablage_y", "Plan de câblage Y (DXF)"], ["autre", "Autres fichiers"]];

/** Fiche d'exécution d'une dalle ouverte depuis le menu Exécution, dans un panneau latéral. */
export function FicheExecution({ dalleId, dessinateurs, onClose }: { dalleId: string; dessinateurs: Personne[]; onClose: () => void }) {
  const [e, setE] = useState<Execution | null>(null);
  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title={e ? `Exécution · ${niveauDalle(e)}` : "Exécution de dalle"}
      description={e ? `${e.projetLibelle}, ${e.reference}${e.surface > 0 ? `, ${formatSurface(e.surface)}` : ""}` : undefined}>
      <ContenuExecution dalleId={dalleId} dessinateurs={dessinateurs} onCharge={setE} />
    </Sheet>
  );
}

/**
 * Exécution d'une dalle : ses dessinateurs, ses dossiers EXE et MODIF avec leurs plans.
 * Montrée dans le menu Exécution et, dans la fiche du projet (`dansProjet`), dans l'onglet Exécution.
 */
export function ContenuExecution({ dalleId, dessinateurs = [], dansProjet, onCharge, onChange, cle }: {
  dalleId: string; dessinateurs?: Personne[]; dansProjet?: boolean;
  onCharge?: (e: Execution) => void;
  /** Après une action enregistrée ici. */
  onChange?: () => void;
  /** Change de valeur pour relire la dalle (une étape vient d'être validée à côté). */
  cle?: unknown;
}) {
  const [d, setD] = useState<DetailExecution | null>(null);
  const [personnes, setPersonnes] = useState(dessinateurs);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  // Les blocs de fichiers sont rechargés après chaque action : leurs droits de dépôt en dépendent.
  const [version, setVersion] = useState(0);
  const [ouverture, setOuverture] = useState(false);
  const [commentaire, setCommentaire] = useState("");
  const [cloture, setCloture] = useState<Dossier | null>(null);
  const [arret, setArret] = useState<Dossier | null>(null);
  // Date de lancement saisie à l'affectation (décidé le 2026-12-14), aujourd'hui par défaut.
  const [lancement, setLancement] = useState(aujourdhui());
  const [motif, setMotif] = useState("");
  const [etude, setEtude] = useState<number>();
  /** Jour prévu en cours d'enregistrement. */
  const [prevue, setPrevue] = useState<string | null>(null);

  useEffect(() => {
    api<DetailExecution>(`/execution/${dalleId}`).then((r) => { setD(r); setVersion((v) => v + 1); onCharge?.(r.execution); })
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [dalleId, cle, onCharge]);
  // Ouverte depuis le suivi par jour, la fiche charge elle-même la liste des dessinateurs.
  useEffect(() => {
    if (personnes.length === 0) api<{ dessinateurs: Personne[] }>("/execution?page=1").then((l) => setPersonnes(l.dessinateurs)).catch(() => {});
  }, [personnes.length]);

  // Charge des dessinateurs proposés (décidé le 2026-12-14), lue quand on peut affecter.
  const [charges, rechargerCharges] = useCharge(d?.execution.peutAffecter ? "dessinateur" : null);

  async function agir(chemin: string, corps?: object, methode = "POST") {
    setEnvoi(true); setErreur("");
    try {
      setD(await api<DetailExecution>(`/execution/${chemin}`, { method: methode, body: JSON.stringify(corps ?? {}) }));
      setVersion((v) => v + 1);
      rechargerCharges();
      onChange?.();
      return true;
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Action impossible.");
      return false;
    } finally {
      setEnvoi(false); setCloture(null);
    }
  }

  const e = d?.execution;
  const libres = e ? trierParCharge(personnes.filter((i) => !e.dessinateurs.some((x) => x.userId === i.id)), charges) : [];
  const prochain = e && e.dossiers > 0 ? "une modification" : "le dossier EXE";

  return (
    <div>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {!e ? (!erreur && <AttenteFiche className="border-0 p-0" />) : (
        <div className="space-y-7">
          <div className={dansProjet && !e.fige ? "hidden" : "flex flex-wrap items-center gap-2"}>
            {!dansProjet && <Badge ton={TON[e.etat]}>{e.etatLabel}</Badge>}
            {!dansProjet && e.bct && <Badge ton={TON_BCT[e.bct.code]}>{e.bct.label}</Badge>}
            {!dansProjet && e.fichiersAValider && <Badge ton="orange">Fichiers pas encore validés</Badge>}
            {e.fige && <span className="text-[13px] text-secondaire">Plans figés depuis la validation du BCT.</span>}
            {!dansProjet && <>
              <Button asChild size="sm" className="ml-auto"><Link href={`/projets/${e.projetId}?suivi=${e.dalleId}#execution`}>Étapes et fichiers de la dalle</Link></Button>
              <Link href={`/projets/${e.projetId}#execution`} className="text-[13px] font-semibold text-marine hover:underline">Ouvrir le projet {e.projetCode}</Link>
            </>}
          </div>

          <Partie simple code="execution/dalle/dessinateurs" titre="Dessinateurs de la dalle" nb={e.dessinateurs.length} badges={e.dessinateurs.length === 0 && <Badge ton="orange">Aucun</Badge>}>
            {e.dessinateurs.length === 0 ? (
              <p className="mt-2 text-[13px] text-secondaire">
                Aucun dessinateur n&apos;est affecté. {e.peutAffecter ? "Choisissez-en un ci-dessous." : "Le dessinateur en chef, le chef de projet ou le directeur affecte les dessinateurs."}
              </p>
            ) : (
              <ul className="mt-2 flex flex-wrap gap-2">
                {e.dessinateurs.map((i) => (
                  <li key={i.userId} className="flex items-center gap-1.5 rounded-full border border-bordure-forte bg-fond py-1 pl-3 pr-1.5 text-[13px] font-semibold">
                    {i.nom}
                    <span className="font-normal text-secondaire">depuis le {formatDate(i.depuis)} ·{" "}
                      <Lancement date={i.lancement} modifiable={e.peutAffecter} onEnregistrer={async (date) => { await agir(`${dalleId}/dessinateurs/${i.userId}/lancement`, { date }, "PUT"); }} />
                    </span>
                    {e.peutAffecter ? (
                      <button type="button" disabled={envoi} aria-label={`Retirer ${i.nom} de la dalle`} title="Retirer de la dalle"
                        onClick={() => agir(`${dalleId}/dessinateurs/${i.userId}/retirer`)}
                        className="cursor-pointer rounded-full p-1 text-secondaire hover:bg-rouge-fond hover:text-rouge-texte"><X size={14} /></button>
                    ) : <span className="w-1.5" />}
                  </li>
                ))}
              </ul>
            )}
            {e.dessinateurs.length > 1 && <p className="mt-2 text-[12px] text-attenue">Un dossier partagé compte à parts égales pour chacun, dossier et surface.</p>}
            {e.peutAffecter && (
              <div className="mt-3 flex flex-wrap items-end gap-3">
                {libres.length > 0 && (
                  <div className="w-full sm:w-auto">
                    <ChampLancement className="mb-2" valeur={lancement} onChange={setLancement} />
                    <Select className="w-full max-w-full sm:w-auto" value="" disabled={envoi} aria-label="Affecter un dessinateur"
                      onChange={(ev) => { if (ev.target.value) agir(`${dalleId}/dessinateurs`, { userId: ev.target.value, lancement }); }}>
                      <option value="">Affecter un dessinateur</option>
                      {libres.map((i) => <option key={i.id} value={i.id}>{libelleCharge(i.nom, charges?.get(i.id))}</option>)}
                    </Select>
                    {charges && <p className="mt-1 text-[12px] text-attenue">{AIDE_CHARGE}</p>}
                  </div>
                )}
                <Field label="Jour prévu" className="w-auto">
                  {/* Enregistré à la sortie du champ ou à Entrée ; il reste utilisable pendant l'enregistrement. */}
                  <Input type="date" auLacher className="w-auto" value={prevue ?? e.prevue ?? ""}
                    onChange={async (ev) => { setPrevue(ev.target.value); await agir(`${dalleId}/prevue`, { date: ev.target.value || null }, "PUT"); setPrevue(null); }} />
                </Field>
              </div>
            )}
            {!e.peutAffecter && e.prevue && <p className="mt-2 text-[13px] text-secondaire">Jour prévu : {formatDate(e.prevue)}.</p>}
          </Partie>

          {/* Fichiers d'étude joints à la pré-exécution du projet : la base des plans d'exécution. */}
          <Partie simple code="execution/dalle/etude" titre="Fichiers d'étude de la pré-exécution" nb={etude} corps="mt-1"
            aide="Déposés par le bureau d'études pendant la pré-exécution du projet : ce sont les fichiers à reprendre pour les plans d'exécution.">
            <Documents compact sansCadre onNombre={setEtude} contexte="pre_execution" cibleId={e.projetId} lectureSeule />
          </Partie>

          <Partie simple code="execution/dalle/plans" titre={dansProjet ? "Plans d'exécution" : "Dossiers"} nb={d.dossiers.length} badges={dansProjet && <Badge ton={TON[e.etat]}>{e.etatLabel}</Badge>}
            actions={e.peutOuvrir && <Button size="sm" disabled={envoi} onClick={() => { setCommentaire(""); setOuverture(true); }}><Plus size={15} />Ouvrir {prochain}</Button>}>
            <p className="mt-1 text-[13px] text-secondaire">Chaque version des plans est un dossier : la première un EXE, les suivantes des MODIF. Un dossier se termine avec son plan et son modèle de calcul.</p>
            {d.dossiers.length === 0 && <p className="mt-3 rounded-lg border border-dashed border-bordure-forte px-4 py-6 text-center text-[13px] text-secondaire">Aucun dossier ouvert. {e.peutOuvrir ? "Ouvrez le dossier EXE pour déposer les plans." : "Un dessinateur affecté à la dalle ouvre le dossier EXE."}</p>}
            <ol className="mt-3 space-y-4">
              {d.dossiers.map((v) => (
                <li key={v.id} className="rounded-lg border border-bordure p-4">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="font-display text-[15px] font-bold">{v.typeLabel} {v.lettre}</span>
                    <Badge ton={TON[v.etat]}>{v.etatLabel}</Badge>
                    {v.bct && <Badge ton={TON_BCT[v.bct.code]}>{v.bct.label}</Badge>}
                    <span className="text-[12px] text-secondaire">Ouvert par {v.ouvertPar} le {formatDateHeure(v.ouvertLe)}</span>
                  </div>
                  {v.commentaire && <p className="mt-1 text-[13px]">{v.commentaire}</p>}
                  {v.etat === "termine" && (
                    <p className="mt-1 text-[13px] text-secondaire">
                      Terminé par {v.terminePar} le {formatDateHeure(v.termineLe)}{v.surface ? `, ${formatSurface(v.surface)}` : ""}{v.dessinateurs ? `, ${v.dessinateurs}` : ""}.
                    </p>
                  )}
                  {v.etat === "arrete" && <p className="mt-1 text-[13px] text-rouge-texte">Arrêté : {v.arretMotif}</p>}

                  {(v.dernier || v.pieces.length > 0) && PIECES.map(([code, label]) => (
                    <div key={code} className="mt-3">
                      <Documents compact key={`${v.id}-${code}-${version}`} contexte="plan_execution" cibleId={v.id} categorie={code} titre={label} lectureSeule={!v.peutDeposer} />
                    </div>
                  ))}

                  {v.dernier && v.etat === "en_cours" && v.peutTerminer && <p className="mt-2 text-[12px] text-attenue">Le dossier se termine aussi en déclarant l&apos;envoi de son bordereau au bureau de contrôle{dansProjet ? ", ci-dessous" : ", dans la fiche du projet"}.</p>}

                  {(v.peutTerminer || v.peutRouvrir || v.peutArreter || v.peutReprendre) && (
                    <div className="mt-4 flex flex-wrap items-end gap-3 border-t border-bordure pt-3">
                      {v.peutTerminer && <Button size="sm" disabled={envoi} onClick={() => setCloture(v)}><Check size={15} />Terminer le dossier</Button>}
                      {v.peutArreter && <Button size="sm" variant="outline" disabled={envoi} onClick={() => { setMotif(""); setArret(v); }}>Arrêter</Button>}
                      {v.peutReprendre && <Button size="sm" variant="outline" disabled={envoi} onClick={() => agir(`dossiers/${v.id}/reprendre`)}>Reprendre le dossier</Button>}
                      {v.peutRouvrir && <Button size="sm" variant="outline" disabled={envoi} onClick={() => agir(`dossiers/${v.id}/rouvrir`)}>Rouvrir le dossier</Button>}
                    </div>
                  )}
                </li>
              ))}
            </ol>
          </Partie>

          {d.historique.length > 0 && (
            <Partie simple code="execution/dalle/historique" titre="Historique des affectations" nb={d.historique.length}>
              <ul className="mt-2 divide-y divide-bordure text-[13px]">
                {d.historique.map((h, i) => (
                  <li key={i} className="py-2">
                    <span className="font-semibold">{h.nom}</span>, affecté par {h.par} le {formatDate(h.debut)}, lancé le {formatDate(h.lancement)}
                    {h.fin && <span className="text-secondaire">, retiré par {h.retirePar} le {formatDate(h.fin)}</span>}
                  </li>
                ))}
              </ul>
            </Partie>
          )}
        </div>
      )}

      <Modal open={ouverture} onOpenChange={setOuverture} title={`Ouvrir ${prochain}`}
        description="Une nouvelle version des plans est créée pour la dalle : déposez-y le plan d'exécution et le modèle de calcul."
        footer={
          <>
            <Button variant="outline" onClick={() => setOuverture(false)}>Annuler</Button>
            <Button disabled={envoi} onClick={async () => { await agir(`${dalleId}/dossiers`, { commentaire }); setOuverture(false); }}>Ouvrir le dossier</Button>
          </>
        }>
        <Field label="Commentaire (facultatif)">
          <Input value={commentaire} maxLength={1000} onChange={(ev) => setCommentaire(ev.target.value)} placeholder="Objet de la modification, demande du client..." />
        </Field>
      </Modal>

      <Modal open={!!cloture} onOpenChange={(o) => !o && setCloture(null)} title={cloture ? `Terminer le dossier ${cloture.typeLabel} ${cloture.lettre}` : ""}
        description="La surface de la dalle et ses dessinateurs sont relevés sur le dossier, et ses fichiers figés. Le dessinateur en chef, le chef de projet ou le directeur peut le rouvrir."
        footer={
          <>
            <Button variant="outline" onClick={() => setCloture(null)}>Annuler</Button>
            <Button disabled={envoi} onClick={() => cloture && agir(`dossiers/${cloture.id}/terminer`)}>Terminer le dossier</Button>
          </>
        } />

      <Modal open={!!arret} onOpenChange={(o) => !o && setArret(null)} title={arret ? `Arrêter le dossier ${arret.typeLabel} ${arret.lettre}` : ""}
        description="Un dossier arrêté ne compte pas dans la production. Il peut être repris tant qu'aucun autre dossier n'est ouvert."
        footer={
          <>
            <Button variant="outline" onClick={() => setArret(null)}>Annuler</Button>
            <Button disabled={envoi || !motif.trim()} onClick={async () => { if (arret) { await agir(`dossiers/${arret.id}/arreter`, { motif }); setArret(null); } }}>Arrêter le dossier</Button>
          </>
        }>
        <Field label="Motif de l'arrêt" required>
          <Input value={motif} maxLength={500} onChange={(ev) => setMotif(ev.target.value)} placeholder="Projet suspendu, plans du client en attente..." />
        </Field>
      </Modal>
    </div>
  );
}
