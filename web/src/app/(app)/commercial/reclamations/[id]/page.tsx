"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { useParams } from "next/navigation";
import { ArrowLeft } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate, formatDateHeure } from "@/lib/utils";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Documents } from "@/components/documents";
import { Field, Input, Select } from "@/components/ui/input";
import { DELAIS_RECLAMATION, ETAPES_RECLAMATION, SOCIETES } from "../../commun/libelles";
import { texteErreur } from "../../parametres/utilitaires";
import { type OptionsReclamation, texteDuree } from "../nouvelle";

type Detail = {
  reclamation: {
    id: string; numero: string; entite: string; dateReception: string; ficheId: string; partenaireId: string | null; client: string;
    affaire: { id: string; code: string; projet: string } | null; projet: string | null; ville: string | null; description: string;
    support: string; origine: string; natureProduits: string[]; natureServices: string[]; natureAutre: string | null;
    etape: string; enregistreeParNom: string; creeLe: string;
    serviceCode: string | null; responsableId: string | null; responsableNom: string | null; delai: string; echeance: string | null; horsDelai: boolean;
    escaladeLe: string | null; nombreRelances: number;
    typeTraitement: string | null; typeTraitementAutre: string | null; actionMenee: string | null; traitementViseLe: string | null;
    verificationPrevueLe: string | null; verificationResultat: string | null; verificationCommentaire: string | null; verificationViseeLe: string | null;
    analyseCommentaire: string | null; actionCorrective: boolean | null; ficheProgresNumero: string | null; analyseLe: string | null; clotureeLe: string | null;
  };
  droits: { peutTraiter: boolean; peutVerifier: boolean; peutAnalyser: boolean; peutReaffecter: boolean };
  chronologie: { id: string; date: string; contenu: string; par: string }[];
};
type Referentiels = { listes: Record<string, { code: string; libelle: string }[]>; services: { code: string; libelle: string }[] };

const RESULTATS: Record<string, string> = { efficace: "Efficace", non_efficace: "Non efficace", non_effectue: "Non effectué" };
const aujourdhui = () => new Date().toISOString().slice(0, 10);
const plusJours = (n: number) => { const d = new Date(); d.setDate(d.getDate() + n); return d.toISOString().slice(0, 10); };

const Carte = ({ titre, children, ton }: { titre: string; children: React.ReactNode; ton?: "alerte" }) => (
  <section className={cn("rounded-xl border bg-white p-6", ton === "alerte" ? "border-orange-texte/40" : "border-bordure")}>
    <h2 className="text-[15px] font-bold">{titre}</h2>
    <div className="mt-4">{children}</div>
  </section>
);

const Valeur = ({ label, children }: { label: string; children: React.ReactNode }) => (
  <div>
    <dt className="text-[12px] font-semibold uppercase tracking-wide text-attenue">{label}</dt>
    <dd className="mt-0.5 text-sm">{children || <span className="text-attenue">-</span>}</dd>
  </div>
);

const ZoneTexte = ({ valeur, onChange, rows = 3, invalide, id }: { valeur: string; onChange: (v: string) => void; rows?: number; invalide?: boolean; id?: string }) => (
  <textarea id={id} rows={rows} maxLength={4000} aria-invalid={invalide} value={valeur} onChange={(e) => onChange(e.target.value)}
    className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15 aria-[invalid=true]:border-rouge-vif" />
);

/** Fiche d'une réclamation : identification, puis le formulaire de l'étape en cours selon les droits de la personne. */
export default function ReclamationPage() {
  const { id } = useParams<{ id: string }>();
  const [vue, setVue] = useState<Detail | null>(null);
  const [ref, setRef] = useState<Referentiels | null>(null);
  const [erreur, setErreur] = useState("");
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);
  const [envoi, setEnvoi] = useState(false);

  const recharger = useCallback(async () => {
    try { setVue(await api<Detail>(`/commercial/reclamations/${id}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError && e.status === 404 ? "Cette réclamation n'existe pas ou n'est pas accessible." : texteErreur(e, "La réclamation n'a pas pu être chargée.")); }
  }, [id]);
  useEffect(() => { recharger(); }, [recharger]);
  useEffect(() => { api<Referentiels>("/commercial/parametres/referentiels").then(setRef).catch(() => undefined); }, []);

  // Étape du circuit : envoi, puis rechargement de la fiche.
  const agir = async (chemin: string, corps: unknown, reussite: string) => {
    setEnvoi(true); setMessage(null);
    try {
      await api(`/commercial/reclamations/${id}/${chemin}`, { method: "POST", body: JSON.stringify(corps) });
      await recharger();
      setMessage({ ok: true, texte: reussite });
      return true;
    } catch (e) { setMessage({ ok: false, texte: texteErreur(e, "L'action a échoué.") }); return false; }
    finally { setEnvoi(false); }
  };

  if (!vue) return erreur ? (
    <div className="max-w-3xl">
      <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>
      <Link href="/commercial/reclamations" className="mt-4 inline-block text-[13px] font-semibold text-marine hover:underline">Retour aux réclamations</Link>
    </div>
  ) : <AttenteFiche />;

  const { reclamation: r, droits, chronologie } = vue;
  const e = ETAPES_RECLAMATION[r.etape] ?? { label: r.etape, ton: "neutre" as const };
  const libelle = (type: string, code: string) => ref?.listes[type]?.find((l) => l.code === code)?.libelle ?? code;
  const service = ref?.services.find((s) => s.code === r.serviceCode)?.libelle ?? r.serviceCode;
  const nature = [...r.natureServices.map((c) => libelle("nature_service", c)), ...r.natureProduits.map((c) => libelle("produit", c)), r.natureAutre].filter(Boolean).join(", ");
  const attente = r.etape === "traitement" && r.echeance ? (new Date(r.echeance).getTime() - Date.now()) / 3_600_000 : null;
  const SUPPORTS: Record<string, string> = { mail: "Courriel", fax: "Fax", verbal: "Verbal", telephone: "Téléphone", ecrit: "Écrit" };
  const ORIGINES: Record<string, string> = { decideur: "Décideur", rc: "Responsable de chantier", ts: "Technicien de suivi", tc: "Technico-commercial" };
  const TRAITEMENTS: Record<string, string> = { corriger: "Corriger", indemniser: "Indemniser", remplacer: "Remplacer", autre: "Autre" };

  return (
    <div className="max-w-5xl">
      <Link href="/commercial/reclamations" className="inline-flex items-center gap-1.5 text-[13px] font-semibold text-secondaire hover:text-texte">
        <ArrowLeft className="h-4 w-4" aria-hidden />Réclamations
      </Link>
      <div className="mt-3 flex flex-wrap items-center gap-3">
        <h1 className="font-display text-2xl font-bold">{r.numero}</h1>
        <Badge ton={e.ton}>{e.label}</Badge>
        {r.horsDelai && <Badge ton="rouge">Hors délai</Badge>}
        {r.nombreRelances > 0 && <Badge ton="orange">{r.nombreRelances} relance{r.nombreRelances > 1 ? "s" : ""}</Badge>}
      </div>
      <p className="mt-1 text-[13px] text-secondaire">
        {r.partenaireId ? <Link href={`/clients/${r.partenaireId}`} className="font-semibold text-texte hover:underline">{r.client}</Link> : <span className="font-semibold text-texte">{r.client}</span>}
        {" · "}{SOCIETES[r.entite] ?? r.entite} · reçue le {formatDate(r.dateReception)} · enregistrée par {r.enregistreeParNom}
      </p>

      {message && (
        <div role={message.ok ? "status" : "alert"} className={cn("mt-4 rounded-lg px-4 py-2.5 text-[13px]", message.ok ? "bg-vert-fond text-vert-texte" : "bg-rouge-fond text-rouge-texte")}>{message.texte}</div>
      )}

      <div className="mt-5 flex flex-col gap-5">
        <Carte titre="Identification">
          <dl className="grid gap-4 sm:grid-cols-3">
            <Valeur label="Projet">{r.projet}</Valeur>
            <Valeur label="Ville">{r.ville}</Valeur>
            <Valeur label="Affaire">{r.affaire ? `${r.affaire.code} · ${r.affaire.projet}` : ""}</Valeur>
            <Valeur label="Support">{SUPPORTS[r.support] ?? r.support}</Valeur>
            <Valeur label="Origine">{ORIGINES[r.origine] ?? r.origine}</Valeur>
            <Valeur label="Nature">{nature}</Valeur>
          </dl>
          <p className="mt-4 whitespace-pre-wrap rounded-lg bg-fond px-4 py-3 text-sm">{r.description}</p>
        </Carte>

        <Carte titre="Traitement" ton={r.horsDelai ? "alerte" : undefined}>
          <dl className="grid gap-4 sm:grid-cols-4">
            <Valeur label="Service">{service}</Valeur>
            <Valeur label="Responsable">{r.responsableNom}</Valeur>
            <Valeur label="Délai">{DELAIS_RECLAMATION[r.delai] ?? r.delai}</Valeur>
            <Valeur label="Échéance">
              {r.echeance && <>{formatDateHeure(r.echeance)}
                {attente !== null && <span className={cn("block text-[12px] font-semibold", attente < 0 ? "text-rouge-texte" : "text-secondaire")}>{attente < 0 ? `Hors délai de ${texteDuree(attente)}` : `Reste ${texteDuree(attente)}`}</span>}</>}
            </Valeur>
          </dl>
          {r.escaladeLe && <p className="mt-3 text-[13px] text-rouge-texte">Escaladée au directeur commercial le {formatDateHeure(r.escaladeLe)}.</p>}
          {r.traitementViseLe && (
            <dl className="mt-4 grid gap-4 border-t border-bordure pt-4 sm:grid-cols-3">
              <Valeur label="Traitement">{TRAITEMENTS[r.typeTraitement ?? ""] ?? r.typeTraitement}{r.typeTraitementAutre ? ` : ${r.typeTraitementAutre}` : ""}</Valeur>
              <Valeur label="Visé le">{formatDate(r.traitementViseLe)}</Valeur>
              <Valeur label="Vérification prévue le">{formatDate(r.verificationPrevueLe)}</Valeur>
              <div className="sm:col-span-3"><Valeur label="Action menée"><span className="whitespace-pre-wrap">{r.actionMenee}</span></Valeur></div>
            </dl>
          )}
          {droits.peutTraiter && <FormTraiter envoi={envoi} onEnvoyer={(c) => agir("traiter", c, "Traitement visé, la Qualité est prévenue.")} />}
          {droits.peutReaffecter && <Reaffectation r={r} envoi={envoi} onEnvoyer={(c) => agir("reaffecter", c, "Réclamation réaffectée.")} />}
        </Carte>

        {(r.verificationViseeLe || droits.peutVerifier) && (
          <Carte titre="Vérification">
            {r.verificationViseeLe && (
              <dl className="grid gap-4 sm:grid-cols-3">
                <Valeur label="Résultat">{RESULTATS[r.verificationResultat ?? ""] ?? r.verificationResultat}</Valeur>
                <Valeur label="Vérifiée le">{formatDate(r.verificationViseeLe)}</Valeur>
                <Valeur label="Commentaire"><span className="whitespace-pre-wrap">{r.verificationCommentaire}</span></Valeur>
              </dl>
            )}
            {droits.peutVerifier && <FormVerifier envoi={envoi} onEnvoyer={(c) => agir("verifier", c, c.resultat === "efficace" ? "Traitement vérifié, passage à l'analyse." : "Réclamation renvoyée en traitement.")} />}
          </Carte>
        )}

        {(r.analyseLe || droits.peutAnalyser) && (
          <Carte titre="Analyse et clôture">
            {r.analyseLe && (
              <dl className="grid gap-4 sm:grid-cols-3">
                <Valeur label="Action corrective">{r.actionCorrective ? "Oui" : "Non"}</Valeur>
                <Valeur label="Fiche progrès">{r.ficheProgresNumero}</Valeur>
                <Valeur label="Clôturée le">{formatDate(r.clotureeLe)}</Valeur>
                <div className="sm:col-span-3"><Valeur label="Commentaire"><span className="whitespace-pre-wrap">{r.analyseCommentaire}</span></Valeur></div>
              </dl>
            )}
            {droits.peutAnalyser && <FormAnalyser envoi={envoi} onEnvoyer={(c) => agir("analyser", c, "Réclamation clôturée.")} />}
          </Carte>
        )}

        <Documents contexte="commercial_reclamation" cibleId={r.id} lectureSeule={r.etape === "cloturee"} titre="Pièces jointes" />

        <Carte titre="Chronologie">
          {chronologie.length === 0 ? <p className="text-[13px] text-secondaire">Aucune trace pour le moment.</p> : (
            <ol className="flex flex-col gap-3">
              {chronologie.map((c) => (
                <li key={c.id} className="border-l-2 border-bordure-forte pl-4">
                  <p className="text-sm">{c.contenu}</p>
                  <p className="text-[12px] text-attenue">{formatDateHeure(c.date)} · {c.par}</p>
                </li>
              ))}
            </ol>
          )}
        </Carte>
      </div>
    </div>
  );
}

const Actions = ({ children }: { children: React.ReactNode }) => <div className="mt-5 border-t border-bordure pt-5">{children}</div>;

/** Le responsable désigné vise le traitement : type, action menée, date de vérification (7 jours par défaut). */
function FormTraiter({ envoi, onEnvoyer }: { envoi: boolean; onEnvoyer: (c: unknown) => Promise<boolean> }) {
  const [options, setOptions] = useState<OptionsReclamation | null>(null);
  const [type, setType] = useState("corriger");
  const [autre, setAutre] = useState("");
  const [action, setAction] = useState("");
  const [date, setDate] = useState("");
  useEffect(() => {
    // Les options servent à lire le délai de vérification réglé ; sans droit de saisie, 7 jours par défaut.
    api<OptionsReclamation>("/commercial/reclamations/options").then((o) => { setOptions(o); setDate(plusJours(o.joursVerification)); }).catch(() => setDate(plusJours(7)));
  }, []);
  const types = options?.typesTraitement ?? [{ code: "corriger", libelle: "Corriger" }, { code: "indemniser", libelle: "Indemniser" }, { code: "remplacer", libelle: "Remplacer" }, { code: "autre", libelle: "Autre" }];
  return (
    <Actions>
      <form className="grid gap-4 sm:grid-cols-2" onSubmit={(ev) => { ev.preventDefault(); onEnvoyer({ typeTraitement: type, typeTraitementAutre: type === "autre" ? autre : null, actionMenee: action, verificationPrevueLe: date || null }); }}>
        <h3 className="text-[14px] font-bold sm:col-span-2">Viser le traitement</h3>
        <Field label="Type de traitement" required><Select value={type} onChange={(e) => setType(e.target.value)}>{types.map((t) => <option key={t.code} value={t.code}>{t.libelle}</option>)}</Select></Field>
        {type === "autre" && <Field label="Précisez" required><Input value={autre} maxLength={300} onChange={(e) => setAutre(e.target.value)} /></Field>}
        <Field label="Action menée" required className="sm:col-span-2"><ZoneTexte valeur={action} onChange={setAction} /></Field>
        <Field label="Vérification prévue le" required><Input type="date" min={aujourdhui()} value={date} onChange={(e) => setDate(e.target.value)} /></Field>
        <div className="flex items-end justify-end sm:col-span-2"><Button type="submit" disabled={envoi || action.trim().length < 5}>Viser le traitement</Button></div>
      </form>
    </Actions>
  );
}

/** La Qualité vérifie le traitement : efficace passe à l'analyse, sinon retour en traitement avec un commentaire. */
function FormVerifier({ envoi, onEnvoyer }: { envoi: boolean; onEnvoyer: (c: { resultat: string; commentaire: string }) => Promise<boolean> }) {
  const [resultat, setResultat] = useState("efficace");
  const [commentaire, setCommentaire] = useState("");
  return (
    <Actions>
      <form className="grid gap-4" onSubmit={(ev) => { ev.preventDefault(); onEnvoyer({ resultat, commentaire }); }}>
        <h3 className="text-[14px] font-bold">Vérifier le traitement</h3>
        <div role="radiogroup" aria-label="Résultat de la vérification" className="flex flex-wrap gap-2">
          {Object.entries(RESULTATS).map(([k, l]) => (
            <label key={k} className={cn("flex h-10 cursor-pointer items-center rounded-lg border px-4 text-[13px] font-semibold", resultat === k ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white")}>
              <input type="radio" name="resultat" className="sr-only" checked={resultat === k} onChange={() => setResultat(k)} />{l}
            </label>
          ))}
        </div>
        <Field label={resultat === "efficace" ? "Commentaire" : "Commentaire (obligatoire)"} required={resultat !== "efficace"}><ZoneTexte valeur={commentaire} onChange={setCommentaire} /></Field>
        {resultat !== "efficace" && <p className="text-[13px] text-secondaire">La réclamation retourne en traitement avec une nouvelle échéance, et le responsable est prévenu.</p>}
        <div className="flex justify-end"><Button type="submit" disabled={envoi || (resultat !== "efficace" && !commentaire.trim())}>{resultat === "efficace" ? "Valider la vérification" : "Renvoyer en traitement"}</Button></div>
      </form>
    </Actions>
  );
}

/** La Qualité analyse puis clôture : une action corrective demande le numéro de fiche progrès. */
function FormAnalyser({ envoi, onEnvoyer }: { envoi: boolean; onEnvoyer: (c: unknown) => Promise<boolean> }) {
  const [commentaire, setCommentaire] = useState("");
  const [corrective, setCorrective] = useState(false);
  const [fiche, setFiche] = useState("");
  return (
    <Actions>
      <form className="grid gap-4 sm:grid-cols-2" onSubmit={(ev) => { ev.preventDefault(); onEnvoyer({ commentaire, actionCorrective: corrective, ficheProgresNumero: corrective ? fiche : null }); }}>
        <h3 className="text-[14px] font-bold sm:col-span-2">Analyser et clôturer</h3>
        <Field label="Commentaire d'analyse" required className="sm:col-span-2"><ZoneTexte valeur={commentaire} onChange={setCommentaire} /></Field>
        <label className="flex cursor-pointer items-center gap-2 text-[13px] font-semibold text-secondaire">
          <input type="checkbox" className="h-4 w-4 accent-marine" checked={corrective} onChange={(e) => setCorrective(e.target.checked)} />Une action corrective est nécessaire
        </label>
        {corrective && <Field label="Numéro de fiche progrès" required><Input value={fiche} maxLength={50} onChange={(e) => setFiche(e.target.value)} /></Field>}
        <div className="flex justify-end sm:col-span-2"><Button type="submit" disabled={envoi || !commentaire.trim() || (corrective && !fiche.trim())}>Clôturer la réclamation</Button></div>
      </form>
    </Actions>
  );
}

/** Réaffectation par le directeur commercial, tant que la réclamation est en traitement. */
function Reaffectation({ r, envoi, onEnvoyer }: { r: Detail["reclamation"]; envoi: boolean; onEnvoyer: (c: unknown) => Promise<boolean> }) {
  const [ouvert, setOuvert] = useState(false);
  const [options, setOptions] = useState<OptionsReclamation | null>(null);
  const [erreur, setErreur] = useState("");
  const [serviceCode, setServiceCode] = useState(r.serviceCode ?? "");
  const [responsableId, setResponsableId] = useState("");
  const [delai, setDelai] = useState("");
  const ouvrir = () => {
    setOuvert(true);
    api<OptionsReclamation>("/commercial/reclamations/options").then(setOptions).catch((e) => setErreur(texteErreur(e, "Les options n'ont pas pu être chargées.")));
  };
  if (!ouvert) return <Actions><Button variant="outline" onClick={ouvrir}>Réaffecter</Button></Actions>;
  const service = options?.services.find((s) => s.code === serviceCode);
  const responsables = (service?.responsables ?? []).filter((p) => !p.entite || p.entite === r.entite);
  return (
    <Actions>
      <form className="grid gap-4 sm:grid-cols-3" onSubmit={async (ev) => { ev.preventDefault(); if (await onEnvoyer({ serviceCode, responsableId, delai: delai || null })) setOuvert(false); }}>
        <h3 className="text-[14px] font-bold sm:col-span-3">Réaffecter la réclamation</h3>
        {erreur && <p role="alert" className="text-[13px] text-rouge-texte sm:col-span-3">{erreur}</p>}
        <Field label="Service" required>
          <Select value={serviceCode} onChange={(e) => { setServiceCode(e.target.value); setResponsableId(""); }}>
            {options?.services.map((s) => <option key={s.code} value={s.code}>{s.libelle}</option>)}
          </Select>
        </Field>
        <Field label="Nouveau responsable" required>
          <Select value={responsableId} onChange={(e) => setResponsableId(e.target.value)}>
            <option value="">Choisir...</option>
            {responsables.map((p) => <option key={p.id} value={p.id}>{p.nom}</option>)}
          </Select>
        </Field>
        <Field label="Délai">
          <Select value={delai} onChange={(e) => setDelai(e.target.value)}>
            <option value="">Inchangé ({DELAIS_RECLAMATION[r.delai] ?? r.delai})</option>
            {options?.delais.map((d) => <option key={d.code} value={d.code}>{d.libelle}</option>)}
          </Select>
        </Field>
        <div className="flex justify-end gap-2 sm:col-span-3">
          <Button type="button" variant="ghost" onClick={() => setOuvert(false)}>Annuler</Button>
          <Button type="submit" disabled={envoi || !responsableId}>Réaffecter</Button>
        </div>
      </form>
    </Actions>
  );
}
