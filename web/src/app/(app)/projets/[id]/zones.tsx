"use client";

import { useCallback, useEffect, useState } from "react";
import { Check, FastForward, Plus, Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, filtrerDecimal, formatDate, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { Documents } from "@/components/documents";
import { LienPdf } from "@/components/lien-pdf";
import { Partie } from "@/components/ui/partie";
import { BordereauBct, type Bordereaux } from "./bureau-controle";
import { citerDalle, niveauDalle, NomDalle } from "@/components/dalle";

/** `onglet` : où se suit l'étape dans la fiche du projet (décidé le 2026-12-22), l'exécution avant la fabrication, la livraison ou la pose, le chantier ensuite. */
type Onglet = "execution" | "chantier";
type EtapeDef = { id: string; libelle: string; nature: string; onglet: Onglet; documentExige: string | null; fonctions: string[] };
type EtapeZone = {
  etapeZoneId: string; etapeId: string; fait: boolean; faitPar: string | null; faitLe: string | null; remarque: string | null;
  documents: number; courante: boolean; peutRealiser: boolean;
  // Forçage (2026-12-17) : l'étape en cours faite sans ses préalables, avec un motif.
  peutForcer?: boolean; forcee?: boolean; forceePar?: string | null; forceeLe?: string | null; motifForcage?: string | null;
};
type Fabrication = {
  besoins: { articleId: string; designation: string; unite: string; quantite: number; rattache: number }[];
  lots: { id: string; lotId: string; numeroLot: string; designation: string; unite: string; quantite: number; par: string; le: string }[];
  peutPrevoir: boolean; peutRattacher: boolean; peutRetirer: boolean;
};
export type Zone = { dalleId: string; reference: string; emplacement: string; lieu: string; detail: string | null; surface: number; faites: number; total: number; courante: string | null; etapes: EtapeZone[]; fabrication: Fabrication | null; datePrevue?: string | null };
export type Article = { id: string; code: string; designation: string; unite: string };
type Suivi = { activite: { code: string; libelle: string; prestation?: boolean }; etapes: EtapeDef[]; zones: Zone[]; peutDefaire: boolean; articles: Article[]; peutPlanifier?: boolean; peutEmettreBon?: boolean };
type LotDispo = { id: string; numeroLot: string; articleId: string; designation: string; unite: string; date: string; disponible: number };
type Niveau = { valeur: number; label: string; actif: boolean };

const message = (e: unknown, defaut = "L'opération a échoué.") => (e instanceof ApiError ? e.message : defaut);
const NATURE: Record<string, string> = {
  fabrication: "Faite d'elle-même quand les lots conformes rattachés couvrent les quantités prévues.",
  livraison: "Faite à l'émission du bon de la zone : bon de livraison (Logistique, Livraisons), ou bon d'intervention pour un service.",
  pose: "Close par le chef de chantier du projet (menu Chantier), après le dépôt du procès-verbal de fin de pose.",
};

const TEXTES = {
  zones: { titre: "Zones du projet", aide: "Niveaux, blocs ou parties du projet. Chacune avance dans les étapes de l'activité, dans l'onglet Exécution puis Chantier." },
  execution: { titre: "Exécution par zone", aide: "" },
  chantier: { titre: "Suivi du chantier", aide: "" },
};

/**
 * Zones d'un projet hors post-tension (lot 4 BECOMAR), dans trois onglets de la fiche (décidé le 2026-12-22) : `zones` les crée et les supprime,
 * `execution` et `chantier` suivent chacun leurs étapes de l'activité. Une prestation suit toutes ses étapes dans l'exécution.
 */
export function ZonesActivite({ projetId, vue, ecriture, lectureSeule, ouverte = null, onOuvrir, onChange }: {
  projetId: string; vue: "zones" | Onglet; ecriture: boolean; lectureSeule: boolean;
  /** Zone dont le suivi est ouvert, gardée par la fiche (lien direct). */
  ouverte?: string | null; onOuvrir?: (dalleId: string | null) => void; onChange?: () => void;
}) {
  const [suivi, setSuivi] = useState<Suivi | null>(null);
  const [niveaux, setNiveaux] = useState<Niveau[]>([]);
  const [erreur, setErreur] = useState("");
  const setOuverte = (d: string | null) => onOuvrir?.(d);
  const [bordereaux, setBordereaux] = useState<Bordereaux | null>(null);
  const [ajout, setAjout] = useState(false);
  const [bon, setBon] = useState(false);
  const charger = useCallback(() => {
    api<Suivi>(`/projets/${projetId}/suivi-activite`).then((r) => { setSuivi(r); setErreur(""); }).catch((e) => setErreur(message(e, "Chargement impossible.")));
    api<{ niveaux: Niveau[] }>(`/projets/${projetId}/dalles`).then((r) => setNiveaux(r.niveaux)).catch(() => undefined);
    // Refusé aux fonctions qui n'établissent ni ne lisent les courriers : la partie ne s'affiche pas.
    if (vue === "execution") api<Bordereaux>(`/projets/${projetId}/bordereau-bct`).then(setBordereaux).catch(() => setBordereaux(null));
  }, [projetId, vue]);
  useEffect(() => { charger(); }, [charger]);
  // Après une action d'ici : cette liste, et l'en-tête de la fiche.
  const maj = () => { charger(); onChange?.(); };
  const supprimer = async (z: Zone) => {
    setErreur("");
    try { await api(`/projets/${projetId}/dalles/${z.dalleId}`, { method: "DELETE" }); maj(); } catch (e) { setErreur(message(e)); }
  };
  if (!suivi) return erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div> : null;
  const zone = suivi.zones.find((z) => z.dalleId === ouverte) ?? null;
  const total = suivi.zones.reduce((s, z) => s + z.surface, 0);
  // Étapes de l'onglet : toutes dans la liste des zones.
  const defs = vue === "zones" ? suivi.etapes : suivi.etapes.filter((e) => e.onglet === vue);
  const siennes = (z: Zone) => z.etapes.filter((e) => defs.some((x) => x.id === e.etapeId));
  return (
    <Partie code={vue === "zones" ? "dalles/zones" : `${vue}/zones`} titre={TEXTES[vue].titre} nb={suivi.zones.length} corps="border-t border-bordure"
      aide={TEXTES[vue].aide || `${suivi.activite.libelle} : ${defs.map((e) => e.libelle).join(", ")}.`}
      badges={vue === "execution" && suivi.activite.prestation && aFacturer(suivi).length > 0 && <Badge ton="orange">{aFacturer(suivi).length} à livrer par un bon</Badge>}
      actions={((vue === "execution" && suivi.activite.prestation && suivi.peutEmettreBon && !lectureSeule && aFacturer(suivi).length > 0) || ecriture) && <>
        {vue === "execution" && suivi.activite.prestation && suivi.peutEmettreBon && !lectureSeule && aFacturer(suivi).length > 0 && (
          <Button onClick={() => setBon(true)}>Émettre un bon d&apos;intervention</Button>
        )}
        {ecriture && <Button variant="outline" onClick={() => setAjout(true)}><Plus size={15} />Ajouter une zone</Button>}
      </>}>
      {erreur && <div role="alert" className="mx-5 mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {suivi.zones.length === 0 ? (
        <p className="px-5 py-10 text-center text-secondaire">Aucune zone. {vue === "zones" ? "Ajoutez les zones ou niveaux du projet" : "Les zones ou niveaux du projet s'ajoutent dans l'onglet Zones"} : chacune avancera dans les étapes de l&apos;activité.</p>
      ) : (
        <ul className="divide-y divide-bordure">
          {suivi.zones.map((z) => (
            <li key={z.dalleId} className="flex flex-wrap items-center gap-4 px-5 py-3">
              <button type="button" disabled={vue === "zones"} onClick={() => setOuverte(z.dalleId)} className="min-w-0 flex-1 cursor-pointer text-left disabled:cursor-default">
                <NomDalle reference={z.reference} emplacement={z.lieu} suite={[z.detail, `${z.surface.toLocaleString("fr-FR")} m²`, suivi.activite.prestation ? (z.datePrevue ? `intervention prévue le ${formatDate(z.datePrevue)}` : "date d'intervention à prévoir") : ""].filter(Boolean).join(" · ")} />
              </button>
              <button type="button" disabled={vue === "zones"} onClick={() => setOuverte(z.dalleId)} className="w-64 cursor-pointer text-left disabled:cursor-default max-md:w-full" aria-label={`Suivi de la zone ${citerDalle({ reference: z.reference, emplacement: z.lieu })}`}>
                <span className="flex items-center gap-0.5">
                  {siennes(z).map((e) => <span key={e.etapeId} className={cn("h-2 flex-1 rounded-sm", e.fait ? "bg-[#1e9e58]" : e.courante && z.faites > 0 ? "bg-marine" : "bg-bordure")} />)}
                  <span className="ml-1.5 font-display text-[12px] font-bold text-secondaire">{siennes(z).filter((e) => e.fait).length}/{defs.length}</span>
                </span>
                <span className={cn("mt-1 block text-[13px] font-semibold", z.courante ? "" : "text-vert-texte")}>{z.courante ?? "Toutes les étapes sont faites"}</span>
              </button>
              <span className="flex gap-1">
                {vue !== "zones" && <Button variant="outline" size="sm" className="max-md:h-11" onClick={() => setOuverte(z.dalleId)}>Suivi</Button>}
                {ecriture && z.faites === 0 && <Button variant="ghost" size="icon" aria-label={`Supprimer la zone ${citerDalle({ reference: z.reference, emplacement: z.lieu })}`} onClick={() => supprimer(z)}><Trash2 size={15} /></Button>}
              </span>
            </li>
          ))}
          <li className="px-5 py-2.5 text-[13px] text-secondaire">
            {suivi.zones.length} zone{suivi.zones.length > 1 ? "s" : ""} · {total.toLocaleString("fr-FR")} m² · {suivi.zones.filter((z) => !z.courante).length} terminée(s)
          </li>
        </ul>
      )}
      {zone && vue !== "zones" && <SuiviZone projetId={projetId} suivi={suivi} zone={zone} onglet={vue} bordereaux={bordereaux} lectureSeule={lectureSeule} onFermer={() => setOuverte(null)} onChange={maj} />}
      {bon && <BonIntervention projetId={projetId} zones={aFacturer(suivi)} onFermer={() => setBon(false)} onFait={() => { setBon(false); maj(); }} />}
      {ajout && <NouvelleZone projetId={projetId} niveaux={niveaux.filter((n) => n.actif)} onFermer={() => setAjout(false)} onFait={() => { setAjout(false); maj(); }} />}
    </Partie>
  );
}

function NouvelleZone({ projetId, niveaux, onFermer, onFait }: { projetId: string; niveaux: Niveau[]; onFermer: () => void; onFait: () => void }) {
  const [f, setF] = useState({ niveau: String(niveaux[0]?.valeur ?? 0), surface: "", bloc: "", immeuble: "", detail: "" });
  const [erreur, setErreur] = useState("");
  const maj = (p: Partial<typeof f>) => setF((x) => ({ ...x, ...p }));
  const valider = async () => {
    setErreur("");
    try {
      await api(`/projets/${projetId}/dalles`, { method: "POST", body: JSON.stringify({ niveau: Number(f.niveau), surface: lireNombre(f.surface), bloc: f.bloc, immeuble: f.immeuble, detail: f.detail }) });
      onFait();
    } catch (e) { setErreur(e instanceof ApiError && e.errors ? Object.values(e.errors).flat().join(" ") : message(e)); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onFermer()} title="Ajouter une zone" description="Une zone (niveau, bloc) avance dans les étapes de l'activité du projet."
      footer={<><Button variant="outline" onClick={onFermer}>Annuler</Button><Button disabled={!f.surface} onClick={valider}>Ajouter la zone</Button></>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Niveau" required><Select value={f.niveau} onChange={(e) => maj({ niveau: e.target.value })}>{niveaux.map((n) => <option key={n.valeur} value={n.valeur}>{n.label}</option>)}</Select></Field>
        <Field label="Surface (m²)" required><Input inputMode="decimal" value={f.surface} onChange={(e) => maj({ surface: filtrerDecimal(e.target.value) })} /></Field>
        <Field label="Bloc"><Input value={f.bloc} onChange={(e) => maj({ bloc: e.target.value })} /></Field>
        <Field label="Immeuble"><Input value={f.immeuble} onChange={(e) => maj({ immeuble: e.target.value })} /></Field>
        <Field label="Détail" className="sm:col-span-2"><Input value={f.detail} onChange={(e) => maj({ detail: e.target.value })} /></Field>
      </div>
    </Modal>
  );
}

/** Suivi d'une zone : ses étapes dans l'ordre, le document exigé de chacune, et les boutons pour la faire ou la défaire. */
function SuiviZone({ projetId, suivi, zone, onglet, bordereaux, lectureSeule, onFermer, onChange }: {
  projetId: string; suivi: Suivi; zone: Zone; onglet: Onglet; bordereaux: Bordereaux | null; lectureSeule: boolean; onFermer: () => void; onChange: () => void;
}) {
  const [erreur, setErreur] = useState("");
  const [remarque, setRemarque] = useState("");
  const [defaire, setDefaire] = useState<{ ez: EtapeZone; libelle: string } | null>(null);
  const [forcer, setForcer] = useState<{ ez: EtapeZone; libelle: string } | null>(null);
  // Les étapes de l'autre onglet restent dans l'ordre : on dit où elles en sont.
  const autres = suivi.etapes.filter((e) => e.onglet !== onglet);
  const enCours = suivi.etapes.find((e) => zone.etapes.find((x) => x.etapeId === e.id)?.courante);
  const derniere = [...zone.etapes].reverse().find((e) => e.fait);
  const faire = async (ez: EtapeZone) => {
    setErreur("");
    try { await api(`/projets/${projetId}/suivi-activite/${ez.etapeZoneId}/faire`, { method: "POST", body: JSON.stringify({ remarque }) }); setRemarque(""); onChange(); }
    catch (e) { setErreur(message(e)); }
  };
  return (
    <Sheet open onOpenChange={(o) => !o && onFermer()} large title={`Zone · ${niveauDalle({ reference: zone.reference, emplacement: zone.lieu })}`}
      description={`${suivi.activite.libelle} · ${[zone.reference, zone.detail, `${zone.surface.toLocaleString("fr-FR")} m²`].filter(Boolean).join(" · ")} · ${zone.faites}/${zone.total} étapes`}
      footer={<Button variant="outline" onClick={onFermer}>Fermer</Button>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {suivi.activite.prestation && <DatePrevue projetId={projetId} zone={zone} modifiable={!!suivi.peutPlanifier && !lectureSeule} onErreur={setErreur} onChange={onChange} />}
      {autres.length > 0 && enCours && enCours.onglet !== onglet && (
        <p className="mb-4 rounded-lg bg-fond px-4 py-3 text-[13px] text-secondaire">Étape en cours : « {enCours.libelle} », dans l&apos;onglet {onglet === "execution" ? "Chantier" : "Exécution"}.</p>
      )}
      <ol className="space-y-3">
        {suivi.etapes.map((def, i) => {
          if (def.onglet !== onglet) return null;
          const ez = zone.etapes.find((x) => x.etapeId === def.id)!;
          return (
            <li key={def.id} className={cn("rounded-lg border p-4", ez.courante ? "border-marine" : "border-bordure", !ez.fait && !ez.courante && "opacity-70")}>
              <div className="flex flex-wrap items-start gap-3">
                <span className={cn("flex h-7 w-7 shrink-0 items-center justify-center rounded-full font-display text-[13px] font-bold",
                  ez.fait ? "bg-[#1e9e58] text-white" : ez.courante ? "bg-marine text-white" : "bg-fond text-secondaire")}>
                  {ez.fait ? <Check size={15} /> : i + 1}
                </span>
                <div className="min-w-0 flex-1">
                  <div className="font-semibold">{def.libelle}</div>
                  <div className="text-[13px] text-secondaire">
                    {ez.fait ? `Faite le ${formatDate(ez.faitLe!)} par ${ez.faitPar}${ez.remarque ? ` · ${ez.remarque}` : ""}`
                      : suivi.activite.prestation ? "Réalisée par l'ingénieur en charge du projet, ou le chef de projet"
                      : `Réalisée par : ${def.fonctions.length ? def.fonctions.join(", ") : "chef de projet"}${def.fonctions.length ? ", ou le chef de projet" : ""}`}
                  </div>
                  {!ez.fait && NATURE[def.nature] && <div className="mt-1 text-[13px] text-attenue">{NATURE[def.nature]}</div>}
                </div>
                {ez.forcee && <Badge ton="orange">Forcée</Badge>}
                {ez.fait ? <Badge ton="vert">Faite</Badge> : ez.courante ? <Badge ton="violet">À faire</Badge> : null}
              </div>
              {def.documentExige && (
                <div className="mt-3 pl-10">
                  <Documents contexte="etape_zone" cibleId={ez.etapeZoneId} titre={`Document exigé : ${def.documentExige}`} compact
                    lectureSeule={lectureSeule || ez.fait} onChange={onChange} aide={ez.fait ? undefined : "À déposer avant de marquer l'étape faite."} />
                </div>
              )}
              {def.nature === "fabrication" && zone.fabrication && (
                <EditeurFabrication projetId={projetId} zone={zone} articles={suivi.articles} lectureSeule={lectureSeule} onErreur={setErreur} onChange={onChange} />
              )}
              {ez.courante && ez.peutRealiser && (def.nature === "simple" || def.nature === "pose") && (
                <div className="mt-3 flex flex-wrap gap-2 pl-10">
                  <Input className="max-w-sm" placeholder="Remarque (facultative)" value={remarque} onChange={(e) => setRemarque(e.target.value)} aria-label="Remarque" />
                  <Button disabled={!!def.documentExige && ez.documents === 0} onClick={() => faire(ez)}>Marquer « {def.libelle} » faite</Button>
                </div>
              )}
              {ez.courante && !ez.fait && ez.peutForcer && !lectureSeule && (
                <div className="mt-2 pl-10">
                  <Button variant="ghost" size="sm" className="text-orange-texte" onClick={() => setForcer({ ez, libelle: def.libelle })}><FastForward size={14} />Forcer cette étape</Button>
                </div>
              )}
              {ez.fait && suivi.peutDefaire && derniere?.etapeId === def.id && (def.nature === "simple" || def.nature === "pose" || ez.forcee) && (
                <div className="mt-2 pl-10">
                  <Button variant="ghost" size="sm" className="text-rouge-texte" onClick={() => setDefaire({ ez, libelle: def.libelle })}>Défaire cette étape</Button>
                </div>
              )}
            </li>
          );
        })}
      </ol>
      {onglet === "execution" && !suivi.activite.prestation && bordereaux && (
        <div className="mt-7"><BordereauBct projetId={projetId} dalleId={zone.dalleId} donnees={bordereaux} modification={false} onChange={onChange} /></div>
      )}
      {defaire && <Defaire projetId={projetId} ez={defaire.ez} libelle={defaire.libelle} onFermer={() => setDefaire(null)} onFait={() => { setDefaire(null); onChange(); }} />}
      {forcer && <Defaire forcer projetId={projetId} ez={forcer.ez} libelle={forcer.libelle} onFermer={() => setForcer(null)} onFait={() => { setForcer(null); onChange(); }} />}
    </Sheet>
  );
}

/** Défaire la dernière étape faite, ou forcer l'étape en cours (2026-12-17) : motif obligatoire, noté dans la messagerie du projet. */
function Defaire({ projetId, ez, libelle, forcer, onFermer, onFait }: { projetId: string; ez: EtapeZone; libelle: string; forcer?: boolean; onFermer: () => void; onFait: () => void }) {
  const [motif, setMotif] = useState("");
  const [erreur, setErreur] = useState("");
  const valider = async () => {
    try { await api(`/projets/${projetId}/suivi-activite/${ez.etapeZoneId}/${forcer ? "forcer" : "defaire"}`, { method: "POST", body: JSON.stringify({ motif }) }); onFait(); }
    catch (e) { setErreur(message(e)); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onFermer()} title={forcer ? `Forcer « ${libelle} »` : `Défaire « ${libelle} »`}
      description={forcer ? "L'étape est marquée faite sans ses préalables (document, lots, bon). Le motif est tracé sur l'étape et dans la messagerie du projet." : "L'étape redevient à faire. Le motif est noté dans la messagerie du projet."}
      footer={<><Button variant="outline" onClick={onFermer}>Retour</Button><Button variant={forcer ? "default" : "danger"} disabled={!motif.trim()} onClick={valider}>{forcer ? "Forcer l'étape" : "Défaire l'étape"}</Button></>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <Field label="Motif" required><Input value={motif} onChange={(e) => setMotif(e.target.value)} autoFocus /></Field>
    </Modal>
  );
}

const nb = (n: number) => n.toLocaleString("fr-FR", { maximumFractionDigits: 4 });

/**
 * Fabrication d'une zone : quantité prévue de chaque article de l'activité, puis lots conformes rattachés avec la quantité prise sur chacun.
 * L'étape se fait d'elle-même quand tout est couvert ; retirer un lot la défait.
 */
export function EditeurFabrication({ projetId, zone, articles, lectureSeule, onErreur, onChange }: {
  projetId: string; zone: Zone; articles: Article[]; lectureSeule: boolean; onErreur: (m: string) => void; onChange: () => void;
}) {
  const f = zone.fabrication!;
  const [prevus, setPrevus] = useState<Record<string, string>>({});
  const [dispos, setDispos] = useState<LotDispo[]>([]);
  const [choix, setChoix] = useState({ lotId: "", quantite: "" });
  const [occupe, setOccupe] = useState(false);
  const base = `/projets/${projetId}/suivi-activite/zones/${zone.dalleId}`;
  const peutRattacher = f.peutRattacher && !lectureSeule;
  useEffect(() => {
    if (!peutRattacher) return;
    api<LotDispo[]>(`/projets/${projetId}/suivi-activite/lots-disponibles`).then(setDispos).catch(() => setDispos([]));
  }, [projetId, peutRattacher, f.lots.length]);
  const appel = async (url: string, init: RequestInit) => {
    onErreur(""); setOccupe(true);
    try { await api(url, init); onChange(); return true; } catch (e) { onErreur(message(e)); return false; } finally { setOccupe(false); }
  };
  const prevoir = (a: Article) => appel(`${base}/besoins`, { method: "PUT", body: JSON.stringify({ articleId: a.id, quantite: lireNombre(prevus[a.id] ?? "") }) })
    .then((ok) => ok && setPrevus((p) => { const x = { ...p }; delete x[a.id]; return x; }));
  const rattacher = () => appel(`${base}/lots`, { method: "POST", body: JSON.stringify({ lotId: choix.lotId, quantite: lireNombre(choix.quantite) }) })
    .then((ok) => ok && setChoix({ lotId: "", quantite: "" }));
  // Lots proposés : ceux des articles prévus pour la zone et pas encore couverts.
  const ouverts = new Set(f.besoins.filter((b) => b.rattache < b.quantite).map((b) => b.articleId));
  const proposes = dispos.filter((l) => ouverts.has(l.articleId));
  const lot = proposes.find((l) => l.id === choix.lotId);
  if (articles.length === 0 && f.besoins.length === 0)
    return <p className="mt-3 pl-10 text-[13px] text-attenue">Aucun article produit n&apos;est lié à cette activité : Paramétrage, « Activités et étapes ».</p>;
  const lignes = [...f.besoins.map((b) => ({ id: b.articleId, designation: b.designation, unite: b.unite, besoin: b })),
    ...articles.filter((a) => !f.besoins.some((b) => b.articleId === a.id)).map((a) => ({ id: a.id, designation: a.designation, unite: a.unite, besoin: null }))];
  return (
    <div className="mt-3 space-y-3 pl-10">
      <div className="flex justify-end"><LienPdf chemin={`${base}/pdf`}>Ordre de fabrication</LienPdf></div>
      <table className="w-full text-[13px]">
        <thead className="text-[11px] text-secondaire">
          <tr><th className="py-1 text-left font-semibold">Article</th><th className="py-1 text-right font-semibold">Prévu</th><th className="py-1 text-right font-semibold">Rattaché</th><th className="py-1 text-right font-semibold">Reste</th></tr>
        </thead>
        <tbody>
          {lignes.map((l) => {
            const a = articles.find((x) => x.id === l.id);
            const saisie = prevus[l.id];
            return (
              <tr key={l.id} className="border-t border-bordure">
                <td className="py-1.5">{l.designation}</td>
                <td className="py-1.5 text-right">
                  {f.peutPrevoir && !lectureSeule && a ? (
                    <span className="inline-flex items-center gap-1.5">
                      <Input className="h-8 w-24 text-right" inputMode="decimal" aria-label={`Quantité prévue, ${l.designation}`} placeholder="0"
                        value={saisie ?? (l.besoin ? String(l.besoin.quantite).replace(".", ",") : "")} onChange={(e) => setPrevus((p) => ({ ...p, [l.id]: filtrerDecimal(e.target.value) }))} />
                      <span className="w-6 text-left text-secondaire">{l.unite}</span>
                      {saisie !== undefined && <Button size="sm" variant="outline" disabled={occupe} onClick={() => prevoir(a)}>Enregistrer</Button>}
                    </span>
                  ) : l.besoin ? `${nb(l.besoin.quantite)} ${l.unite}` : "Non prévu"}
                </td>
                <td className="py-1.5 text-right font-display">{l.besoin ? `${nb(l.besoin.rattache)} ${l.unite}` : ""}</td>
                <td className={cn("py-1.5 text-right font-display font-bold", l.besoin && l.besoin.rattache >= l.besoin.quantite ? "text-vert-texte" : "")}>
                  {l.besoin ? (l.besoin.rattache >= l.besoin.quantite ? "Couvert" : `${nb(l.besoin.quantite - l.besoin.rattache)} ${l.unite}`) : ""}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
      {f.lots.length > 0 && (
        <ul className="space-y-1">
          {f.lots.map((l) => (
            <li key={l.id} className="flex flex-wrap items-center gap-2 rounded-md bg-fond px-3 py-1.5 text-[13px]">
              <span className="font-display font-bold text-marine">{l.numeroLot}</span>
              <span className="mr-auto text-secondaire">{l.designation} · {nb(l.quantite)} {l.unite} · rattaché par {l.par} le {formatDate(l.le)}</span>
              {f.peutRetirer && !lectureSeule && (
                <Button variant="ghost" size="sm" className="text-rouge-texte" disabled={occupe} onClick={() => appel(`${base}/lots/${l.id}`, { method: "DELETE" })}>Retirer</Button>
              )}
            </li>
          ))}
        </ul>
      )}
      {peutRattacher && f.besoins.length > 0 && ouverts.size > 0 && (
        proposes.length === 0 ? <p className="text-[13px] text-attenue">Aucun lot conforme aux essais n&apos;est disponible pour les articles à couvrir.</p> : (
          <div className="flex flex-wrap items-end gap-2">
            <Field label="Lot conforme" className="min-w-64 flex-1">
              <Select value={choix.lotId} onChange={(e) => setChoix({ lotId: e.target.value, quantite: "" })}>
                <option value="">Choisir un lot...</option>
                {proposes.map((l) => <option key={l.id} value={l.id}>{l.numeroLot} · {l.designation} · {nb(l.disponible)} {l.unite} libres</option>)}
              </Select>
            </Field>
            <Field label={`Quantité${lot ? ` (${lot.unite})` : ""}`} className="w-32">
              <Input inputMode="decimal" value={choix.quantite} onChange={(e) => setChoix((c) => ({ ...c, quantite: filtrerDecimal(e.target.value) }))} />
            </Field>
            <Button disabled={occupe || !choix.lotId || lireNombre(choix.quantite) <= 0} onClick={rattacher}>Rattacher le lot</Button>
          </div>
        )
      )}
      {!f.peutRattacher && f.besoins.length > 0 && f.besoins.some((b) => b.rattache < b.quantite) && !lectureSeule && (
        <p className="text-[13px] text-attenue">Les lots se rattachent quand la fabrication devient l&apos;étape courante de la zone.</p>
      )}
    </div>
  );
}

/** Date d'intervention prévue d'une zone d'un projet de service (lot 5). */
function DatePrevue({ projetId, zone, modifiable, onErreur, onChange }: { projetId: string; zone: Zone; modifiable: boolean; onErreur: (m: string) => void; onChange: () => void }) {
  const [date, setDate] = useState(zone.datePrevue ?? "");
  const enregistrer = async (valeur: string) => {
    setDate(valeur); onErreur("");
    try { await api(`/projets/${projetId}/suivi-activite/zones/${zone.dalleId}/date`, { method: "PUT", body: JSON.stringify({ date: valeur || null }) }); onChange(); }
    catch (e) { onErreur(message(e)); }
  };
  return (
    <div className="mb-4 flex flex-wrap items-center gap-3">
      <Field label="Intervention prévue le" className="w-52">
        <Input type="date" auLacher disabled={!modifiable} value={date} onChange={(e) => enregistrer(e.target.value)} />
      </Field>
    </div>
  );
}

/** Zones dont l'étape courante est le bon d'intervention (étape de nature « livraison » d'un service). */
const aFacturer = (s: Suivi) => {
  const etape = s.etapes.find((e) => e.nature === "livraison");
  return etape ? s.zones.filter((z) => z.etapes.find((e) => e.etapeId === etape.id)?.courante) : [];
};

/** Bon d'intervention (lot 5) : remplace le bon de livraison pour les zones terminées d'un projet de service ; la facture se fait ensuite depuis ce bon. */
function BonIntervention({ projetId, zones, onFermer, onFait }: { projetId: string; zones: Zone[]; onFermer: () => void; onFait: () => void }) {
  const [choix, setChoix] = useState<string[]>(zones.map((z) => z.dalleId));
  const [date, setDate] = useState(new Date().toLocaleDateString("fr-CA"));
  const [erreur, setErreur] = useState("");
  const [occupe, setOccupe] = useState(false);
  const valider = async () => {
    setErreur(""); setOccupe(true);
    try { await api("/interventions/bons", { method: "POST", body: JSON.stringify({ projetId, dateLivraison: date, dalleIds: choix }) }); onFait(); }
    catch (e) { setErreur(message(e)); }
    finally { setOccupe(false); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onFermer()} title="Émettre un bon d'intervention"
      description="Il porte les zones terminées choisies. Il se signe ensuite dans Logistique, Livraisons, puis se facture comme un bon de livraison."
      footer={<><Button variant="outline" onClick={onFermer}>Annuler</Button><Button disabled={occupe || choix.length === 0 || !date} onClick={valider}>Émettre le bon</Button></>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <Field label="Date d'intervention" required className="mb-4 w-52"><Input type="date" value={date} onChange={(e) => setDate(e.target.value)} /></Field>
      <ul className="space-y-1">
        {zones.map((z) => (
          <li key={z.dalleId}>
            <label className="flex cursor-pointer items-center gap-2 rounded-md px-2 py-1.5 text-[14px] hover:bg-fond">
              <input type="checkbox" className="h-4 w-4 accent-marine" checked={choix.includes(z.dalleId)}
                onChange={(e) => setChoix((c) => (e.target.checked ? [...c, z.dalleId] : c.filter((x) => x !== z.dalleId)))} />
              <NomDalle enLigne reference={z.reference} emplacement={z.lieu} suite={z.detail} />
            </label>
          </li>
        ))}
      </ul>
    </Modal>
  );
}
