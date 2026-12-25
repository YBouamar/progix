"use client";

import { Fragment, useCallback, useEffect, useState } from "react";
import { CircleAlert, MessageSquarePlus } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDateHeure, formatDH, formatNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { Partie } from "@/components/ui/partie";
import { aReprendre } from "../../devis/[id]/fichiers-adapt";
import { type ChiffrageAdapt, FichierAdapt, FichiersEnAttente, MessagesImport, useImportAdapt, ZoneDepot } from "../../devis/[id]/import-adapt";
import { ecartSurfaceAdapt } from "./adapt";
import { IconeRemarques, RemarquesCompactes, useRemarquesDalles } from "./remarques-dalles";

type Mesure = { surface: number; ratioActif: number; torons: number; prixM2: number; montantHT: number };
type Motif = { le: string; par: string; texte: string; valeurDevis: number; valeurPreExecution: number };
type Ecart = {
  id: string; dalleId: string | null; nature: "prix" | "torons" | "surface"; natureLabel: string; source: string; sourceLabel: string;
  valeurDevis: number; valeurPreExecution: number; ecart: number; hausse: boolean; justifie: boolean; aSignaler: boolean; detecteLe: string; motifs: Motif[];
};
type Ligne = { dalleId: string; reference: string; emplacement: string; devis: Mesure | null; preExecution: Mesure | null; ecart: Mesure | null; hausse: boolean; ecarts: Ecart[] };
type Comparaison =
  | { disponible: false }
  | {
    disponible: true; devis: { id: string; numero: string; version: number }; preExecution: { etat: string } | null; peutMotiver: boolean; hausses: number;
    dalles: Ligne[]; total: { devis: Mesure; preExecution: Mesure; ecart: Mesure; hausse: boolean; ecarts: Ecart[] } | null; historique: Ecart[];
  };

/** Écart signé, dans la seule convention de l'onglet : devis moins pré-exécution (décidé le 2026-12-11). */
export const signeEcart = (n: number, f: (v: number) => string) => (n > 0 ? "+ " : n < 0 ? "− " : "") + f(Math.abs(n));
const valeur = (nature: Ecart["nature"], v: number) => (nature === "prix" ? formatDH(v) : nature === "surface" ? `${formatNombre(v)} m²` : String(v));

const GRANDEURS: { cle: keyof Mesure; titre: string; format: (v: number) => string }[] = [
  { cle: "surface", titre: "Surface", format: (v) => `${formatNombre(v)} m²` },
  { cle: "ratioActif", titre: "Ratio actif", format: (v) => `${formatNombre(v)} kg/m²` },
  { cle: "torons", titre: "Torons", format: (v) => String(v) },
  { cle: "prixM2", titre: "Prix au m²", format: formatDH },
  { cle: "montantHT", titre: "Montant HT", format: formatDH },
];
const nul = (v: number) => Math.abs(v) < 0.005;
const sansEcart = (m: Mesure | null) => !!m && GRANDEURS.every((g) => nul(m[g.cle]));
const s = (n: number) => (n > 1 ? "s" : "");

/** Une grandeur : l'écart en premier, puis les deux valeurs comparées. `repris` : la valeur n'est encore qu'une copie du devis. */
function Cellule({ g, devis, pre, ecart, repris, fort }: { g: (typeof GRANDEURS)[number]; devis: Mesure | null; pre: Mesure | null; ecart: Mesure | null; repris: boolean; fort?: boolean }) {
  const v = ecart?.[g.cle] ?? 0;
  const prix = g.cle === "montantHT" || g.cle === "prixM2";
  return (
    <td className="whitespace-nowrap px-1.5 py-2.5 text-right align-top">
      <div>
        <div className={cn("font-display font-bold", prix && "text-[14px]", !ecart || nul(v) ? "font-semibold text-attenue" : prix ? (v < 0 ? "text-rouge-texte" : "text-vert-texte") : "text-orange-texte", fort && "text-[14px]")}>
          {!ecart ? "" : !nul(v) ? signeEcart(v, g.format) : repris ? "Repris du devis" : "Aucun écart"}
        </div>
        <div className="text-[11.5px] text-secondaire">Devis {devis ? g.format(devis[g.cle]) : "absent"}</div>
        <div className="text-[11.5px] text-secondaire">Pré-exéc. {pre ? g.format(pre[g.cle]) : "absente"}</div>
      </div>
    </td>
  );
}

/**
 * Fichiers ADAPT de la pré-exécution et écarts avec le devis validé, une ligne par dalle : dépôt des exports, ce qui y est lu, puis surface,
 * ratio actif, torons, prix au m² et montant face au devis. Une dalle plus chère est mise en rouge et signalée jusqu'à ce qu'un motif l'explique.
 * Les fichiers restent utilisables sans la comparaison. Reste monté quand une autre étape est affichée : les fichiers en attente ne se perdent pas.
 */
export function FichiersEtEcarts({ visible, chiffrage, lecture, lectureSeule, valide, modifie, occupe, cle, onGenerer, onSaisir, onImporte, onDalles }: {
  visible: boolean; chiffrage: ChiffrageAdapt;
  /** Pré-exécution non modifiable ; `lectureSeule` : projet supprimé. */
  lecture: boolean; lectureSeule?: boolean; valide: boolean; modifie: boolean; occupe: boolean;
  /** Change à chaque enregistrement : la comparaison est relue. */
  cle: unknown;
  onGenerer: () => void; onSaisir: () => void; onImporte: (dalles: string[]) => void;
  /** Dalles que le panneau affiche (aucune quand il est masqué), null quand il disparaît. */
  onDalles?: (ids: string[] | null) => void;
}) {
  const [c, setC] = useState<Comparaison | null>(null);
  const [indisponible, setIndisponible] = useState(false);
  const [erreur, setErreur] = useState("");
  const [motif, setMotif] = useState<{ ecart: Ecart; libelle: string; texte: string } | null>(null);
  const [enregistrement, setEnregistrement] = useState(false);
  const projetId = chiffrage.projetId;
  const base = `/pre-execution/projet/${projetId}/comparaison`;

  const imp = useImportAdapt({ devis: chiffrage, phase: "pre_execution", modifiable: !lecture, onImporte });
  const remarques = useRemarquesDalles(projetId, "pre_execution");
  const charger = useCallback(() => {
    api<Comparaison>(base).then((r) => { setC(r); setIndisponible(false); }).catch(() => { setC(null); setIndisponible(true); });
  }, [base]);
  useEffect(() => { charger(); }, [charger, cle]);

  // Les dalles que seule la comparaison connaît (ajoutées après la validation de la pré-exécution).
  const enPlus = (c?.disponible && c.preExecution ? c.dalles : []).filter((x) => (x.devis || x.preExecution) && !chiffrage.lignes.some((l) => l.dalleId === x.dalleId));
  const affichees = visible ? [...chiffrage.lignes.map((l) => l.dalleId), ...enPlus.map((x) => x.dalleId)].join() : "";
  useEffect(() => { onDalles?.(affichees ? affichees.split(",") : []); }, [affichees, onDalles]);
  useEffect(() => () => onDalles?.(null), [onDalles]);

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
  // Les dalles du chiffrage, puis celles que seule la comparaison connaît (ajoutées après la validation de la pré-exécution).
  const rangs = [
    ...imp.lignes.map(({ l, d }) => ({ id: l.dalleId, reference: l.reference, emplacement: l.emplacement, l: l as ChiffrageAdapt["lignes"][number] | null, a: jeu(d), retiree: !!dalles && !d, c: cmp?.dalles.find((x) => x.dalleId === l.dalleId) ?? null })),
    ...enPlus.map((x) => ({ id: x.dalleId, reference: x.reference, emplacement: x.emplacement, l: null, a: null, retiree: false, c: x })),
  ].map((r) => ({ ...r, repris: !!dalles && !r.a?.fichierPt && !r.a?.fichierRebar && sansEcart(r.c?.ecart ?? null) }));
  const lusNb = rangs.reduce((n, r) => n + (r.a?.fichierPt ? 1 : 0) + (r.a?.fichierRebar ? 1 : 0), 0);
  const sansPt = imp.lignes.filter(({ d }) => !jeu(d)?.fichierPt).length;
  const reprise = imp.lignes.some(({ l, d }) => aReprendre(l, jeu(d)));
  const attendent = rangs.filter((r) => r.repris).length;
  const comparees = rangs.filter((r) => r.c?.ecart);
  const totalRepris = comparees.length > 0 && comparees.every((r) => r.repris);
  const motiver = !!cmp?.peutMotiver && !lectureSeule;
  const nbRemarques = remarques?.remarques.filter((x) => rangs.some((r) => r.id === x.dalleId)).length ?? 0;
  const cheres = cmp?.dalles.filter((d) => d.hausse) ?? [];
  const partielles = !!cmp && cmp.dalles.some((d) => !d.ecart);

  const boutonsEcarts = (ecarts: Ecart[], libelle: string) => (
    <div className="flex flex-wrap gap-1.5 max-md:justify-end">
      {ecarts.map((e) => (
        <button key={e.id} type="button" disabled={!motiver && e.motifs.length === 0} onClick={() => { setErreur(""); setMotif({ ecart: e, libelle, texte: "" }); }}
          title={e.motifs[0] ? `Motif de ${e.motifs[0].par} le ${formatDateHeure(e.motifs[0].le)} : ${e.motifs[0].texte}` : motiver ? "Ajouter un motif" : undefined}
          className={cn("inline-flex cursor-pointer items-center gap-1 rounded-lg px-2 py-0.5 text-left text-[11.5px] leading-tight font-semibold hover:underline disabled:cursor-default disabled:no-underline",
            e.aSignaler ? "bg-rouge-fond text-rouge-texte" : e.justifie ? "bg-vert-fond text-vert-texte" : "bg-neutre-fond text-neutre-texte")}>
          {e.nature === "prix" ? "Montant" : e.nature === "torons" ? "Torons" : "Surface"}{e.justifie ? " : motivé" : e.aSignaler ? " : sans motif" : ""}
          {!e.justifie && motiver && <MessageSquarePlus size={12} className="shrink-0" aria-hidden />}
        </button>
      ))}
    </div>
  );

  return (
    <Partie code="preexecution/ecarts" titre="Fichiers ADAPT et écarts avec le devis" className={cn(cheres.length > 0 && "border-rouge-vif/60")}
      badges={<>
        {cheres.length > 0 && <Badge ton="rouge">{cheres.length} dalle{s(cheres.length)} plus chère{s(cheres.length)}</Badge>}
        {!!dalles && lusNb === 0 && <Badge ton="orange">Aucun fichier lu</Badge>}
        {cmp && <Badge ton="violet">Écart = devis moins pré-exécution</Badge>}
        {nbRemarques > 0 && <Badge ton="orange">{nbRemarques} remarque{s(nbRemarques)}</Badge>}
      </>}>
      <div className="space-y-3 px-4 pb-4 md:px-6">
        {valide && <div role="status" className="rounded-lg bg-fond px-4 py-3 text-[13px] text-secondaire">La pré-exécution est validée : rouvrez-la pour déposer de nouveaux exports ADAPT.</div>}
        <ZoneDepot imp={imp} compacte={lusNb > 0} />
        {!dalles && !imp.erreur && <div role="status" className="text-[13px] text-secondaire">Chargement des fichiers des dalles...</div>}
        <MessagesImport imp={imp} />
        <FichiersEnAttente imp={imp} />
        {indisponible && <div role="alert" className="rounded-lg bg-orange-fond px-4 py-2.5 text-[13px] text-orange-texte">Comparaison avec le devis indisponible.</div>}
        {cheres.length > 0 && (
          <div role="alert" className="flex items-start gap-2 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">
            <CircleAlert size={18} className="mt-px shrink-0" aria-hidden />
            <div>
              <span className="font-bold">{cheres.length === 1 ? "Une dalle est plus chère que le devis" : `${cheres.length} dalles sont plus chères que le devis`} : </span>
              {cheres.map((d) => `${d.reference} (${signeEcart(d.ecart!.montantHT, formatDH)})`).join(", ")}.
              {cmp!.hausses > 0 && <div className="mt-0.5">{cmp!.hausses} hausse{s(cmp!.hausses)} de prix sans motif : le chef de projet et le directeur sont avertis tant qu&apos;aucun motif ne l&apos;explique.</div>}
            </div>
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
              <th className="px-3 py-2 font-semibold md:pl-4">Dalle</th>
              <th className="px-2 py-2 font-semibold">Fichiers ADAPT</th>
              <th className="px-2 py-2 font-semibold">Lu dans les fichiers</th>
              {cmp && <>
                {GRANDEURS.map((g) => <th key={g.cle} className="px-1.5 py-2 text-right font-semibold">{g.titre}</th>)}
                <th className="px-2 py-2 font-semibold">Motifs</th>
              </>}
            </tr>
          </thead>
          <tbody>
            {rangs.map((r) => {
              const { a, l } = r;
              const ecartSurface = a && l && l.surface > 0 ? ecartSurfaceAdapt(a, l.surface) : 0;
              const d = r.c;
              const horsDevis = d && !d.devis;
              const commentee = !!remarques?.remarques.some((x) => x.dalleId === r.id);
              const fond = d?.hausse && "bg-rouge-fond/50 shadow-[inset_4px_0_0_var(--color-rouge-vif)]";
              return (
                <Fragment key={r.id}>
                <tr data-plus-chere={d?.hausse || undefined} className={cn("border-t border-bordure", fond, commentee && "max-md:!border-b-0 max-md:!pb-1")}>
                  <td className="whitespace-nowrap px-3 py-2.5 align-top md:pl-4">
                    <div className="font-display font-bold text-marine">{r.reference}</div>
                    <div className="flex items-center gap-1.5 text-[12px] text-secondaire max-md:font-normal">{r.emplacement}<IconeRemarques dalleId={r.id} reference={r.reference} emplacement={r.emplacement} niveau={remarques} /></div>
                    {d?.hausse && <Badge ton="rouge" className="mt-1 md:max-w-[120px] md:whitespace-normal md:rounded-lg md:leading-tight">Plus chère que le devis</Badge>}
                    {horsDevis && <Badge ton="orange" className="mt-1">Hors devis</Badge>}
                    {r.retiree && <Badge className="mt-1">Dalle retirée</Badge>}
                  </td>
                  <td className="px-2 py-2.5 align-top">
                    {!l ? <span className="text-[12px] text-attenue">Ajoutée après la validation</span>
                      : !dalles ? <span className="text-[12px] text-attenue">{imp.erreur ? "Indisponibles" : "Chargement..."}</span>
                      : r.retiree ? null : (
                        <div className="min-w-0 max-w-[230px] space-y-2 text-[12px] md:w-[136px]">
                          {(["pt", "rebar"] as const).map((genre) => (
                            <div key={genre} className="min-w-0">
                              <div className="text-[11px] font-semibold text-attenue">{genre === "pt" ? "PTTotal" : "RebarTotal"}</div>
                              <FichierAdapt imp={imp} a={a} genre={genre} dalleId={r.id} reference={r.reference} empile />
                            </div>
                          ))}
                        </div>
                      )}
                  </td>
                  <td className="px-2 py-2.5 align-top text-[12px]">
                    {a && (a.fichierPt || a.fichierRebar) && (
                      <div className="space-y-0.5 md:w-[96px]">
                        {a.fichierPt && a.systemes.map((x) => <div key={x.torons}>S{x.torons} : {x.ancrages} ancr., <span className="whitespace-nowrap">{formatNombre(x.gaine)} m</span></div>)}
                        {a.fichierPt && !cmp && <div>Ratio actif : {formatNombre(a.ratioActif)}</div>}
                        {a.fichierRebar && <div>Ratio passif : {formatNombre(a.ratioPassif)}</div>}
                        {ecartSurface !== 0 && <div className="text-orange-texte">Surface du fichier : {formatNombre(a.surfacePlancher)} m², écart de {formatNombre(Math.abs(ecartSurface))}</div>}
                        {l && !valide && aReprendre(l, a) && <div className="font-semibold text-orange-texte">Pas encore repris au chiffrage</div>}
                      </div>
                    )}
                  </td>
                  {cmp && <>
                    {GRANDEURS.map((g) => d ? <Cellule key={g.cle} g={g} devis={d.devis} pre={d.preExecution} ecart={d.ecart} repris={r.repris} /> : <td key={g.cle} />)}
                    <td className="px-2 py-2.5 align-top md:min-w-[108px]">{!d ? null : d.ecarts.length > 0 ? boutonsEcarts(d.ecarts, r.reference) : d.ecart ? <span className="text-[12px] text-attenue">Rien à motiver</span> : null}</td>
                  </>}
                </tr>
                {commentee && (
                  <tr className={cn(fond, "max-md:!pt-0")}>
                    <td colSpan={cmp ? GRANDEURS.length + 4 : 3} className="px-3 pb-2.5 md:pl-4">
                      {/* Largeur nulle puis étirée : un long texte n'élargit pas les colonnes. */}
                      <div className="w-0 min-w-full"><RemarquesCompactes dalleId={r.id} reference={r.reference} emplacement={r.emplacement} niveau={remarques} /></div>
                    </td>
                  </tr>
                )}
                </Fragment>
              );
            })}
          </tbody>
          {cmp?.total && (
            <tfoot>
              <tr className={cn("border-t-2 border-bordure-forte", cmp.total.hausse ? "bg-rouge-fond" : "bg-fond")}>
                <td data-label="" className="px-3 py-2.5 align-top font-bold max-md:!block max-md:!text-left md:pl-4">{partielles ? "Total des dalles comparées" : "Total du projet"}</td>
                <td className="px-2 py-2.5 align-top text-[12px] text-secondaire">{dalles ? `${lusNb} fichier${s(lusNb)} lu${s(lusNb)} sur ${chiffrage.lignes.length * 2}` : null}</td>
                <td className="max-md:!hidden" />
                {GRANDEURS.map((g) => <Cellule key={g.cle} g={g} devis={cmp.total!.devis} pre={cmp.total!.preExecution} ecart={cmp.total!.ecart} repris={totalRepris} fort />)}
                <td className="px-2 py-2.5 align-top md:min-w-[108px]">{cmp.total.ecarts.length > 0 && boutonsEcarts(cmp.total.ecarts, "Total du projet")}</td>
              </tr>
            </tfoot>
          )}
        </table>
      </div>

      <div className="space-y-1.5 border-t border-bordure px-4 py-3 text-[12px] text-secondaire md:px-6">
        {cmp && <p>Devis validé {cmp.devis.numero} v{cmp.devis.version} face à la pré-exécution enregistrée. Un montant négatif, en rouge : la pré-exécution coûte plus cher que le devis.</p>}
        <p>
          La surface du PTTotal, arrondie au m², devient celle de la pré-exécution ; la dalle du projet garde la sienne.
          Un type d&apos;ancrage absent de la liste ({chiffrage.typesAncrage.map((t) => `S${t}`).join(", ")}) refuse le fichier et dit pourquoi.
        </p>
        {cmp && (
          <p>
            Torons : tendons × torons du type d&apos;ancrage (un tendon par ancrage, deux ancrages par tendon sur une dalle dont les ancrages sont doublés).
            Total : ratio actif pondéré par la surface, prix moyen au m².
            {partielles && " Une dalle absente du devis ou de la pré-exécution n'entre pas dans le total."}
          </p>
        )}
      </div>
      {cmp && cmp.historique.length > 0 && (
        <details className="border-t border-bordure px-4 py-3 text-[12px] md:px-6">
          <summary className="cursor-pointer font-semibold text-secondaire">Anciens motifs ({cmp.historique.length})</summary>
          <ul className="mt-2 space-y-1 text-secondaire">
            {cmp.historique.flatMap((e) => e.motifs.map((m, i) => (
              <li key={`${e.id}-${i}`}>
                {formatDateHeure(m.le)} · {m.par} · {e.dalleId ? cmp.dalles.find((d) => d.dalleId === e.dalleId)?.reference ?? "Dalle retirée" : "Total du projet"} · {e.natureLabel} ({e.sourceLabel.toLowerCase()}) : {m.texte}
              </li>
            )))}
          </ul>
        </details>
      )}

      {!lecture && (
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
