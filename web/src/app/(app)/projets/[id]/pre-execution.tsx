"use client";

import { Fragment, useCallback, useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { FileDown, Check, FileSpreadsheet, LockOpen, Plus, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, filtrerDecimal, formatDate, formatDH, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { AttenteFiche } from "@/components/ui/attente";
import { Documents } from "@/components/documents";
import { ImportDevis, type LigneImport } from "../../devis/[id]/import";
import { ImportPoutres } from "../../devis/[id]/import-poutres";
import { FichiersEtEcarts, signeEcart } from "./ecarts-pre-execution";
import { Partie } from "@/components/ui/partie";
import type { DalleSimple } from "./remarques-dalles";
import { NomDalle } from "@/components/dalle";
import { chiffrerPoutres } from "@/lib/calcul-devis";
import { corpsPoutre, PoutresDalle, TypesPoutres, typesDesPoutres, valeursPoutre, versPoutreForm, type PoutreForm } from "../../devis/[id]/poutres";
import type { Poutre } from "../../devis/types";

type Systeme = { torons: number; ancrages: number; gaine: number };
type Ligne = {
  id: string; dalleId: string; reference: string; emplacement: string; surface: number; ratioActif: number; ratioPassif: number;
  /** Surface saisie dans la pré-exécution (nouveaux plans), sinon null ; surfaceDalle : celle de la dalle du projet. */
  surfaceSaisie: number | null; surfaceDalle: number;
  prixM2: number; montantHT: number; systemes: Systeme[]; devis: { surface: number; ratioActif: number; ratioPassif: number; prixM2: number; montantHT: number; systemes: Systeme[]; poutres?: Poutre[] } | null; ecart: number;
  poutres?: Poutre[];
};
type DevisRef = { id: string; numero: string; version: number; totalHT: number; surfaceTotale?: number };
type Absente = { existe: false; peutDemarrer: boolean; devis: DevisRef | null };
type PreExec = {
  existe: true; id: string; etat: "en_cours" | "validee"; forfait: number; surfaceTotale: number; totalHT: number; ecartHT: number; ecartPct: number | null;
  creePar: string; creeLe: string; valideeLe: string | null; valideePar: string | null; peutModifier: boolean; peutValider: boolean; typesAncrage: number[];
  devis: DevisRef | null; lignes: Ligne[];
  /** Projet Poutre Post-Tension : les dalles se chiffrent par poutres, avec le coefficient du devis validé. */
  parPoutres?: boolean; coefficientPoutre?: number;
  /** Au moins un export ADAPT de pré-exécution est lu. */
  fichiersLus: boolean;
};
type LigneForm = { dalleId: string; s: string; ra: string; rp: string; sys: Record<number, { a: string; g: string }>; poutres: PoutreForm[] };

const fr = (n: number) => (n ? String(n).replace(".", ",") : "");
const ent = (n: number, d = 0) => n.toLocaleString("fr-FR", { minimumFractionDigits: d, maximumFractionDigits: d }).replace(/[  ]/g, " ");
const CELL = "h-8 w-full min-w-0 rounded-md border border-bordure-forte bg-white px-2 text-right font-display text-[13px] focus:border-marine focus:outline-none disabled:border-transparent disabled:bg-transparent";
// Saisie qui s'écarte de la valeur du devis validé.
const CELL_ECART = "border-orange-texte bg-orange-fond/40";
const signe = (n: number) => signeEcart(n, formatDH);
// Écart = devis moins pré-exécution : négatif (plus cher que le devis) en rouge, positif en vert.
const tonEcart = (n: number) => (n < -0.005 ? "text-rouge-texte" : n > 0.005 ? "text-vert-texte" : "text-secondaire");

function versForm(p: PreExec) {
  return {
    // Types d'ancrage de la pré-exécution et du devis : un type abandonné reste visible avec son écart.
    systemes: p.parPoutres ? typesDesPoutres(p.lignes.flatMap((l) => [...(l.poutres ?? []), ...(l.devis?.poutres ?? [])]))
      : [...new Set(p.lignes.flatMap((l) => [...l.systemes, ...(l.devis?.systemes ?? [])].map((s) => s.torons)))].sort((a, b) => a - b),
    lignes: p.lignes.map((l): LigneForm => ({
      dalleId: l.dalleId, s: fr(l.surface), ra: fr(l.ratioActif), rp: fr(l.ratioPassif),
      sys: Object.fromEntries(l.systemes.map((s) => [s.torons, { a: fr(s.ancrages), g: fr(s.gaine) }])),
      poutres: (l.poutres ?? []).map(versPoutreForm),
    })),
  };
}

/**
 * Pré-exécution du projet : le chiffrage du devis refait sur les plans d'étude, comparé au devis validé.
 * Sans impression, remise, modalités ni envoi. Les fichiers d'étude joints sont repris par les dessinateurs.
 */
export function PreExecutionProjet({ projetId, lectureSeule, onChange, dalles, fichiersOuverts, onFermer, sansPanneau }: {
  projetId: string; lectureSeule?: boolean; onChange?: () => void;
  /** Toutes les dalles du projet, et celle dont les fichiers s'ouvrent d'office. */
  dalles: DalleSimple[] | null; fichiersOuverts?: string | null; onFermer?: () => void;
  /** Fichiers par dalle, montrés quand le panneau « Fichiers et écarts » ne peut pas s'afficher. */
  sansPanneau?: React.ReactNode;
}) {
  const [p, setP] = useState<PreExec | Absente | null>(null);
  const [f, setF] = useState<{ systemes: number[]; lignes: LigneForm[] } | null>(null);
  const [modifie, setModifie] = useState(false);
  const [envoi, setEnvoi] = useState(false);
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);
  const [nouveauSys, setNouveauSys] = useState("");
  const [importOuvert, setImportOuvert] = useState(false);
  const [fichiersEtude, setFichiersEtude] = useState<number>();
  // On arrive toujours sur les fichiers et les écarts ; le chiffrage détaillé est la seconde étape.
  const [etape, setEtape] = useState<"fichiers" | "chiffrage">("fichiers");
  // Relit la comparaison avec le devis après chaque enregistrement.
  const [version, setVersion] = useState(0);
  const base = `/devis/projet/${projetId}/pre-execution`;

  const recevoir = useCallback((r: PreExec | Absente) => { setP(r); if (r.existe) setF(versForm(r)); setModifie(false); setVersion((v) => v + 1); }, []);
  useEffect(() => {
    api<PreExec | Absente>(base).then(recevoir).catch(() => setMessage({ ok: false, texte: "Chargement de la pré-exécution impossible." }));
  }, [base, recevoir]);

  // Un lien vers les fichiers d'une dalle les ouvre à l'étape 1.
  useEffect(() => { if (fichiersOuverts) setEtape("fichiers"); }, [fichiersOuverts]);

  async function action(methode: "POST" | "PUT", chemin = "", corps?: object, ok?: string) {
    setEnvoi(true); setMessage(null);
    try {
      recevoir(await api<PreExec>(`${base}${chemin}`, { method: methode, body: JSON.stringify(corps ?? {}) }));
      if (ok) setMessage({ ok: true, texte: ok });
      onChange?.();
    } catch (e) {
      setMessage({ ok: false, texte: e instanceof ApiError ? e.message : "Action impossible." });
    } finally { setEnvoi(false); }
  }

  // Calcul en direct, identique à celui du serveur, avec le forfait figé du devis validé.
  const calcul = useMemo(() => {
    if (!p?.existe || !f) return null;
    const totalDevis = p.devis?.totalHT ?? 0;
    const comparer = (total: number) => ({ ecart: totalDevis - total, pct: totalDevis > 0 ? ((totalDevis - total) / totalDevis) * 100 : null });
    if (p.parPoutres) {
      const c = chiffrerPoutres(f.lignes.map((l) => ({ poutres: l.poutres.map((x) => valeursPoutre(x, f.systemes)), remise: 0 })), p.coefficientPoutre ?? 2.5, true);
      const rows = c.rows.map((r, i) => ({ prix: 0, montant: r.montantNet, ecart: (p.lignes[i].devis?.montantHT ?? 0) - r.montantNet }));
      return { rows, total: c.netHT, surface: 0, ratioActif: 0, ...comparer(c.netHT) };
    }
    let total = 0, surface = 0, actif = 0;
    const rows = p.lignes.map((l, i) => {
      const x = f.lignes[i];
      const ra = lireNombre(x.ra);
      // Surface saisie (nouveaux plans) ; vide ou 0 : celle de la dalle du projet.
      const surf = lireNombre(x.s) > 0 ? lireNombre(x.s) : l.surfaceDalle;
      let sa = 0;
      for (const t of f.systemes) sa += lireNombre(x.sys[t]?.a ?? "") * 100 * t + lireNombre(x.sys[t]?.g ?? "") * 3 * t;
      const prix = surf > 0 ? Math.floor(sa / surf + ra * 12 * 1.05 + p.forfait) + 1 : 0;
      const montant = Math.round(prix * surf * 100) / 100;
      total += montant; surface += surf; actif += ra * surf;
      // Écart = devis moins pré-exécution : positif quand le devis dépasse la pré-exécution.
      return { prix, montant, ecart: (l.devis?.montantHT ?? 0) - montant };
    });
    return { rows, total, surface, ratioActif: surface > 0 ? actif / surface : 0, ...comparer(total) };
  }, [p, f]);

  if (!p) return message ? <><div role="alert" className="rounded-xl border border-bordure bg-white p-10 text-center text-secondaire">{message.texte}</div>{sansPanneau}</> : <AttenteFiche />;

  if (!p.existe) {
    return (<>
      <div className="rounded-xl border border-bordure bg-white px-6 py-10 text-center">
        <h3 className="text-[16px] font-bold">Pré-exécution pas encore commencée</h3>
        <p className="mx-auto mt-2 max-w-xl text-[14px] text-secondaire">
          {p.devis
            ? <>Elle reprend le chiffrage du devis validé <Link href={`/devis/${p.devis.id}?depuis=projet`} className="font-semibold text-marine hover:underline">{p.devis.numero} v{p.devis.version}</Link> ({formatDH(p.devis.totalHT)} HT), à refaire sur les plans d&apos;étude, puis le compare au devis dalle par dalle.</>
            : "Elle commence après la validation d'un devis par le client : elle en reprend le chiffrage pour le refaire sur les plans d'étude."}
        </p>
        {message && <div role="alert" className="mx-auto mt-4 max-w-xl rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{message.texte}</div>}
        {p.peutDemarrer && !lectureSeule && <Button className="mt-5" disabled={envoi} onClick={() => action("POST")}>Commencer la pré-exécution</Button>}
      </div>
      {sansPanneau}
    </>);
  }
  if (!f || !calcul) return <AttenteFiche />;

  const valide = p.etat === "validee";
  const lecture = valide || !p.peutModifier || !!lectureSeule;
  const maj = (patch: Partial<NonNullable<typeof f>>) => { setF({ ...f, ...patch }); setModifie(true); setMessage(null); };
  const majLigne = (i: number, patch: Partial<LigneForm>) => maj({ lignes: f.lignes.map((l, j) => (j === i ? { ...l, ...patch } : l)) });
  const majSys = (i: number, t: number, k: "a" | "g", v: string) => {
    const l = f.lignes[i];
    majLigne(i, { sys: { ...l.sys, [t]: { a: l.sys[t]?.a ?? "", g: l.sys[t]?.g ?? "", [k]: filtrerDecimal(v) } } });
  };
  const typesLibres = p.typesAncrage.filter((t) => !f.systemes.includes(t));
  const retirerSysteme = (t: number) => maj({ systemes: f.systemes.filter((x) => x !== t), lignes: f.lignes.map((l) => {
    const sys = { ...l.sys }; delete sys[t];
    return { ...l, sys, poutres: l.poutres.map((b) => { const x = { ...b.sys }; delete x[t]; return { ...b, sys: x }; }) };
  }) });
  const parPoutres = !!p.parPoutres;
  // Appliqué à la saisie du moment : un fichier peut finir d'être lu après d'autres frappes.
  const modifierPoutres = (dalleId: string) => (modif: (ps: PoutreForm[]) => PoutreForm[], types: number[] = []) => {
    setF((x) => x && { systemes: [...new Set([...x.systemes, ...types])].sort((a, b) => a - b), lignes: x.lignes.map((l) => (l.dalleId === dalleId ? { ...l, poutres: modif(l.poutres) } : l)) });
    setModifie(true); setMessage(null);
  };
  const importer = (lignes: LigneImport[]) => {
    maj({
      systemes: [...new Set([...f.systemes, ...lignes.flatMap((l) => l.systemes.map((x) => x.torons))])].sort((a, b) => a - b),
      lignes: f.lignes.map((l) => {
        const x = lignes.find((i) => i.id === l.dalleId);
        if (!x) return l;
        return { ...l, s: x.surface ? fr(x.surface) : l.s, ra: fr(x.ratioActif ?? 0), rp: x.ratioPassif === null ? l.rp : fr(x.ratioPassif), sys: Object.fromEntries(x.systemes.map((y) => [y.torons, { a: fr(y.ancrages), g: fr(y.gaine) }])) };
      }),
    });
    setImportOuvert(false);
    setEtape("chiffrage");
    setMessage({ ok: true, texte: `${lignes.length} dalle(s) importée(s). Vérifiez puis enregistrez.` });
  };
  // Poutres reprises d'un fichier Excel : les dalles qu'il ne cite pas gardent les leurs.
  const importerPoutres = (poutres: Map<string, PoutreForm[]>, types: number[], nombre: number) => {
    setF((x) => x && { systemes: [...new Set([...x.systemes, ...types])].sort((a, b) => a - b), lignes: x.lignes.map((l) => ({ ...l, poutres: poutres.get(l.dalleId) ?? l.poutres })) });
    setModifie(true); setImportOuvert(false); setEtape("chiffrage");
    setMessage({ ok: true, texte: `${nombre} poutre(s) importée(s). Vérifiez puis enregistrez.` });
  };
  // Valeur du devis validé, montrée sous la saisie quand elle en diffère.
  const ecartDevis = (saisie: string, v: number | undefined) => (v !== undefined && Math.abs(lireNombre(saisie) - v) > 0.0001 ? v : undefined);
  const DuDevis = ({ v, d = 2 }: { v: number | undefined; d?: number }) =>
    v === undefined ? null : <div className="mt-0.5 whitespace-nowrap text-right text-[10px] text-orange-texte">Devis : {ent(v, d)}</div>;
  const enregistrer = () => action("PUT", "", {
    lignes: f.lignes.map((l) => parPoutres ? { id: l.dalleId, surface: 0, ratioActif: 0, ratioPassif: 0, poutres: l.poutres.map((b) => corpsPoutre(b, f.systemes)) } : {
      id: l.dalleId, surface: lireNombre(l.s), ratioActif: lireNombre(l.ra), ratioPassif: lireNombre(l.rp),
      systemes: f.systemes.map((t) => ({ torons: t, ancrages: lireNombre(l.sys[t]?.a ?? ""), gaine: lireNombre(l.sys[t]?.g ?? "") })),
    }),
  }, "Pré-exécution enregistrée.");

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-2 text-[13px] text-secondaire">
          <Badge ton={valide ? "vert" : "orange"}>{valide ? "Validée" : "En cours"}</Badge>
          {valide ? <span>Validée le {formatDate(p.valideeLe!)} par {p.valideePar}</span> : <span>Commencée le {formatDate(p.creeLe)} par {p.creePar}</span>}
        </div>
        {(p.peutModifier || p.peutValider) && !lectureSeule && (
          <div className="flex flex-wrap gap-2">
            {!valide && p.peutModifier && parPoutres && <a href={`/api${base}/import/modele`} className="inline-flex items-center gap-2 rounded-lg border border-bordure-forte bg-white px-3.5 py-2 text-[13px] font-semibold hover:bg-fond"><FileDown size={15} />Télécharger la trame</a>}
            {!valide && p.peutModifier && <Button variant="outline" disabled={envoi} onClick={() => setImportOuvert(true)}><FileSpreadsheet size={15} />Importer depuis Excel</Button>}
            {!valide && p.peutModifier && <Button variant="outline" disabled={envoi || !modifie} onClick={enregistrer}>Enregistrer</Button>}
            {!valide && p.peutValider && <Button disabled={envoi || modifie} title={modifie ? "Enregistrez d'abord vos modifications" : undefined} onClick={() => action("POST", "/valider", {}, "Chiffrage de la pré-exécution validé.")}><Check size={15} />Valider le chiffrage</Button>}
            {valide && p.peutValider && <Button variant="outline" disabled={envoi} onClick={() => action("POST", "/rouvrir", {}, "Pré-exécution rouverte.")}><LockOpen size={15} />Rouvrir</Button>}
          </div>
        )}
      </div>
      {message && <div role={message.ok ? "status" : "alert"} className={cn("rounded-lg px-4 py-3 text-[13px]", message.ok ? "bg-vert-fond text-vert-texte" : "bg-rouge-fond text-rouge-texte")}>{message.texte}</div>}

      <div role="tablist" aria-label="Étapes de la pré-exécution" className="flex flex-wrap gap-2">
        {([["fichiers", "1. Fichiers et écarts"], ["chiffrage", "2. Chiffrage détaillé"]] as const).map(([code, label]) => (
          <button key={code} type="button" role="tab" aria-selected={etape === code} onClick={() => setEtape(code)}
            className={cn("cursor-pointer rounded-lg border px-4 py-2 text-[13px] font-semibold", etape === code ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            {label}
            {code === "chiffrage" && modifie && <Badge ton="orange" className="ml-2">Non enregistré</Badge>}
          </button>
        ))}
      </div>

      <FichiersEtEcarts visible={etape === "fichiers"} parPoutres={parPoutres} chiffrage={{ projetId, typesAncrage: p.typesAncrage, lignes: p.lignes }}
        dalles={dalles} fichiersOuverts={fichiersOuverts} onFermer={onFermer}
        lecture={lecture} lectureSeule={lectureSeule} valide={valide} modifie={modifie} occupe={envoi} cle={version}
        onGenerer={() => action("POST", "/adapt", {}, "Chiffrage généré depuis les fichiers ADAPT de la pré-exécution.")}
        onSaisir={() => setEtape("chiffrage")}
        // Le calcul se fait dès l'import, pour les seules dalles dont les fichiers viennent d'arriver ; une saisie non enregistrée n'est jamais écrasée.
        onImporte={(dalles) => { if (!modifie) void action("POST", "/adapt", { dalles }, "Calcul fait depuis les fichiers importés : les écarts avec le devis sont à jour."); }} />

      {etape === "chiffrage" && <>
      {/* Comparaison avec le devis validé : même forfait, l'écart vient des seules quantités. */}
      <Partie simple code="preexecution/synthese" titre="Pré-exécution face au devis" corps="mt-3 grid gap-3 sm:grid-cols-2 xl:grid-cols-4"
        badges={<Badge ton={calcul.ecart < -0.005 ? "rouge" : "vert"}>Écart {signe(calcul.ecart)}</Badge>}>
        <Kpi titre="Devis validé" valeur={p.devis ? formatDH(p.devis.totalHT) : "Introuvable"}>
          {p.devis && <Link href={`/devis/${p.devis.id}?depuis=projet`} className="font-semibold text-marine hover:underline">{p.devis.numero} v{p.devis.version}</Link>}
        </Kpi>
        <Kpi titre="Pré-exécution" valeur={formatDH(calcul.total)}>{parPoutres ? `Coefficient ${fr(p.coefficientPoutre ?? 2.5)}` : `${ent(calcul.surface, 2)} m² · forfait ${ent(p.forfait, 2)} DH/m²`}</Kpi>
        <Kpi titre="Écart, devis moins pré-exécution" valeur={signe(calcul.ecart)} ton={tonEcart(calcul.ecart)}>{calcul.pct === null ? "Sans montant de devis" : `${calcul.pct > 0 ? "+" : ""}${ent(calcul.pct, 1)} % du devis`}</Kpi>
        {parPoutres
          ? <Kpi titre="Poids des aciers" valeur={`${ent(f.lignes.reduce((n, l) => n + l.poutres.reduce((m, b) => m + lireNombre(b.poids), 0), 0), 2)} kg`}>Toutes les poutres</Kpi>
          : <Kpi titre="Ratio actif moyen" valeur={`${ent(calcul.ratioActif, 2)} kg/m²`}>Pondéré par la surface</Kpi>}
      </Partie>

      {parPoutres ? (
        <Partie code="preexecution/chiffrage" titre="Chiffrage par poutre" nb={f.lignes.reduce((n, l) => n + l.poutres.length, 0)} badges={modifie && <Badge ton="orange">Non enregistré</Badge>}>
          <div className="flex flex-wrap items-end justify-between gap-3 px-4 pb-4 md:px-6">
            <p className="max-w-3xl text-[13px] text-secondaire">Les poutres du devis validé, à reprendre sur les plans d&apos;étude : déposez le nouveau PTTotal de chaque poutre ou corrigez ses valeurs. Celles du devis sont rappelées quand elles diffèrent.</p>
            <TypesPoutres types={f.systemes} existants={p.typesAncrage} lecture={lecture} onChange={(systemes) => maj({ systemes })} />
          </div>
          {p.lignes.map((l, i) => (
            <PoutresDalle key={l.dalleId} dalle={l} poutres={f.lignes[i].poutres} types={f.systemes} coefficient={p.coefficientPoutre ?? 2.5} lecture={lecture}
              pttotal={`${base}/pttotal`} onModifier={modifierPoutres(l.dalleId)} onRetirerType={retirerSysteme} devis={l.devis?.poutres}
              entete={<>
                <span className="text-[12px] text-secondaire">{l.devis ? `Devis ${formatDH(l.devis.montantHT)}` : "Hors devis"}</span>
                <span className={cn("text-[12px] font-semibold", tonEcart(calcul.rows[i].ecart))}>Écart {signe(calcul.rows[i].ecart)}</span>
                <span data-montant-dalle={l.reference} className="font-display text-[15px] font-bold">{formatDH(calcul.rows[i].montant)}</span>
              </>} />
          ))}
          <div className="flex flex-wrap justify-between gap-4 border-t-2 border-bordure-forte bg-fond px-4 py-2.5 font-bold md:px-6">
            <span>Total</span><span className="font-display">{formatDH(calcul.total)}</span>
          </div>
          <p className="border-t border-bordure px-4 py-3 text-[12px] text-attenue md:px-6">
            Même formule que le devis, avec son coefficient ({fr(p.coefficientPoutre ?? 2.5)}). Écart = devis moins pré-exécution : positif quand le devis dépasse la pré-exécution, négatif sinon.
          </p>
        </Partie>
      ) : (
        <Partie code="preexecution/chiffrage" titre="Chiffrage par dalle" nb={p.lignes.length} badges={modifie && <Badge ton="orange">Non enregistré</Badge>}>
          <div className="flex flex-wrap items-end justify-between gap-3 px-4 pb-4 md:px-6">
            <div>
              <p className="text-[13px] text-secondaire">Comme sur un devis : surface, ratios, types d&apos;ancrage, ancrages et gaines des nouveaux plans et modèles d&apos;exécution. La surface part de celle de la dalle du projet ; les dalles s&apos;ajoutent dans l&apos;onglet « Dalles ». Les valeurs du devis validé sont rappelées pour comparaison.</p>
            </div>
            {!lecture && typesLibres.length > 0 && (
              <div className="flex items-center gap-2">
                <Select className="h-9 w-44" aria-label="Type d'ancrage à ajouter" value={nouveauSys} onChange={(e) => setNouveauSys(e.target.value)}>
                  <option value="">Type d&apos;ancrage...</option>
                  {typesLibres.map((t) => <option key={t} value={t}>S{t}</option>)}
                </Select>
                <Button size="sm" variant="outline" disabled={!nouveauSys} onClick={() => { const n = parseInt(nouveauSys, 10); maj({ systemes: [...f.systemes, n].sort((a, b) => a - b) }); setNouveauSys(""); }}><Plus size={14} />Ajouter</Button>
              </div>
            )}
          </div>
          <div className="overflow-x-auto border-t border-bordure">
            <table className="w-full text-left text-[13px]">
              <thead className="bg-fond text-[11px] text-secondaire">
                <tr>
                  <th rowSpan={2} className="sticky left-0 z-10 bg-fond px-4 py-2 font-semibold">Dalle</th>
                  <th rowSpan={2} className="px-2 py-2 text-right font-semibold">Surface m²</th>
                  <th rowSpan={2} className="px-2 py-2 text-right font-semibold">Ratio actif</th>
                  <th rowSpan={2} className="px-2 py-2 text-right font-semibold">Ratio passif</th>
                  {f.systemes.map((t) => (
                    <th key={t} colSpan={2} className="border-l border-bordure px-2 py-2 text-center font-semibold">
                      <span className="font-display text-texte">S{t}</span>
                      {!lecture && <button onClick={() => retirerSysteme(t)} aria-label={`Retirer le type d'ancrage S${t}`} className="ml-1 cursor-pointer align-middle text-attenue hover:text-rouge-texte"><X size={13} /></button>}
                    </th>
                  ))}
                  <th rowSpan={2} className="border-l border-bordure px-3 py-2 text-right font-semibold">Prix au m²</th>
                  <th rowSpan={2} className="px-3 py-2 text-right font-semibold">Montant HT</th>
                  <th rowSpan={2} className="border-l border-bordure px-3 py-2 text-right font-semibold">Devis HT</th>
                  <th rowSpan={2} className="px-4 py-2 text-right font-semibold" title="Devis moins pré-exécution">Écart (devis moins pré-exéc.)</th>
                </tr>
                <tr>
                  {f.systemes.map((t) => (
                    <Fragment key={t}>
                      <th className="border-l border-bordure px-2 pb-2 text-right font-semibold">Ancr.</th>
                      <th className="px-2 pb-2 text-right font-semibold">Gaine m</th>
                    </Fragment>
                  ))}
                </tr>
              </thead>
              <tbody>
                {p.lignes.map((l, i) => {
                  const x = f.lignes[i], r = calcul.rows[i];
                  return (
                    <tr key={l.dalleId} className="border-t border-bordure">
                      <td className="sticky left-0 z-10 whitespace-nowrap bg-white px-4 py-2">
                        <NomDalle className="w-[150px] sm:w-[190px]" reference={l.reference} emplacement={l.emplacement} />
                      </td>
                      <td className="w-24 px-1 py-2 align-top">
                        <input className={cn(CELL, ecartDevis(x.s, l.devis?.surface) !== undefined && CELL_ECART)} disabled={lecture} readOnly={envoi} inputMode="decimal" aria-label={`Surface, dalle ${l.reference}`}
                          title={`Surface de la dalle : ${ent(l.surfaceDalle, 2)} m². Saisissez celle des nouveaux plans si elle diffère.`} value={x.s} onChange={(e) => majLigne(i, { s: filtrerDecimal(e.target.value) })} />
                        <DuDevis v={ecartDevis(x.s, l.devis?.surface)} />
                      </td>
                      <td className="w-20 px-1 py-2 align-top">
                        <input className={cn(CELL, ecartDevis(x.ra, l.devis?.ratioActif) !== undefined && CELL_ECART)} disabled={lecture} readOnly={envoi} inputMode="decimal" aria-label={`Ratio actif, dalle ${l.reference}`} value={x.ra} onChange={(e) => majLigne(i, { ra: filtrerDecimal(e.target.value) })} />
                        <DuDevis v={ecartDevis(x.ra, l.devis?.ratioActif)} />
                      </td>
                      <td className="w-20 px-1 py-2 align-top"><input className={cn(CELL, ecartDevis(x.rp, l.devis?.ratioPassif) !== undefined && CELL_ECART)} disabled={lecture} readOnly={envoi} inputMode="decimal" aria-label={`Ratio passif, dalle ${l.reference}`} value={x.rp} onChange={(e) => majLigne(i, { rp: filtrerDecimal(e.target.value) })} /><DuDevis v={ecartDevis(x.rp, l.devis?.ratioPassif)} /></td>
                      {f.systemes.map((t) => (
                        <Fragment key={t}>
                          <td className="w-20 border-l border-bordure px-1 py-2 align-top"><input className={cn(CELL, ecartDevis(x.sys[t]?.a ?? "", l.devis ? l.devis.systemes.find((s) => s.torons === t)?.ancrages ?? 0 : undefined) !== undefined && CELL_ECART)} disabled={lecture} readOnly={envoi} inputMode="decimal" aria-label={`Ancrages S${t}, dalle ${l.reference}`} value={x.sys[t]?.a ?? ""} onChange={(e) => majSys(i, t, "a", e.target.value)} /><DuDevis d={0} v={ecartDevis(x.sys[t]?.a ?? "", l.devis ? l.devis.systemes.find((s) => s.torons === t)?.ancrages ?? 0 : undefined)} /></td>
                          <td className="w-24 px-1 py-2 align-top"><input className={cn(CELL, ecartDevis(x.sys[t]?.g ?? "", l.devis ? l.devis.systemes.find((s) => s.torons === t)?.gaine ?? 0 : undefined) !== undefined && CELL_ECART)} disabled={lecture} readOnly={envoi} inputMode="decimal" aria-label={`Gaine S${t}, dalle ${l.reference}`} value={x.sys[t]?.g ?? ""} onChange={(e) => majSys(i, t, "g", e.target.value)} /><DuDevis v={ecartDevis(x.sys[t]?.g ?? "", l.devis ? l.devis.systemes.find((s) => s.torons === t)?.gaine ?? 0 : undefined)} /></td>
                        </Fragment>
                      ))}
                      <td className="whitespace-nowrap border-l border-bordure px-3 py-2 text-right font-display font-bold">{ent(r.prix)} DH</td>
                      <td className="whitespace-nowrap px-3 py-2 text-right font-display font-bold">{formatDH(r.montant)}</td>
                      <td className="whitespace-nowrap border-l border-bordure px-3 py-2 text-right font-display text-secondaire">{l.devis ? formatDH(l.devis.montantHT) : <span className="font-sans text-[12px]">Hors devis</span>}</td>
                      <td className={cn("whitespace-nowrap px-4 py-2 text-right font-display font-semibold", tonEcart(r.ecart))}>{signe(r.ecart)}</td>
                    </tr>
                  );
                })}
              </tbody>
              <tfoot>
                <tr className="border-t-2 border-bordure-forte bg-fond font-display font-bold">
                  <td className="sticky left-0 z-10 bg-fond px-4 py-2.5 font-sans">Total</td>
                  <td className="whitespace-nowrap px-3 py-2.5 text-right">{ent(calcul.surface, 2)}</td>
                  <td className="whitespace-nowrap px-3 py-2.5 text-right" title="Ratio actif moyen, pondéré par la surface">{ent(calcul.ratioActif, 2)}</td>
                  <td />
                  {f.systemes.length > 0 && <td colSpan={f.systemes.length * 2} className="border-l border-bordure" />}
                  <td className="border-l border-bordure" />
                  <td className="whitespace-nowrap px-3 py-2.5 text-right">{formatDH(calcul.total)}</td>
                  <td className="whitespace-nowrap border-l border-bordure px-3 py-2.5 text-right text-secondaire">{p.devis ? formatDH(p.devis.totalHT) : ""}</td>
                  <td className={cn("whitespace-nowrap px-4 py-2.5 text-right", tonEcart(calcul.ecart))}>{signe(calcul.ecart)}</td>
                </tr>
              </tfoot>
            </table>
          </div>
          <p className="border-t border-bordure px-6 py-3 text-[12px] text-attenue">
            Même formule que le devis, avec le forfait du devis validé ({ent(p.forfait, 2)} DH/m²) : l&apos;écart vient des seules quantités. Écart = devis moins pré-exécution : positif quand le devis dépasse la pré-exécution, négatif sinon. Les cases en orange s&apos;écartent du devis, dont la valeur est rappelée dessous.
          </p>
        </Partie>
      )}

      </>}

      <Partie code="preexecution/etude" titre="Fichiers d'étude" nb={fichiersEtude} corps="px-4 pb-4 md:px-6 md:pb-6"
        aide="Plans et notes d'étude de la pré-exécution, communs à tout le projet. Ce sont les fichiers que les dessinateurs reprennent pour les plans d'exécution. Figés à la validation du chiffrage.">
        <Documents compact sansCadre onNombre={setFichiersEtude} key={`etude-${p.etat}`} contexte="pre_execution" cibleId={projetId} lectureSeule={lecture} />
      </Partie>

      {importOuvert && (parPoutres
        ? <ImportPoutres base={`/api${base}/import`} dalles={p.lignes.map((l, i) => ({ id: l.dalleId, reference: l.reference, emplacement: l.emplacement, poutres: f.lignes[i].poutres }))}
            onClose={() => setImportOuvert(false)} onImporter={importerPoutres} />
        : <ImportDevis base={`/api${base}/import`} onClose={() => setImportOuvert(false)} onImporter={importer} />)}
    </div>
  );
}

function Kpi({ titre, valeur, ton, children }: { titre: string; valeur: string; ton?: string; children?: React.ReactNode }) {
  return (
    <div className="rounded-xl border border-bordure bg-white px-5 py-4">
      <div className="text-[12px] font-semibold text-secondaire">{titre}</div>
      <div className={cn("mt-1 font-display text-[20px] font-bold", ton)}>{valeur}</div>
      {children && <div className="mt-1 text-[12px] text-secondaire">{children}</div>}
    </div>
  );
}
