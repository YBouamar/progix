"use client";

import { useState } from "react";
import { Download, FileDown, FileText, MailCheck, Send } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { envoyerFichier } from "@/lib/fichiers";
import { cn, formatDate, formatDateHeure } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { SignatureDoc } from "@/components/signature-doc";
import { type SituationBct, TON_BCT } from "../../execution/fiche";
import { CreationBordereauBct, type PreparationCourrier } from "./courriers";
import { Partie } from "@/components/ui/partie";
import { citerDalle, NomDalle } from "@/components/dalle";

type Envoi = {
  id: string; numero: number; version: string; envoyeLe: string; declarePar: string; declareLe: string; repris: boolean;
  bordereau: { id: string; projetId: string; numero: string; signe: boolean } | null;
  reponse: "valide" | "non_valide" | null; reponseLe: string | null; motif: string | null; rapportId: string | null; reponsePar: string | null; reponseSaisieLe: string | null;
  annuleLe: string | null; annulePar: string | null; annuleMotif: string | null;
};
type Attente = { envoiId: string; numero: number; envoyeLe: string; peutRepondre: boolean; peutAnnuler: boolean; autres: { envoiId: string; numero: number; reference: string; emplacement?: string }[] };
/** Circuit d'une dalle : sa situation, les gestes permis, et tous ses envois. */
export type CircuitBct = SituationBct & { peutEnvoyer: boolean; bordereauxPrets: string[]; attente: Attente | null; envois: Envoi[] };
type Bordereau = {
  courrier: { id: string; numero: string; dateCourrier: string; modification: boolean; emisPar: string; signePar: string | null; signeLe: string | null; annule: boolean };
  dalles: string[]; peutSigner: boolean;
};
export type Bordereaux = { preparation: PreparationCourrier; bordereaux: Bordereau[] };

const iso = () => new Date().toLocaleDateString("fr-CA");
const ZONE = "w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm max-md:text-[16px] focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15";
const Erreur = ({ children }: { children: string }) => children ? <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{children}</div> : null;
const message = (e: unknown) => e instanceof ApiError ? e.message : "Enregistrement impossible.";

/**
 * Bureau de contrôle technique (décidé le 2026-12-22) : le bordereau signé, son envoi déclaré, puis la réponse avec son rapport. Non validés, les plans
 * se reprennent et repartent avec un nouveau bordereau ; validés, l'étape 2 est faite et les plans figés.
 */
export function BureauControle({ projetId, dalleId, reference, emplacement, circuit: c, donnees, modification, bons, onChange }: {
  projetId: string; dalleId: string; reference: string; emplacement?: string; circuit: CircuitBct; donnees: Bordereaux | null; modification: boolean;
  /** Plans déclarés bons pour envoi par l'ingénieur d'exécution : sans cela, rien ne part. */
  bons: boolean; onChange: () => void;
}) {
  const [fenetre, setFenetre] = useState<{ genre: "bordereau" | "reponse" | "annuler" } | { genre: "envoi"; bordereau: Bordereau } | null>(null);
  const fait = () => { setFenetre(null); onChange(); };
  const siens = donnees?.bordereaux.filter((b) => b.dalles.includes(dalleId)) ?? [];
  const partis = new Set(c.envois.filter((e) => !e.annuleLe && e.bordereau).map((e) => e.bordereau!.id));
  // Bordereaux qui ne figurent pas déjà dans l'historique des envois.
  const enPreparation = siens.filter((b) => !partis.has(b.courrier.id) && !b.courrier.annule);
  const peutGenerer = donnees?.preparation.dalles.some((d) => d.id === dalleId && d.bordereauBct);

  return (
    <Partie simple code="execution/dalle/bureau" titre="Bureau de contrôle" badges={<Badge ton={TON_BCT[c.code]}>{c.label}</Badge>}
      actions={peutGenerer && <Button size="sm" variant={enPreparation.length > 0 ? "outline" : "default"} onClick={() => setFenetre({ genre: "bordereau" })}><FileText size={15} />Générer le bordereau</Button>}>
      {donnees && <p className="mt-1 text-[13px] text-secondaire">Bureau de contrôle du projet : {donnees.preparation.bct ?? <span className="font-semibold text-orange-texte">non renseigné, à ajouter dans l&apos;onglet Équipe et partenaires</span>}</p>}

      {enPreparation.map((b) => {
        const pret = c.peutEnvoyer && c.bordereauxPrets.includes(b.courrier.id);
        const perime = !!b.courrier.signePar && !c.attente && c.code !== "validee" && !c.bordereauxPrets.includes(b.courrier.id);
        return (
          <div key={b.courrier.id} className="mt-3 rounded-lg border border-bordure px-4 py-3 text-[13px]">
            <div className="flex flex-wrap items-center gap-2">
              <span className="font-display font-bold text-marine">Bordereau {b.courrier.numero}</span>
              <span className="text-secondaire">{formatDate(b.courrier.dateCourrier)} · établi par {b.courrier.emisPar}</span>
              {b.courrier.modification && <Badge ton="orange">Modification</Badge>}
              {b.dalles.length > 1 && <Badge>{b.dalles.length} dalles</Badge>}
            </div>
            <SignatureDoc signePar={b.courrier.signePar} signeLe={b.courrier.signeLe} quoi="le bordereau" url={`/projets/${projetId}/bordereau-bct/${b.courrier.id}`} peutSigner={b.peutSigner} onSigne={onChange} />
            {pret && <Button size="sm" className="mt-3 max-md:h-11 max-md:w-full" disabled={!bons} onClick={() => setFenetre({ genre: "envoi", bordereau: b })}><Send size={15} />Envoyé au bureau de contrôle</Button>}
            {pret && !bons && <p className="mt-2 text-[12px] text-orange-texte">L&apos;envoi attend que l&apos;ingénieur d&apos;exécution déclare les plans bons, ci-dessus.</p>}
            {perime && <p className="mt-2 text-[12px] text-orange-texte">Les plans ont changé de version depuis ce bordereau : générez-en un nouveau pour l&apos;envoi.</p>}
          </div>
        );
      })}

      {c.attente && (
        <div className="mt-3 rounded-lg border border-marine/25 bg-marine/5 px-4 py-3 text-[13px]">
          <p><span className="font-semibold">Envoi n° {c.attente.numero}</span>, parti le {formatDate(c.attente.envoyeLe)} : la réponse du bureau de contrôle est attendue. Les plans ne changent pas d&apos;ici là.</p>
          <div className="mt-2 flex flex-wrap gap-2 max-md:[&>button]:h-11 max-md:[&>button]:w-full">
            {c.attente.peutRepondre && <Button size="sm" onClick={() => setFenetre({ genre: "reponse" })}><MailCheck size={15} />Réponse du bureau de contrôle</Button>}
            {c.attente.peutAnnuler && <Button size="sm" variant="outline" onClick={() => setFenetre({ genre: "annuler" })}>Annuler cet envoi</Button>}
          </div>
        </div>
      )}
      {c.code === "non_validee" && !c.attente && <p className="mt-2 text-[13px] text-secondaire">Ouvrez une modification pour reprendre les plans, puis générez un nouveau bordereau.</p>}

      {c.envois.length > 0 && (
        <>
          <h5 className="mt-4 text-[13px] font-semibold text-secondaire">Historique des envois</h5>
          <ol className="mt-1.5 space-y-2">{c.envois.map((e) => <LigneEnvoi key={e.id} e={e} pdf={!!donnees} />)}</ol>
        </>
      )}

      {fenetre?.genre === "bordereau" && donnees && <CreationBordereauBct projetId={projetId} preparation={donnees.preparation} dalleId={dalleId} modification={modification} onClose={() => setFenetre(null)} onFait={fait} />}
      {fenetre?.genre === "envoi" && <DeclarerEnvoi projetId={projetId} bordereau={fenetre.bordereau} onClose={() => setFenetre(null)} onFait={fait} />}
      {fenetre?.genre === "reponse" && c.attente && <SaisirReponse projetId={projetId} reference={reference} emplacement={emplacement} attente={c.attente} onClose={() => setFenetre(null)} onFait={fait} />}
      {fenetre?.genre === "annuler" && c.attente && <AnnulerEnvoi projetId={projetId} attente={c.attente} onClose={() => setFenetre(null)} onFait={fait} />}
    </Partie>
  );
}

/**
 * Zone d'une autre activité que la post-tension : le bordereau au bureau de contrôle s'établit, se signe et s'imprime ici, sans envoi à déclarer.
 * Sa validation reste une étape propre à l'activité.
 */
export function BordereauBct({ projetId, dalleId, donnees, modification, onChange }: { projetId: string; dalleId: string; donnees: Bordereaux; modification: boolean; onChange: () => void }) {
  const peutCreer = donnees.preparation.dalles.some((d) => d.id === dalleId && d.bordereauBct);
  const [creation, setCreation] = useState(false);
  const siens = donnees.bordereaux.filter((b) => b.dalles.includes(dalleId));
  if (!peutCreer && siens.length === 0) return null;
  return (
    <section>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h4 className="text-[15px] font-bold">Bordereau d&apos;envoi au bureau de contrôle</h4>
        {peutCreer && <Button size="sm" variant="outline" onClick={() => setCreation(true)}><FileText size={15} />Générer le bordereau</Button>}
      </div>
      <p className="mt-1 text-[13px] text-secondaire">Bureau de contrôle du projet : {donnees.preparation.bct ?? <span className="font-semibold text-orange-texte">non renseigné, à ajouter dans l&apos;onglet Équipe et partenaires</span>}</p>
      {siens.map(({ courrier: c, peutSigner }) => (
        <div key={c.id} className="mt-3 rounded-lg border border-bordure px-4 py-3 text-[13px]">
          <div className="flex flex-wrap items-center gap-2">
            <span className={cn("font-display font-bold text-marine", c.annule && "text-attenue line-through")}>Bordereau {c.numero}</span>
            <span className="text-secondaire">{formatDate(c.dateCourrier)} · établi par {c.emisPar}</span>
            {c.modification && <Badge ton="orange">Modification</Badge>}
            {c.annule && <Badge ton="rouge">Annulé</Badge>}
          </div>
          {(!c.annule || c.signePar) && <SignatureDoc signePar={c.signePar} signeLe={c.signeLe} quoi="le bordereau" url={`/projets/${projetId}/bordereau-bct/${c.id}`} peutSigner={peutSigner} onSigne={onChange} />}
        </div>
      ))}
      {creation && <CreationBordereauBct projetId={projetId} preparation={donnees.preparation} dalleId={dalleId} modification={modification} onClose={() => setCreation(false)} onFait={() => { setCreation(false); onChange(); }} />}
    </section>
  );
}

function LigneEnvoi({ e, pdf }: { e: Envoi; pdf: boolean }) {
  return (
    <li className={cn("rounded-lg border border-bordure px-4 py-3 text-[13px]", e.annuleLe && "bg-fond")}>
      <div className="flex flex-wrap items-center gap-2">
        <span className={cn("font-display font-bold", e.annuleLe && "text-attenue line-through")}>Envoi n° {e.numero}</span>
        <Badge>Plans {e.version}</Badge>
        {e.annuleLe ? <Badge>Annulé</Badge> : e.reponse === "valide" ? <Badge ton="vert">Validé</Badge> : e.reponse ? <Badge ton="rouge">Non validé</Badge> : <Badge ton="violet">En attente de réponse</Badge>}
        {e.repris && <Badge>{e.reponse ? "Repris, sans rapport" : "Repris, sans bordereau"}</Badge>}
      </div>
      <p className="mt-1 text-secondaire">Envoyé le {formatDate(e.envoyeLe)}, déclaré par {e.declarePar}{e.repris ? "" : ` le ${formatDateHeure(e.declareLe)}`}.</p>
      {e.reponse && <p className="mt-0.5 text-secondaire">Réponse{e.reponseLe ? ` du ${formatDate(e.reponseLe)}` : ""}{e.reponsePar ? `, enregistrée par ${e.reponsePar}` : ""}{e.reponseSaisieLe ? ` le ${formatDateHeure(e.reponseSaisieLe)}` : ""}.</p>}
      {e.motif && <p className={cn("mt-1 whitespace-pre-line break-words", e.reponse === "non_valide" && "font-semibold text-rouge-texte")}>{e.reponse === "non_valide" ? "Motif" : "Observation"} : {e.motif}</p>}
      {e.annuleLe && <p className="mt-0.5 text-secondaire">Annulé par {e.annulePar} le {formatDateHeure(e.annuleLe)}. {e.annuleMotif}</p>}
      {((pdf && e.bordereau?.signe) || e.rapportId) && (
        <div className="mt-2 flex flex-wrap gap-2">
          {pdf && e.bordereau?.signe && <Button asChild size="sm" variant="outline"><a href={`/api/projets/${e.bordereau.projetId}/bordereau-bct/${e.bordereau.id}/pdf`} target="_blank" rel="noreferrer"><FileDown size={14} />Bordereau {e.bordereau.numero}</a></Button>}
          {e.rapportId && <Button asChild size="sm" variant="outline"><a href={`/api/fichiers/${e.rapportId}/contenu`} download aria-label={`Télécharger le rapport de l'envoi n° ${e.numero}`}><Download size={14} />Rapport</a></Button>}
        </div>
      )}
    </li>
  );
}

function DeclarerEnvoi({ projetId, bordereau: b, onClose, onFait }: { projetId: string; bordereau: Bordereau; onClose: () => void; onFait: () => void }) {
  const [date, setDate] = useState(iso());
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const declarer = async () => {
    setEnvoi(true); setErreur("");
    try { await api(`/projets/${projetId}/envois-bct`, { method: "POST", body: JSON.stringify({ bordereauId: b.courrier.id, date: date || null }) }); onFait(); }
    catch (e) { setErreur(message(e)); setEnvoi(false); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title={`Bordereau ${b.courrier.numero} envoyé au bureau de contrôle`}
      description={`${b.dalles.length > 1 ? `Un envoi est déclaré pour chacune des ${b.dalles.length} dalles du bordereau. ` : ""}Le dossier de plans est terminé et l'étape « Plans d'exécution » est faite, si ce n'est pas déjà le cas. Les plans ne changent plus jusqu'à la réponse.`}
      footer={<><Button variant="outline" onClick={onClose}>Fermer</Button><Button disabled={envoi || !date} onClick={declarer}>Déclarer l&apos;envoi</Button></>}>
      <Field label="Date d'envoi" required><Input type="date" min={b.courrier.dateCourrier} max={iso()} value={date} onChange={(e) => setDate(e.target.value)} /></Field>
      <Erreur>{erreur}</Erreur>
    </Modal>
  );
}

type Resultat = { envoiId: string; reference: string; emplacement?: string; inclus: boolean; valide: boolean | null; motif: string };

function SaisirReponse({ projetId, reference, emplacement, attente, onClose, onFait }: { projetId: string; reference: string; emplacement?: string; attente: Attente; onClose: () => void; onFait: () => void }) {
  const [fichier, setFichier] = useState<File | null>(null);
  // Rapport déjà déposé quand l'enregistrement a été refusé ensuite : il ne repart pas.
  const [depose, setDepose] = useState<{ fichier: File; id: string } | null>(null);
  const [date, setDate] = useState(iso());
  const [resultats, setResultats] = useState<Resultat[]>([{ envoiId: attente.envoiId, reference, emplacement, inclus: true, valide: null, motif: "" },
    ...attente.autres.map((a) => ({ envoiId: a.envoiId, reference: a.reference, emplacement: a.emplacement, inclus: false, valide: null, motif: "" }))]);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState("");
  const maj = (i: number, x: Partial<Resultat>) => setResultats((l) => l.map((r, j) => (j === i ? { ...r, ...x } : r)));
  const retenus = resultats.filter((r) => r.inclus);
  const pret = !!fichier && !!date && retenus.every((r) => r.valide !== null && (r.valide || r.motif.trim()));

  const enregistrer = async () => {
    setErreur(""); setEnvoi("Envoi du rapport...");
    try {
      let id = depose?.fichier === fichier ? depose?.id : undefined;
      if (!id) {
        id = (await envoyerFichier<{ id: string }>("rapport_bct", attente.envoiId, undefined, fichier!, undefined, (p) => setEnvoi(`Envoi du rapport, ${p} %`))).id;
        setDepose({ fichier: fichier!, id });
      }
      setEnvoi("Enregistrement...");
      await api(`/projets/${projetId}/envois-bct/reponse`, { method: "POST", body: JSON.stringify({ rapportId: id, date, resultats: retenus.map((r) => ({ envoiId: r.envoiId, valide: r.valide, motif: r.motif.trim() || null })) }) });
      onFait();
    } catch (e) { setErreur(message(e)); setEnvoi(""); }
  };

  return (
    <Modal large open onOpenChange={(o) => !o && !envoi && onClose()} title="Réponse du bureau de contrôle" description={`Envoi n° ${attente.numero}, parti le ${formatDate(attente.envoyeLe)}. Une réponse enregistrée ne se modifie plus.`}
      footer={<><Button variant="outline" disabled={!!envoi} onClick={onClose}>Fermer</Button><Button disabled={!!envoi || !pret} onClick={enregistrer}>{envoi || "Enregistrer la réponse"}</Button></>}>
      <div className="grid gap-3 sm:grid-cols-2">
        <Field label="Rapport du bureau de contrôle (PDF ou image)" required><Input type="file" accept="application/pdf,image/*" className="h-auto py-2" onChange={(e) => setFichier(e.target.files?.[0] ?? null)} /></Field>
        <Field label="Date de la réponse" required><Input type="date" min={attente.envoyeLe} max={iso()} value={date} onChange={(e) => setDate(e.target.value)} /></Field>
      </div>
      {resultats.length > 1 && <p className="mt-4 text-[13px] text-secondaire">Les autres dalles du même bordereau attendent aussi leur réponse : cochez celles que ce rapport concerne, puis donnez le résultat de chacune.</p>}
      <ul className="mt-3 space-y-3">
        {resultats.map((r, i) => (
          <li key={r.envoiId} className="rounded-lg border border-bordure p-3">
            <div className="flex flex-wrap items-center gap-3">
              {i === 0 ? <NomDalle className="max-w-[60%] max-sm:max-w-full" reference={r.reference} emplacement={r.emplacement} /> : (
                <label className="flex max-w-[60%] cursor-pointer items-center gap-2 max-sm:max-w-full"><input type="checkbox" className="h-4 w-4 accent-marine" checked={r.inclus} onChange={(e) => maj(i, { inclus: e.target.checked })} /><NomDalle reference={r.reference} emplacement={r.emplacement} /></label>
              )}
              {r.inclus && (
                <span role="group" aria-label={`Résultat pour ${citerDalle(r)}`} className="ml-auto flex overflow-hidden rounded-full border border-bordure-forte text-[13px] font-semibold max-sm:ml-0 max-sm:w-full">
                  <button type="button" aria-pressed={r.valide === true} onClick={() => maj(i, { valide: true })} className={cn("min-h-9 flex-1 cursor-pointer px-4 max-sm:min-h-11", r.valide === true ? "bg-vert-fond text-vert-texte" : "bg-white text-secondaire")}>Validé</button>
                  <button type="button" aria-pressed={r.valide === false} onClick={() => maj(i, { valide: false })} className={cn("min-h-9 flex-1 cursor-pointer whitespace-nowrap border-l border-bordure-forte px-4 max-sm:min-h-11", r.valide === false ? "bg-rouge-fond text-rouge-texte" : "bg-white text-secondaire")}>Non validé</button>
                </span>
              )}
            </div>
            {r.inclus && r.valide !== null && (
              <Field label={r.valide ? "Observation (facultative)" : "Motif du refus"} required={!r.valide} className="mt-3">
                <textarea rows={2} maxLength={1000} className={ZONE} value={r.motif} onChange={(e) => maj(i, { motif: e.target.value })} />
              </Field>
            )}
          </li>
        ))}
      </ul>
      <p className="mt-3 text-[12px] text-secondaire">Validé : l&apos;étape « Validation BCT » est faite et les plans sont figés. Non validé : les dessinateurs de la dalle et l&apos;ingénieur d&apos;exécution sont prévenus.</p>
      <Erreur>{erreur}</Erreur>
    </Modal>
  );
}

function AnnulerEnvoi({ projetId, attente, onClose, onFait }: { projetId: string; attente: Attente; onClose: () => void; onFait: () => void }) {
  const [motif, setMotif] = useState("");
  const [erreur, setErreur] = useState("");
  const annuler = async () => {
    setErreur("");
    try { await api(`/projets/${projetId}/envois-bct/${attente.envoiId}/annuler`, { method: "POST", body: JSON.stringify({ motif }) }); onFait(); }
    catch (e) { setErreur(message(e)); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title={`Annuler l'envoi n° ${attente.numero}`} description="Pour un envoi déclaré par erreur. Il reste dans l'historique, et le bordereau peut resservir."
      footer={<><Button variant="outline" onClick={onClose}>Fermer</Button><Button variant="danger" disabled={!motif.trim()} onClick={annuler}>Annuler l&apos;envoi</Button></>}>
      <Field label="Motif" required><Input value={motif} maxLength={500} onChange={(e) => setMotif(e.target.value)} /></Field>
      <Erreur>{erreur}</Erreur>
    </Modal>
  );
}
