"use client";

import { Fragment, useCallback, useEffect, useState } from "react";
import { CircleAlert, MessageSquarePlus, Paperclip } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDateHeure, formatDH, formatNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { Partie } from "@/components/ui/partie";
import { aReprendre } from "../../devis/[id]/fichiers-adapt";
import { type ChiffrageAdapt, FichierAdapt, FichiersEnAttente, MessagesImport, useImportAdapt, ZoneDepot } from "../../devis/[id]/import-adapt";
import { ecartSurfaceAdapt } from "./adapt";
import { type Accord, EtatDepassement, ValiderDepassements } from "./depassements";
import { useFichiersDalles, ValidationDalle, type ValidationFichiers } from "./fichiers-dalles";
import { type DalleSimple, FichiersDalle, IconeRemarques, useRemarquesDalles } from "./remarques-dalles";
import { citerDalle, niveauDalle, NomDalle } from "@/components/dalle";

type Mesure = { surface: number; ratioActif: number; torons: number; prixM2: number; montantHT: number; /** Zéro : non renseigné. */ ratioPassif: number; ancrages: number; /** Projet Poutre : poids des aciers, en kg. */ poids: number };
/** Ancrages d'un type au devis et en pré-exécution, seulement s'ils diffèrent. */
type Ancrages = { torons: number; devis: number; preExecution: number }[];
type Motif = { le: string; par: string; texte: string; valeurDevis: number; valeurPreExecution: number };
type Ecart = {
  id: string; dalleId: string | null; nature: "prix" | "torons" | "surface" | "poids"; natureLabel: string; source: string; sourceLabel: string;
  valeurDevis: number; valeurPreExecution: number; ecart: number; hausse: boolean; justifie: boolean; detecteLe: string; motifs: Motif[];
};
export type Ligne = {
  dalleId: string; reference: string; emplacement: string; devis: Mesure | null; preExecution: Mesure | null; ecart: Mesure | null; ancrages: Ancrages; hausse: boolean; ecarts: Ecart[];
  /** Plus chère que le devis, sans accord sur ces montants. `accord` : celui qui la couvre ; `accords` : tous, le plus récent d'abord. */
  aValider: boolean; accord: Accord | null; accords: Accord[];
};
type Comparaison =
  | { disponible: false }
  | {
    disponible: true; devis: { id: string; numero: string; version: number }; preExecution: { etat: string } | null; peutMotiver: boolean; peutValider: boolean; depassementsAValider: number;
    dalles: Ligne[]; total: { devis: Mesure; preExecution: Mesure; ecart: Mesure; ancrages: Ancrages; hausse: boolean; ecarts: Ecart[] } | null; historique: Ecart[];
  };

/** Écart signé, dans la seule convention de l'onglet : devis moins pré-exécution (décidé le 2026-12-11). */
export const signeEcart = (n: number, f: (v: number) => string) => (n > 0 ? "+ " : n < 0 ? "− " : "") + f(Math.abs(n));
const valeur = (nature: Ecart["nature"], v: number) => (nature === "prix" ? formatDH(v) : nature === "surface" ? `${formatNombre(v)} m²` : nature === "poids" ? `${formatNombre(v)} kg` : String(v));

const GRANDEURS: { cle: keyof Mesure; titre: string; format: (v: number) => string }[] = [
  { cle: "surface", titre: "Surface", format: (v) => `${formatNombre(v)} m²` },
  { cle: "ratioActif", titre: "Ratios", format: (v) => `${formatNombre(v)} kg/m²` },
  { cle: "torons", titre: "Torons", format: (v) => String(v) },
  { cle: "prixM2", titre: "Prix au m²", format: formatDH },
  { cle: "montantHT", titre: "Montant HT", format: formatDH },
];
/** Nombre d'ancrages : entier, sauf saisie décimale. */
const nbAncrages = (v: number) => v.toLocaleString("fr-FR", { maximumFractionDigits: 2 });
/** Projet Poutre : ni surface, ni ratio, ni torons ; poids, ancrages et montant. */
const GRANDEURS_POUTRES: typeof GRANDEURS = [
  { cle: "poids", titre: "Poids", format: (v) => `${formatNombre(v)} kg` },
  { cle: "ancrages", titre: "Ancrages", format: (v) => v.toLocaleString("fr-FR", { maximumFractionDigits: 2 }) },
  GRANDEURS[GRANDEURS.length - 1],
];
const nul = (v: number) => Math.abs(v) < 0.005;
const sansEcart = (l: Ligne | null, grandeurs = GRANDEURS) => !!l?.ecart && grandeurs.every((g) => nul(l.ecart![g.cle])) && nul(l.ecart.ratioPassif) && l.ancrages.length === 0;
const s = (n: number) => (n > 1 ? "s" : "");

/** Écart de plus sous une grandeur (ratio passif, ancrages), montré seulement quand il existe, avec les deux valeurs. */
function EcartDePlus({ titre, ecart, devis, pre, children }: { titre: string; ecart: string; devis: string; pre: string; children?: React.ReactNode }) {
  return (
    <div data-ecart={titre} className="mt-1.5 border-t border-bordure pt-1 max-md:border-0 max-md:pt-0">
      <div className="text-[11px] font-semibold text-secondaire">{titre}</div>
      <div className="font-display font-bold text-orange-texte">{ecart}</div>
      <div className="text-[11px] text-secondaire">Devis {devis}</div>
      <div className="text-[11px] text-secondaire">Pré-exéc. {pre}</div>
      {children}
    </div>
  );
}

/** Une grandeur : l'écart en premier, puis les deux valeurs comparées. `repris` : la valeur n'est encore qu'une copie du devis. */
function Cellule({ g, devis, pre, ecart, ancrages, repris, fort }: { g: (typeof GRANDEURS)[number]; devis: Mesure | null; pre: Mesure | null; ecart: Mesure | null; ancrages: Ancrages; repris: boolean; fort?: boolean }) {
  const v = ecart?.[g.cle] ?? 0;
  const prix = g.cle === "montantHT" || g.cle === "prixM2";
  return (
    <td className="whitespace-nowrap px-1 py-2 text-right align-top">
      <div>
        <div className={cn("font-display font-bold", prix && "text-[14px]", !ecart || nul(v) ? "font-semibold text-attenue" : prix ? (v < 0 ? "text-rouge-texte" : "text-vert-texte") : "text-orange-texte", fort && "text-[14px]")}>
          {!ecart ? "" : !nul(v) ? signeEcart(v, g.format) : repris ? "Repris du devis" : "Aucun écart"}
        </div>
        <div className="text-[11px] text-secondaire">Devis {devis ? g.format(devis[g.cle]) : "absent"}</div>
        <div className="text-[11px] text-secondaire">Pré-exéc. {pre ? g.format(pre[g.cle]) : "absente"}</div>
        {g.cle === "ratioActif" && devis && pre && ecart && !nul(ecart.ratioPassif) && (
          <EcartDePlus titre="Ratio passif" ecart={signeEcart(ecart.ratioPassif, g.format)} devis={g.format(devis.ratioPassif)} pre={g.format(pre.ratioPassif)} />
        )}
        {g.cle === "torons" && devis && pre && ecart && ancrages.length > 0 && (
          <EcartDePlus titre="Ancrages" ecart={nul(ecart.ancrages) ? "Autres types" : signeEcart(ecart.ancrages, nbAncrages)} devis={nbAncrages(devis.ancrages)} pre={nbAncrages(pre.ancrages)}>
            {ancrages.map((a) => <div key={a.torons} className="text-[11px] text-secondaire">S{a.torons} : {nbAncrages(a.devis)} → {nbAncrages(a.preExecution)}</div>)}
          </EcartDePlus>
        )}
        {g.cle === "ancrages" && ancrages.map((a) => <div key={a.torons} className="text-[11px] text-secondaire">S{a.torons} : {nbAncrages(a.devis)} → {nbAncrages(a.preExecution)}</div>)}
      </div>
    </td>
  );
}

/**
 * Fichiers propres à la dalle (plans, notes), pour le bureau de dessin : à part des exports PTTotal et RebarTotal, qui servent au chiffrage.
 * La validation ne porte que sur eux.
 */
function FichiersPourLeDessin({ dalleId, reference, validation, lectureSeule, onOuvrir }: {
  dalleId: string; reference: string; validation: ValidationFichiers; lectureSeule?: boolean; onOuvrir: () => void;
}) {
  const f = validation.de(dalleId);
  const voir = lectureSeule || !!f?.fige;
  return (
    <div data-fichiers-dalle={reference} className="rounded-md border border-bordure-forte bg-white px-1 py-1">
      <div className="flex items-center justify-between gap-2">
        <span className="text-[11px] font-semibold text-secondaire">Dessin{f && f.fichiers > 0 ? ` : ${f.fichiers} fichier${s(f.fichiers)}` : ""}</span>
        <button type="button" onClick={onOuvrir} aria-label={voir ? `Voir les fichiers de la dalle ${reference}` : `Ajouter des fichiers à la dalle ${reference}`}
          className="inline-flex cursor-pointer items-center gap-1 text-[12px] font-semibold text-marine hover:underline max-md:min-h-11 max-md:min-w-28 max-md:justify-center max-md:rounded-lg max-md:border max-md:border-bordure-forte max-md:px-4">
          <Paperclip size={12} aria-hidden />{voir ? "Voir" : "Ajouter"}
        </button>
      </div>
      <ValidationDalle dalleId={dalleId} reference={reference} validation={validation} lectureSeule={lectureSeule} />
    </div>
  );
}

/**
 * Fichiers ADAPT de la pré-exécution et écarts avec le devis validé, une ligne par dalle : dépôt des exports, ce qui y est lu, puis surface,
 * ratios, torons, prix au m² et montant face au devis ; ratio passif et ancrages en cas d'écart. Une dalle plus chère est mise en rouge et attend
 * l'accord du responsable administratif ou du chef de projet avant de passer à l'exécution (2026-12-25).
 * Porte aussi les fichiers de chaque dalle et leur validation, possibles même chiffrage validé : une seule liste de dalles dans l'onglet.
 * Les fichiers restent utilisables sans la comparaison. Reste monté quand une autre étape est affichée : les fichiers en attente ne se perdent pas.
 */
export function FichiersEtEcarts({ visible, parPoutres, chiffrage, lecture, lectureSeule, valide, modifie, occupe, cle, onGenerer, onSaisir, onImporte, dalles: duProjet, fichiersOuverts, onFermer }: {
  visible: boolean; chiffrage: ChiffrageAdapt;
  /** Projet Poutre : les PTTotal se déposent poutre par poutre au chiffrage ; ici, les écarts et les fichiers de dessin. */
  parPoutres?: boolean;
  /** Pré-exécution non modifiable ; `lectureSeule` : projet supprimé. */
  lecture: boolean; lectureSeule?: boolean; valide: boolean; modifie: boolean; occupe: boolean;
  /** Change à chaque enregistrement : la comparaison est relue. */
  cle: unknown;
  onGenerer: () => void; onSaisir: () => void; onImporte: (dalles: string[]) => void;
  /** Toutes les dalles du projet, même ajoutées après la validation ; null tant qu'elles ne sont pas lues. */
  dalles: DalleSimple[] | null;
  /** Dalle dont les fichiers s'ouvrent d'office (ancien lien). */
  fichiersOuverts?: string | null; onFermer?: () => void;
}) {
  const [c, setC] = useState<Comparaison | null>(null);
  const [indisponible, setIndisponible] = useState(false);
  const [erreur, setErreur] = useState("");
  const [motif, setMotif] = useState<{ ecart: Ecart; libelle: string; texte: string } | null>(null);
  const [enregistrement, setEnregistrement] = useState(false);
  /** Dalles proposées dans la fenêtre de l'accord. */
  const [aAccorder, setAAccorder] = useState<string[] | null>(null);
  const projetId = chiffrage.projetId;
  const base = `/devis/projet/${projetId}/comparaison`;

  const imp = useImportAdapt({ devis: chiffrage, phase: "pre_execution", modifiable: !lecture, onImporte });
  const remarques = useRemarquesDalles(projetId, "pre_execution");
  const validation = useFichiersDalles(projetId);
  const [depot, setDepot] = useState<string | null>(fichiersOuverts ?? null);
  useEffect(() => { if (fichiersOuverts) setDepot(fichiersOuverts); }, [fichiersOuverts]);
  const charger = useCallback(() => {
    api<Comparaison>(base).then((r) => { setC(r); setIndisponible(false); }).catch(() => { setC(null); setIndisponible(true); });
  }, [base]);
  useEffect(() => { charger(); }, [charger, cle]);
  // Accord donné ailleurs : la ligne suit ; les fichiers, eux, suivent déjà le projet.
  useActualisation(["type:AccordDepassement"], charger, { forcer: true });

  if (!visible) return null;

  async function enregistrer() {
    if (!motif) return;
    setEnregistrement(true); setErreur("");
    try {
      setC(await api<Comparaison>(`${base}/motifs`, { method: "POST", body: JSON.stringify({ dalleId: motif.ecart.dalleId, nature: motif.ecart.nature, motif: motif.texte }) }));
      setMotif(null);
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Enregistrement du motif impossible.");
    } finally { setEnregistrement(false); }
  }

  const cmp = c?.disponible && c.preExecution ? c : null;
  const { dalles, jeu } = imp;
  const grandeurs = parPoutres ? GRANDEURS_POUTRES : GRANDEURS;
  // Poutres encore reprises du devis : aucune n'a reçu son nouveau PTTotal.
  const sansNouveau = (dalleId: string) => !(chiffrage.lignes as { dalleId: string; poutres?: { lue: unknown }[] }[]).find((x) => x.dalleId === dalleId)?.poutres?.some((x) => x.lue);
  // Toutes les dalles du projet, puis celles que seuls le chiffrage ou la comparaison connaissent encore.
  const comparables = (cmp?.dalles ?? []).filter((x) => x.devis || x.preExecution);
  const rangs = [...new Set([...(duProjet ?? []).map((d) => d.id), ...imp.lignes.map(({ l }) => l.dalleId), ...comparables.map((x) => x.dalleId)])].map((id) => {
    const ligne = imp.lignes.find(({ l }) => l.dalleId === id);
    const c = comparables.find((x) => x.dalleId === id) ?? null;
    const projet = duProjet?.find((d) => d.id === id);
    const source = (ligne?.l ?? projet ?? c)!;
    const a = ligne ? jeu(ligne.d) : null;
    const retiree = !!ligne && !!dalles && !ligne.d;
    return {
      id, reference: source.reference, emplacement: source.emplacement, l: ligne?.l ?? null, a, c, retiree,
      // Des fichiers de dalle pour toute dalle qui existe encore.
      existe: duProjet ? !!projet : !!ligne && !retiree,
      repris: parPoutres ? sansEcart(c, grandeurs) && sansNouveau(id) : !!dalles && !a?.fichierPt && !a?.fichierRebar && sansEcart(c),
    };
  });
  const lusNb = rangs.reduce((n, r) => n + (r.a?.fichierPt ? 1 : 0) + (r.a?.fichierRebar ? 1 : 0), 0);
  const sansPt = imp.lignes.filter(({ d }) => !jeu(d)?.fichierPt).length;
  const reprise = imp.lignes.some(({ l, d }) => aReprendre(l, jeu(d)));
  const attendent = rangs.filter((r) => r.repris).length;
  const comparees = rangs.filter((r) => r.c?.ecart);
  const totalRepris = comparees.length > 0 && comparees.every((r) => r.repris);
  const motiver = !!cmp?.peutMotiver && !lectureSeule;
  const nbRemarques = remarques?.remarques.filter((x) => rangs.some((r) => r.id === x.dalleId)).length ?? 0;
  const cheres = cmp?.dalles.filter((d) => d.hausse) ?? [];
  const attendues = cheres.filter((d) => d.aValider);
  const accorder = !!cmp?.peutValider && !lectureSeule;
  const partielles = !!cmp && rangs.some((r) => !r.c?.ecart);
  const aValider = lectureSeule ? 0 : rangs.filter((r) => { const x = validation.de(r.id); return r.existe && x?.attendue && x.fichiers > 0; }).length;
  const choisie = rangs.find((r) => r.id === depot && r.existe);
  // En tête, visibles même pliées : quatre au plus, les plus importantes d'abord.
  const badges = [
    attendues.length > 0 && <Badge key="depassements" ton="rouge">{attendues.length} dépassement{s(attendues.length)} à valider</Badge>,
    cheres.length > attendues.length && <Badge key="accords" ton="vert">{cheres.length - attendues.length} dépassement{s(cheres.length - attendues.length)} validé{s(cheres.length - attendues.length)}</Badge>,
    aValider > 0 && <Badge key="valider" ton="orange">Fichiers à valider : {aValider}</Badge>,
    !parPoutres && !!dalles && lusNb === 0 && <Badge key="lus" ton="orange">Aucun export ADAPT lu</Badge>,
    nbRemarques > 0 && <Badge key="remarques" ton="orange">{nbRemarques} remarque{s(nbRemarques)}</Badge>,
    cmp && <Badge key="sens" ton="violet">Écart = devis moins pré-exécution</Badge>,
  ].filter(Boolean).slice(0, 4);

  const boutonsEcarts = (ecarts: Ecart[], libelle: string) => (
    <div className="flex flex-wrap gap-1.5 max-md:justify-end">
      {ecarts.map((e) => (
        <button key={e.id} type="button" disabled={!motiver && e.motifs.length === 0} onClick={() => { setErreur(""); setMotif({ ecart: e, libelle, texte: "" }); }}
          title={e.motifs[0] ? `Motif de ${e.motifs[0].par} le ${formatDateHeure(e.motifs[0].le)} : ${e.motifs[0].texte}` : motiver ? "Ajouter un motif" : undefined}
          className={cn("inline-flex cursor-pointer items-center gap-1 rounded-lg px-1.5 py-0.5 text-left text-[11px] leading-tight max-md:min-h-11 max-md:px-3 font-semibold hover:underline disabled:cursor-default disabled:no-underline",
            e.justifie ? "bg-vert-fond text-vert-texte" : "bg-neutre-fond text-neutre-texte")}>
          {e.nature === "prix" ? "Montant" : e.nature === "torons" ? "Torons" : e.nature === "poids" ? "Poids" : "Surface"}{e.justifie ? " : motivé" : ""}
          {!e.justifie && motiver && <MessageSquarePlus size={12} className="shrink-0" aria-hidden />}
        </button>
      ))}
    </div>
  );

  return (
    <Partie code="preexecution/ecarts" titre="Fichiers et écarts avec le devis" className={cn(attendues.length > 0 && "border-rouge-vif/60")}
      badges={badges.length > 0 && badges}>
      <div className="space-y-3 px-4 pb-4 md:px-6">
        {valide && <div role="status" className="rounded-lg bg-fond px-4 py-3 text-[13px] text-secondaire">La pré-exécution est validée : rouvrez-la pour déposer de nouveaux exports ADAPT.</div>}
        {!parPoutres && <ZoneDepot imp={imp} compacte={lusNb > 0} />}
        {!parPoutres && !dalles && !imp.erreur && <div role="status" className="text-[13px] text-secondaire">Chargement des fichiers des dalles...</div>}
        {!parPoutres && <><MessagesImport imp={imp} /><FichiersEnAttente imp={imp} /></>}
        {indisponible && <div role="alert" className="rounded-lg bg-orange-fond px-4 py-2.5 text-[13px] text-orange-texte">Comparaison avec le devis indisponible.</div>}
        {attendues.length > 0 && (
          <div role="alert" className="flex flex-wrap items-start gap-x-4 gap-y-2 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">
            <div className="flex min-w-0 flex-1 basis-[260px] items-start gap-2">
              <CircleAlert size={18} className="mt-px shrink-0" aria-hidden />
              <div className="min-w-0">
                <span className="font-bold">{attendues.length === 1 ? "Un dépassement du devis est à valider" : `${attendues.length} dépassements du devis sont à valider`} : </span>
                {attendues.map((d, i) => <Fragment key={d.dalleId}>{i > 0 && " ; "}{citerDalle(d)} : <span className="whitespace-nowrap">{signeEcart(d.ecart!.montantHT, formatDH)}</span></Fragment>)}.
                <div className="mt-0.5">{accorder ? "Votre accord est attendu avant l'exécution." : "Le responsable administratif ou le chef de projet donne son accord avant l'exécution."} Une dalle dont les plans sont déjà commencés continue.</div>
              </div>
            </div>
            {accorder && attendues.length > 1 && <Button size="sm" className="max-md:h-11 max-md:w-full" onClick={() => setAAccorder(attendues.map((d) => d.dalleId))}>Valider les dépassements</Button>}
          </div>
        )}
        {cmp?.total && cheres.length === 0 && (dalles || imp.erreur) && (
          <div role="status" className="rounded-lg bg-vert-fond px-4 py-2.5 text-[13px] text-vert-texte">
            {attendent === 0 ? "Aucune dalle ne coûte plus cher que le devis."
              : attendent === 1 ? "Aucune dalle ne coûte plus cher que le devis pour l'instant : 1 dalle attend ses fichiers, ses valeurs sont encore celles du devis."
              : `Aucune dalle ne coûte plus cher que le devis pour l'instant : ${attendent} dalles attendent leurs fichiers, leurs valeurs sont encore celles du devis.`}
          </div>
        )}
      </div>

      <div className="overflow-x-auto border-t border-bordure">
        <table className="tableau-cartes w-full text-left text-[13px]">
          <thead className="bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-2 py-2 font-semibold md:pl-3">Dalle</th>
              <th className="px-1.5 py-2 font-semibold">Fichiers</th>
              {!parPoutres && <th className="px-1.5 py-2 font-semibold">Lu dans les fichiers</th>}
              {cmp && <>
                {grandeurs.map((g) => <th key={g.cle} className="px-1 py-2 text-right font-semibold">{g.titre}</th>)}
                <th className="px-1.5 py-2 font-semibold">Motifs</th>
              </>}
            </tr>
          </thead>
          <tbody>
            {rangs.map((r) => {
              const { a, l } = r;
              const ecartSurface = a && l && l.surface > 0 ? ecartSurfaceAdapt(a, l.surface) : 0;
              const d = r.c;
              const horsDevis = d && !d.devis;
              const fond = d?.hausse && "bg-rouge-fond/50 shadow-[inset_4px_0_0_var(--color-rouge-vif)]";
              return (
                <tr key={r.id} data-plus-chere={d?.hausse || undefined} className={cn("border-t border-bordure", fond)}>
                  <td className="whitespace-nowrap px-2 py-2 align-top md:pl-3">
                    <div className="max-md:flex max-md:items-start max-md:gap-1.5 md:min-w-[116px] md:max-w-[150px]"><NomDalle reference={r.reference} emplacement={r.emplacement} /><div className="empty:hidden md:mt-1"><IconeRemarques dalleId={r.id} reference={r.reference} emplacement={r.emplacement} niveau={remarques} /></div></div>
                    {d?.hausse && <EtatDepassement d={d} peutValider={accorder} onValider={() => setAAccorder([d.dalleId])} />}
                    {horsDevis && <Badge ton="orange" className="mt-1">Hors devis</Badge>}
                    {r.retiree && <Badge className="mt-1">Dalle retirée</Badge>}
                    {!l && !cmp && <div className="mt-1 text-[12px] font-normal text-attenue">Sans ligne de pré-exécution</div>}
                  </td>
                  <td className="px-1.5 py-2 align-top max-md:!block max-md:!text-left">
                    <div className="min-w-0 space-y-1.5 text-[12px] md:w-[184px]">
                      {!parPoutres && l && !dalles && <div className="text-attenue">{imp.erreur ? "Exports ADAPT indisponibles" : "Chargement..."}</div>}
                      {!parPoutres && l && dalles && !r.retiree && (["pt", "rebar"] as const).map((genre) => (
                        <div key={genre} className="min-w-0">
                          <FichierAdapt imp={imp} a={a} genre={genre} dalleId={r.id} reference={r.reference} empile />
                        </div>
                      ))}
                      {r.existe && <FichiersPourLeDessin dalleId={r.id} reference={r.reference} validation={validation} lectureSeule={lectureSeule} onOuvrir={() => setDepot(r.id)} />}
                    </div>
                  </td>
                  {!parPoutres && (
                    <td className="px-1.5 py-2 align-top text-[12px]">
                      {a && (a.fichierPt || a.fichierRebar) && (
                        <div className="space-y-0.5 md:w-[88px]">
                          {a.fichierPt && a.systemes.map((x) => <div key={x.torons}>S{x.torons} : {x.ancrages} ancr., <span className="whitespace-nowrap">{formatNombre(x.gaine)} m</span></div>)}
                          {a.fichierPt && !cmp && <div>Ratio actif : {formatNombre(a.ratioActif)}</div>}
                          {a.fichierRebar && <div>Ratio passif : {formatNombre(a.ratioPassif)}</div>}
                          {ecartSurface !== 0 && <div className="text-orange-texte">Surface du fichier : {formatNombre(a.surfacePlancher)} m², écart de {formatNombre(Math.abs(ecartSurface))}</div>}
                          {l && !valide && aReprendre(l, a) && <div className="font-semibold text-orange-texte">Pas encore repris au chiffrage</div>}
                        </div>
                      )}
                    </td>
                  )}
                  {cmp && (!d ? (
                    <td colSpan={grandeurs.length + 1} className="px-2 py-2 align-top text-[12px] text-attenue">
                      {valide ? "Ajoutée après la validation du chiffrage : aucun écart à calculer." : "Sans ligne de pré-exécution : aucun écart à calculer."}
                    </td>
                  ) : <>
                    {grandeurs.map((g) => <Cellule key={g.cle} g={g} devis={d.devis} pre={d.preExecution} ecart={d.ecart} ancrages={d.ancrages} repris={r.repris} />)}
                    <td className="px-1.5 py-2 align-top md:min-w-[92px]">{d.ecarts.length > 0 ? boutonsEcarts(d.ecarts, niveauDalle(r)) : d.ecart ? <span className="text-[12px] text-attenue">Rien à motiver</span> : null}</td>
                  </>)}
                </tr>
              );
            })}
          </tbody>
          {cmp?.total && (
            <tfoot>
              <tr className={cn("border-t-2 border-bordure-forte", cmp.total.hausse ? "bg-rouge-fond" : "bg-fond")}>
                <td data-label="" className="px-2 py-2.5 align-top font-bold max-md:!block max-md:!text-left max-md:before:!hidden md:pl-3">{partielles ? "Total des dalles comparées" : "Total du projet"}</td>
                <td className="px-1.5 py-2.5 align-top text-[12px] text-secondaire">{!parPoutres && dalles ? `${lusNb} fichier${s(lusNb)} lu${s(lusNb)} sur ${chiffrage.lignes.length * 2}` : null}</td>
                {!parPoutres && <td className="max-md:!hidden" />}
                {grandeurs.map((g) => <Cellule key={g.cle} g={g} devis={cmp.total!.devis} pre={cmp.total!.preExecution} ecart={cmp.total!.ecart} ancrages={cmp.total!.ancrages} repris={totalRepris} fort />)}
                <td className="px-1.5 py-2.5 align-top md:min-w-[92px]">{cmp.total.ecarts.length > 0 && boutonsEcarts(cmp.total.ecarts, "Total du projet")}</td>
              </tr>
            </tfoot>
          )}
        </table>
      </div>

      <div className="space-y-1.5 border-t border-bordure px-4 py-3 text-[12px] text-secondaire md:px-6">
        {cmp && <p>Devis validé {cmp.devis.numero} v{cmp.devis.version} face à la pré-exécution enregistrée. Un montant négatif, en rouge : la pré-exécution coûte plus cher que le devis.</p>}
        <p>
          « Valider les fichiers » déclare les fichiers de la dalle prêts pour les plans d&apos;exécution et prévient le dessinateur en chef, dalle par dalle ;
          c&apos;est distinct de la validation du chiffrage. PTTotal et RebarTotal servent au chiffrage et ne sont pas concernés.
        </p>
        {!parPoutres && <>
          <p>
            La surface du PTTotal, arrondie au m², devient celle de la pré-exécution ; la dalle du projet garde la sienne.
            Un type d&apos;ancrage absent de la liste ({chiffrage.typesAncrage.map((t) => `S${t}`).join(", ")}) refuse le fichier et dit pourquoi.
          </p>
          {cmp && (
            <p>
              Torons : tendons × torons du type d&apos;ancrage (un tendon par ancrage, deux ancrages par tendon sur une dalle dont les ancrages sont doublés).
              Total : ratios pondérés par la surface, prix moyen au m².
              Le ratio passif et les ancrages ne s&apos;affichent qu&apos;en cas d&apos;écart ; un ratio passif absent d&apos;un côté n&apos;en est pas un, et il n&apos;entre pas dans le prix.
              {partielles && " Une dalle absente du devis ou de la pré-exécution n'entre pas dans le total."}
            </p>
          )}
        </>}
        {parPoutres && <p>Poutres : le PTTotal de chaque poutre se dépose au chiffrage détaillé. Les écarts portent sur le poids, les ancrages et le montant.</p>}
      </div>
      {cmp && cmp.historique.length > 0 && (
        <details className="border-t border-bordure px-4 py-3 text-[12px] md:px-6">
          <summary className="cursor-pointer font-semibold text-secondaire">Anciens motifs ({cmp.historique.length})</summary>
          <ul className="mt-2 space-y-1 text-secondaire">
            {cmp.historique.flatMap((e) => e.motifs.map((m, i) => (
              <li key={`${e.id}-${i}`}>
                {formatDateHeure(m.le)} · {m.par} · {e.dalleId ? (cmp.dalles.some((d) => d.dalleId === e.dalleId) ? citerDalle(cmp.dalles.find((d) => d.dalleId === e.dalleId)!) : "Dalle retirée") : "Total du projet"} · {e.natureLabel} ({e.sourceLabel.toLowerCase()}) : {m.texte}
              </li>
            )))}
          </ul>
        </details>
      )}

      {!lecture && parPoutres && <div className="flex justify-end border-t border-bordure px-4 py-4 md:px-6"><Button variant="outline" onClick={onSaisir}>Saisir les poutres</Button></div>}
      {!lecture && !parPoutres && (
        <div className="flex flex-wrap items-center gap-3 border-t border-bordure px-4 py-4 md:px-6">
          <div className="min-w-[240px] flex-1 text-[13px] text-secondaire">
            {lusNb === 0 ? "Aucun fichier lu pour l'instant. Vous pouvez aussi saisir les ratios, les ancrages et les gaines à la main."
              : reprise ? `${lusNb} fichier${s(lusNb)} lu${s(lusNb)} sur ${chiffrage.lignes.length * 2}. Le chiffrage ne reprend pas encore toutes ces données : générez-le.${sansPt > 0 ? " Le prix se calcule avec le ratio actif : les dalles sans PTTotal resteront à compléter." : ""}`
              : `${lusNb} fichier${s(lusNb)} lu${s(lusNb)} sur ${chiffrage.lignes.length * 2}. Le chiffrage reprend déjà ces données.`}
            {modifie && <div className="mt-0.5 font-semibold text-orange-texte">Saisie non enregistrée à l&apos;étape 2 : les écarts portent sur la version enregistrée.</div>}
          </div>
          <Button variant="outline" onClick={onSaisir}>{lusNb === 0 ? "Saisir à la main" : "Voir le chiffrage"}</Button>
          <Button disabled={occupe || imp.envoi || lusNb === 0 || modifie} title={modifie ? "Enregistrez d'abord les modifications du chiffrage" : lusNb === 0 ? "Déposez d'abord au moins un fichier ADAPT" : undefined} onClick={onGenerer}>
            {reprise || lusNb === 0 ? "Générer le chiffrage" : "Régénérer le chiffrage"}
          </Button>
        </div>
      )}

      {choisie && <FichiersDalle dalle={{ id: choisie.id, reference: choisie.reference, emplacement: choisie.emplacement }} lectureSeule={lectureSeule || validation.de(choisie.id)?.fige}
        onChange={validation.relire} onClose={() => { setDepot(null); onFermer?.(); }} />}

      {cmp && aAccorder && <ValiderDepassements base={base} lignes={attendues.filter((d) => aAccorder.includes(d.dalleId))} onClose={() => setAAccorder(null)}
        onFait={(r) => { setC(r as Comparaison); validation.relire(); }} onPerime={charger} />}

      {motif && (
        <Modal open onOpenChange={(o) => !o && setMotif(null)} title={`Motif de l'écart · ${motif.libelle}`}
          description={`${motif.ecart.natureLabel} : devis ${valeur(motif.ecart.nature, motif.ecart.valeurDevis)}, pré-exécution ${valeur(motif.ecart.nature, motif.ecart.valeurPreExecution)}, soit ${signeEcart(motif.ecart.ecart, (v) => valeur(motif.ecart.nature, v))}. Le motif est tracé avec votre nom, la date et ces valeurs.`}
          footer={motiver
            ? <><Button variant="outline" onClick={() => setMotif(null)}>Annuler</Button><Button disabled={enregistrement || !motif.texte.trim()} onClick={enregistrer}>Enregistrer le motif</Button></>
            : <Button variant="outline" onClick={() => setMotif(null)}>Fermer</Button>}>
          {motif.ecart.motifs.length > 0 && (
            <ul className="mb-3 space-y-1 text-[12px] text-secondaire">
              {motif.ecart.motifs.map((m, i) => (
                <li key={i}>{formatDateHeure(m.le)} · {m.par} · devis {valeur(motif.ecart.nature, m.valeurDevis)}, comparé à {valeur(motif.ecart.nature, m.valeurPreExecution)} : {m.texte}</li>
              ))}
            </ul>
          )}
          {motiver && (
            <textarea rows={3} autoFocus maxLength={1000} aria-label="Motif" value={motif.texte} onChange={(e) => setMotif({ ...motif, texte: e.target.value })}
              placeholder="Exemple : plans d'étude modifiés par le BET, surface augmentée à la demande du client"
              className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none" />
          )}
          {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
        </Modal>
      )}
    </Partie>
  );
}
