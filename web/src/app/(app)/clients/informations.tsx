"use client";

import { useCallback, useEffect, useState } from "react";
import { ArrowLeft, Check, Copy, Link2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { CHAMPS_COORDONNEES, CHAMPS_MORALE, CHAMPS_PHYSIQUE, LABELS, PARTENAIRES } from "@/lib/informations";
import { useActualisation } from "@/lib/temps-reel";
import { formatDate, formatDateHeure } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";

type Ton = "neutre" | "orange" | "vert" | "rouge";
export type Lien = {
  id: string; repere: string | null; partenaireId: string | null; partenaire: string | null; etat: "en_attente" | "rempli" | "expire" | "annule"; creePar: string; creeLe: string; expireLe: string;
  rempliLe: string | null; annuleLe: string | null; annulePar: string | null; reception: { id: string; etat: string; propositions: number; aVerifier: number } | null;
};
type Prop = { id: string; partenaireId: string; fiche: string; champ: string; valeur: string; actuelle: string | null; etat: string; par: string | null; le: string | null };
type Contenu = Record<string, string | Record<string, string | null> | null>;
type Reception = {
  id: string; etat: string; recueLe: string; traiteeLe: string | null; traiteePar: string | null; contenu: Contenu | null; repere: string | null; partenaire: string | null;
  doublon: { id: string; nom: string } | null; fiches: { id: string; nom: string; typeLabel: string; action: string; aVerifier: boolean }[]; propositions: Prop[];
};

const ETATS: Record<Lien["etat"], [string, Ton]> = { en_attente: ["En attente", "orange"], rempli: ["Rempli", "vert"], expire: ["Expiré", "neutre"], annule: ["Annulé", "neutre"] };
const RECEPTIONS: Record<string, [string, Ton]> = { doublon: ["Doublon à traiter", "rouge"], propositions: ["Propositions à examiner", "orange"], traitee: ["Traitée", "vert"], ecartee: ["Écartée", "neutre"] };
const ACTIONS: Record<string, string> = { creee: "créée", completee: "complétée", rapprochee: "déjà connue" };
const texteErreur = (e: unknown) => (e instanceof ApiError ? e.message : "Action impossible.");
const lisible = (champ: string, valeur: string | null) => (champ === "dateNaissance" && valeur ? valeur.split("-").reverse().join("/") : valeur);

/** Création d'un lien de saisie. Le lien complet n'est montré qu'ici, une seule fois : PROGIX n'en garde qu'une empreinte. */
export function DemanderInformations({ partenaire, onClose, onCree }: { partenaire?: { id: string; nom: string }; onClose: () => void; onCree: () => void }) {
  const [repere, setRepere] = useState("");
  const [cree, setCree] = useState<{ lien: string; expireLe: string } | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);

  async function creer() {
    setEnvoi(true); setErreur("");
    try {
      setCree(await api("/partenaires/informations/liens", { method: "POST", body: JSON.stringify({ repere: repere.trim() || null, partenaireId: partenaire?.id ?? null }) }, { garderSaisie: true }));
      onCree();
    } catch (e) { setErreur(e instanceof ApiError ? e.errors?.repere?.[0] ?? e.message : "Création impossible."); }
    finally { setEnvoi(false); }
  }
  const message = cree && `Bonjour,\n\nPour préparer votre dossier, merci de remplir vos informations sur cette page :\n${cree.lien}\n\nCe lien est personnel, valable jusqu'au ${formatDate(cree.expireLe)}, et ne sert qu'une fois.\n\nCordialement`;

  return (
    <Modal open onOpenChange={(o) => !o && onClose()} large={!!cree} title={cree ? "Lien à envoyer au client" : "Demander les informations"}
      description={cree ? "Copiez-le maintenant : il ne sera plus affiché. Perdu, il suffit d'en créer un autre." : "Le client remplit ses informations sur une page à part, sans compte et sans accès à PROGIX."}
      footer={cree ? <Button onClick={onClose}>Terminé</Button> : <>
        <Button variant="outline" onClick={onClose}>Annuler</Button>
        <Button disabled={envoi || (!partenaire && !repere.trim())} onClick={creer}><Link2 size={16} />{envoi ? "Création..." : "Créer le lien"}</Button>
      </>}>
      {cree && message ? (
        <div className="space-y-4">
          <ACopier label="Lien" texte={cree.lien} />
          <ACopier label="Message prêt à coller" texte={message} haut />
        </div>
      ) : (
        <div className="space-y-3">
          {partenaire ? (
            <p className="rounded-lg bg-fond px-4 py-3 text-[13px]">Fiche : <strong className="break-words">{partenaire.nom}</strong>. Les champs vides seront remplis, les différences vous seront proposées. Un lien encore en attente pour cette fiche sera annulé.</p>
          ) : (
            <Field label="Repère de la demande" required><Input autoFocus maxLength={200} placeholder="Par exemple : villa à Bouskoura" value={repere} onChange={(e) => setRepere(e.target.value)} /></Field>
          )}
          <p className="text-[12px] text-secondaire">{!partenaire && "Le repère reste interne, le client ne le voit pas. "}Le lien est valable 7 jours et ne sert qu&apos;une fois.</p>
          {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
        </div>
      )}
    </Modal>
  );
}

function ACopier({ label, texte, haut }: { label: string; texte: string; haut?: boolean }) {
  const [copie, setCopie] = useState<"" | "ok" | "non">("");
  const copier = () => (navigator.clipboard ? navigator.clipboard.writeText(texte) : Promise.reject(new Error())).then(() => setCopie("ok"), () => setCopie("non"));
  return (
    <div>
      <div className="mb-1.5 flex items-center justify-between gap-3">
        <span className="text-[13px] font-semibold text-secondaire">{label}</span>
        <Button size="sm" variant="outline" onClick={copier} aria-label={`Copier : ${label}`}>{copie === "ok" ? <Check size={14} /> : <Copy size={14} />}{copie === "ok" ? "Copié" : "Copier"}</Button>
      </div>
      <textarea readOnly rows={haut ? 12 : 3} value={texte} aria-label={label} onFocus={(e) => e.target.select()}
        className="w-full resize-none break-words rounded-lg border border-bordure-forte bg-fond px-3 py-2 text-[13px]" />
      {copie === "non" && <p role="alert" className="text-[12px] text-orange-texte">Copie refusée par le navigateur : sélectionnez le texte et copiez-le.</p>}
    </div>
  );
}

/** Suivi des liens envoyés, et traitement des informations reçues. */
export function SuiviInformations({ receptionInitiale, onClose, onOuvrirFiche, onDemander, relecture }: {
  receptionInitiale: string | null; onClose: () => void; onOuvrirFiche: (id: string) => void; onDemander: () => void; relecture: number;
}) {
  const [liens, setLiens] = useState<Lien[] | null>(null);
  const [reception, setReception] = useState(receptionInitiale);
  const [aAnnuler, setAAnnuler] = useState<Lien | null>(null);
  const [erreur, setErreur] = useState("");
  const charger = useCallback(() => api<Lien[]>("/partenaires/informations/liens").then((l) => { setLiens(l); setErreur(""); }).catch((e) => setErreur(texteErreur(e))), []);
  useEffect(() => { void charger(); }, [charger, relecture, reception]);
  useActualisation(["type:DemandeInformations", "type:ReceptionInformations"], () => void charger(), { forcer: true });

  async function annuler() {
    if (!aAnnuler) return;
    try { await api(`/partenaires/informations/liens/${aAnnuler.id}/annuler`, { method: "POST" }); } catch (e) { setErreur(texteErreur(e)); }
    setAAnnuler(null);
    void charger();
  }

  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title={reception ? "Informations reçues" : "Liens de saisie"}
      description={reception ? "Envoyées par le client depuis son lien." : "Liens envoyés aux clients, et ce qu'ils ont renvoyé."}
      footer={reception ? <Button variant="outline" onClick={() => setReception(null)}><ArrowLeft size={16} />Tous les liens</Button> : <Button onClick={onDemander}><Link2 size={16} />Demander les informations</Button>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {reception ? <DetailReception id={reception} onOuvrirFiche={onOuvrirFiche} /> : !liens ? !erreur && <AttenteLignes /> : liens.length === 0 ? (
        <p className="py-10 text-center text-secondaire">Aucun lien pour le moment. Créez-en un pour qu&apos;un client remplisse lui-même ses informations.</p>
      ) : (
        <ul className="space-y-3">
          {liens.map((l) => {
            const r = l.reception, [texte, ton] = r && r.etat !== "traitee" ? RECEPTIONS[r.etat] : ETATS[l.etat];
            return (
              <li key={l.id} className="rounded-xl border border-bordure p-4">
                <div className="flex flex-wrap items-start justify-between gap-2">
                  <div className="min-w-0 flex-1 break-words font-semibold">{l.repere ?? l.partenaire}{l.repere && l.partenaire && <span className="font-normal text-secondaire"> · {l.partenaire}</span>}</div>
                  <Badge ton={ton}>{texte}</Badge>
                </div>
                <div className="mt-1 text-[12px] text-secondaire">
                  Créé le {formatDateHeure(l.creeLe)} par {l.creePar}.{" "}
                  {l.etat === "en_attente" && `Expire le ${formatDateHeure(l.expireLe)}.`}
                  {l.etat === "expire" && `Expiré le ${formatDateHeure(l.expireLe)}.`}
                  {l.etat === "annule" && `Annulé le ${formatDateHeure(l.annuleLe)}${l.annulePar ? ` par ${l.annulePar}` : ""}.`}
                  {l.etat === "rempli" && `Rempli le ${formatDateHeure(l.rempliLe)}.`}
                  {!!r?.aVerifier && ` ${r.aVerifier} fiche${r.aVerifier > 1 ? "s" : ""} à vérifier.`}
                </div>
                {(r || l.etat === "en_attente") && (
                  <div className="mt-3 flex flex-wrap gap-2">
                    {r && <Button size="sm" variant={r.etat === "doublon" || r.etat === "propositions" ? "default" : "outline"} onClick={() => setReception(r.id)}>Voir les informations</Button>}
                    {l.etat === "en_attente" && <Button size="sm" variant="outline" onClick={() => setAAnnuler(l)}>Annuler le lien</Button>}
                  </div>
                )}
              </li>
            );
          })}
        </ul>
      )}
      <Modal open={!!aAnnuler} onOpenChange={(o) => !o && setAAnnuler(null)} title="Annuler ce lien ?" description="Le client ne pourra plus s'en servir. Vous pourrez en créer un autre."
        footer={<><Button variant="outline" onClick={() => setAAnnuler(null)}>Garder le lien</Button><Button variant="danger" onClick={annuler}>Annuler le lien</Button></>} />
    </Sheet>
  );
}

function DetailReception({ id, onOuvrirFiche }: { id: string; onOuvrirFiche: (id: string) => void }) {
  const [r, setR] = useState<Reception | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const charger = useCallback(() => api<Reception>(`/partenaires/informations/receptions/${id}`).then(setR).catch((e) => setErreur(texteErreur(e))), [id]);
  useEffect(() => { void charger(); }, [charger]);
  useActualisation((s) => s.includes(`ReceptionInformations:${id}`) || s.some((x) => x.startsWith("client:")), () => void charger(), { forcer: true });
  const agir = async (chemin: string, corps: unknown = {}) => {
    setEnvoi(true); setErreur("");
    try { setR(await api<Reception>(`/partenaires/informations/receptions/${id}/${chemin}`, { method: "POST", body: JSON.stringify(corps) })); } catch (e) { setErreur(texteErreur(e)); void charger(); }
    finally { setEnvoi(false); }
  };

  if (!r) return erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div> : <AttenteLignes />;
  const c = r.contenu;
  return (
    <div className="space-y-5">
      <div>
        <div className="flex flex-wrap items-start justify-between gap-2">
          <h3 className="min-w-0 flex-1 break-words text-[15px] font-bold">{r.repere ?? r.partenaire}</h3>
          <Badge ton={RECEPTIONS[r.etat][1]}>{RECEPTIONS[r.etat][0]}</Badge>
        </div>
        <p className="text-[12px] text-secondaire">Reçues le {formatDateHeure(r.recueLe)}.{r.traiteePar && r.traiteeLe ? ` Traitées le ${formatDateHeure(r.traiteeLe)} par ${r.traiteePar}.` : ""}</p>
      </div>
      {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {r.etat === "doublon" && (
        <div className="rounded-xl border border-bordure bg-fond p-4">
          <p>{r.doublon ? <>L&apos;ICE ou la CIN reçu appartient déjà à <strong className="break-words">{r.doublon.nom}</strong>. Rien n&apos;a été créé ni modifié.</> : "L'identifiant reçu n'appartient plus à une autre fiche : les informations peuvent être enregistrées normalement."}</p>
          <div className="mt-3 flex flex-wrap gap-2">
            <Button disabled={envoi} onClick={() => agir("rattacher")}>{r.doublon ? "Rattacher à cette fiche" : "Enregistrer"}</Button>
            <Button variant="outline" disabled={envoi} onClick={() => agir("ecarter")}>Écarter</Button>
            {r.doublon && <Button variant="ghost" onClick={() => onOuvrirFiche(r.doublon!.id)}>Ouvrir la fiche</Button>}
          </div>
          {r.doublon && <p className="mt-2 text-[12px] text-secondaire">Rattacher remplit les champs vides de cette fiche et propose les différences une par une.</p>}
        </div>
      )}
      {r.propositions.length > 0 && (
        <section>
          <h3 className="mb-2 text-[15px] font-bold">Différences avec les fiches</h3>
          <ul className="space-y-2">{r.propositions.map((p) => <LigneProposition key={p.id} p={p} fiche={p.fiche} envoi={envoi} onDecider={(accepter) => agir(`propositions/${p.id}`, { accepter })} />)}</ul>
        </section>
      )}
      {r.fiches.length > 0 && (
        <section>
          <h3 className="mb-2 text-[15px] font-bold">Fiches concernées</h3>
          <ul className="divide-y divide-bordure rounded-xl border border-bordure">
            {r.fiches.map((f) => (
              <li key={f.id} className="flex flex-wrap items-center gap-2 px-4 py-2.5">
                <span className="min-w-0 flex-1 basis-40 break-words"><strong>{f.nom}</strong><span className="block text-[12px] text-secondaire">{f.typeLabel}, {ACTIONS[f.action] ?? f.action}</span></span>
                {f.aVerifier && <Badge ton="orange">À vérifier</Badge>}
                <Button size="sm" variant="outline" onClick={() => onOuvrirFiche(f.id)}>Ouvrir</Button>
              </li>
            ))}
          </ul>
        </section>
      )}
      <section>
        <h3 className="mb-2 text-[15px] font-bold">Ce que le client a écrit</h3>
        {!c ? <p className="text-[13px] text-secondaire">Ces informations ont été effacées 30 jours après leur traitement. Les fiches, elles, sont gardées.</p> : (
          <dl className="divide-y divide-bordure text-[13px]">
            <Donnee label="Catégorie" valeur={c.nature === "morale" ? "Société" : "Particulier"} />
            {[...(c.nature === "morale" ? CHAMPS_MORALE : CHAMPS_PHYSIQUE), ...CHAMPS_COORDONNEES].map((x) => <Donnee key={x.cle} label={x.label} valeur={lisible(x.cle, c[x.cle] as string | null)} />)}
            {PARTENAIRES.map((p) => { const v = c[p.cle] as Record<string, string | null> | null; return <Donnee key={p.cle} label={p.label} valeur={v && [v.nom, v.adresse, v.telephone, v.email].filter(Boolean).join(", ")} />; })}
          </dl>
        )}
      </section>
    </div>
  );
}

const Donnee = ({ label, valeur }: { label: string; valeur: string | null | undefined }) => valeur ? (
  <div className="flex justify-between gap-4 py-1.5"><dt className="shrink-0 text-secondaire">{label}</dt><dd className="min-w-0 break-words text-right font-semibold">{valeur}</dd></div>
) : null;

function LigneProposition({ p, fiche, envoi, onDecider }: { p: Pick<Prop, "champ" | "valeur" | "actuelle"> & Partial<Prop>; fiche?: string; envoi: boolean; onDecider: (accepter: boolean) => void }) {
  return (
    <li className="rounded-xl border border-bordure p-3 text-[13px]">
      <div className="break-words font-semibold">{LABELS[p.champ] ?? p.champ}{fiche && <span className="font-normal text-secondaire"> · {fiche}</span>}</div>
      <div className="mt-1 grid gap-x-4 gap-y-1 sm:grid-cols-2">
        {(!p.etat || p.etat === "en_attente") && <div className="min-w-0 break-words"><span className="text-secondaire">Dans la fiche : </span>{lisible(p.champ, p.actuelle) || "vide"}</div>}
        <div className="min-w-0 break-words"><span className="text-secondaire">Reçu : </span><strong>{lisible(p.champ, p.valeur)}</strong></div>
      </div>
      {!p.etat || p.etat === "en_attente" ? (
        <div className="mt-2 flex gap-2">
          <Button size="sm" disabled={envoi} onClick={() => onDecider(true)}>Accepter</Button>
          <Button size="sm" variant="outline" disabled={envoi} onClick={() => onDecider(false)}>Refuser</Button>
        </div>
      ) : <p className="mt-1 text-[12px] text-secondaire">{p.etat === "acceptee" ? "Acceptée" : "Refusée"} par {p.par} le {formatDateHeure(p.le)}.</p>}
    </li>
  );
}

type PropFiche = Pick<Prop, "id" | "champ" | "valeur" | "actuelle"> & { receptionId: string };

/** Dans la fiche : contrôle d'une fiche remplie par le client, et différences encore à examiner. `onEcrite` signale une valeur acceptée. */
export function ControleInformations({ id, aVerifier, verifieLe, verifiePar, onVerifiee, onEcrite }: {
  id: string; aVerifier: boolean; verifieLe: string | null; verifiePar: string | null; onVerifiee: () => void; onEcrite: (champ: string) => void;
}) {
  const [props, setProps] = useState<PropFiche[]>([]);
  const [envoi, setEnvoi] = useState(false);
  const [erreur, setErreur] = useState("");
  const charger = useCallback(() => api<PropFiche[]>(`/partenaires/informations/fiches/${id}/propositions`).then(setProps).catch(() => setProps([])), [id]);
  useEffect(() => { void charger(); }, [charger]);
  const agir = async (geste: () => Promise<unknown>, ensuite: () => void) => {
    setEnvoi(true); setErreur("");
    try { await geste(); ensuite(); } catch (e) { setErreur(texteErreur(e)); } finally { setEnvoi(false); void charger(); }
  };
  return (
    <>
      {aVerifier && (
        <div className="flex flex-wrap items-center gap-3 rounded-xl bg-orange-fond px-4 py-3 text-orange-texte">
          <span className="min-w-0 flex-1 basis-48"><strong>À vérifier.</strong> Des informations viennent du client : contrôlez-les, corrigez-les au besoin.</span>
          <Button size="sm" disabled={envoi} onClick={() => agir(() => api(`/partenaires/${id}/verifier`, { method: "POST" }, { garderSaisie: true }), onVerifiee)}>Marquer vérifié</Button>
        </div>
      )}
      {!aVerifier && verifieLe && <p className="text-[12px] text-secondaire">Informations du client vérifiées le {formatDateHeure(verifieLe)} par {verifiePar}.</p>}
      {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {props.length > 0 && (
        <section>
          <h3 className="mb-2 text-[15px] font-bold">Différences reçues du client</h3>
          <ul className="space-y-2">
            {props.map((p) => <LigneProposition key={p.id} p={p} envoi={envoi} onDecider={(accepter) => agir(
              () => api(`/partenaires/informations/receptions/${p.receptionId}/propositions/${p.id}`, { method: "POST", body: JSON.stringify({ accepter }) }, { garderSaisie: true }), () => { if (accepter) onEcrite(p.champ); })} />)}
          </ul>
        </section>
      )}
    </>
  );
}
