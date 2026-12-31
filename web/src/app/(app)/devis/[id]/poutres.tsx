"use client";

import { Fragment, useState } from "react";
import { FileUp, Plus, Trash2, X } from "lucide-react";
import { FENETRE } from "@/lib/saisie";
import { cn, filtrerDecimal, formatDH, lireNombre } from "@/lib/utils";
import { arrondir, prixPoutre } from "@/lib/calcul-devis";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { NomDalle } from "@/components/dalle";
import type { Poutre, PoutreLue } from "../types";

/** Saisie d'une poutre : les textes des cases, et les valeurs du fichier lu quand il y en a un. */
export type PoutreForm = { cle: string; nom: string; longueur: string; poids: string; sys: Record<number, { a: string; g: string }>; lue: PoutreLue | null };
/** Changement des poutres d'une dalle ; `types` : types d'ancrage à ajouter à la grille (lus dans un fichier). */
export type ModifierPoutres = (modif: (poutres: PoutreForm[]) => PoutreForm[], types?: number[]) => void;

const fr = (n: number) => (n ? String(n).replace(".", ",") : "");
const ent = (n: number, d = 0) => n.toLocaleString("fr-FR", { minimumFractionDigits: d, maximumFractionDigits: d });
const CELL = "h-8 w-full min-w-0 rounded-md border border-bordure-forte bg-white px-2 text-right font-display text-[13px] focus:border-marine focus:outline-none disabled:border-transparent disabled:bg-transparent";
const CELL_MODIF = "border-orange-texte bg-orange-fond/40";
let suivante = 0;
const cle = () => `p${++suivante}`;

const sysDe = (systemes: Poutre["systemes"]) => Object.fromEntries(systemes.map((s) => [s.torons, { a: fr(s.ancrages), g: fr(s.gaine) }]));
export const versPoutreForm = (p: Poutre): PoutreForm => ({ cle: cle(), nom: p.nom, longueur: fr(p.longueur), poids: fr(p.poids), sys: sysDe(p.systemes), lue: p.lue });
export const typesDesPoutres = (poutres: Poutre[]) => [...new Set(poutres.flatMap((p) => p.systemes.map((s) => s.torons)))].sort((a, b) => a - b);

/** Valeurs chiffrables d'une poutre saisie, pour les types de la grille. */
export const valeursPoutre = (p: PoutreForm, types: number[]) => ({
  poids: lireNombre(p.poids),
  systemes: types.map((t) => ({ torons: t, ancrages: lireNombre(p.sys[t]?.a ?? ""), gaine: lireNombre(p.sys[t]?.g ?? "") })),
});
export const prixPoutreForm = (p: PoutreForm, types: number[], coefficient: number) => { const v = valeursPoutre(p, types); return prixPoutre(v.systemes, v.poids, coefficient); };
/** Forme envoyée au serveur, qui relit les valeurs et recalcule les prix. */
export const corpsPoutre = (p: PoutreForm, types: number[]) => ({ nom: p.nom.trim(), longueur: lireNombre(p.longueur), lue: p.lue, ...valeursPoutre(p, types) });

/** Poutres d'une dalle reprises d'un fichier Excel : celle qui porte le même nom garde son fichier PTTotal lu, et les écarts sont signalés. */
export function fusionnerPoutres(anciennes: PoutreForm[], lues: Omit<Poutre, "lue" | "prix">[]): PoutreForm[] {
  return lues.map((l) => {
    const avant = anciennes.find((p) => p.nom.trim().toLowerCase() === l.nom.toLowerCase());
    const p = versPoutreForm({ ...l, prix: 0, lue: avant?.lue ?? null });
    return avant ? { ...p, cle: avant.cle } : p;
  });
}

/** Nombre de valeurs d'une poutre changées à la main par rapport à son fichier. */
export function ecartsFichier(p: PoutreForm, types: number[]) {
  if (!p.lue) return 0;
  const diff = (saisie: string | undefined, lue: number) => (Math.abs(lireNombre(saisie ?? "") - lue) > 0.0001 ? 1 : 0);
  return diff(p.poids, p.lue.poids) + types.reduce((n, t) => {
    const x = p.lue!.systemes.find((s) => s.torons === t);
    return n + diff(p.sys[t]?.a, x?.ancrages ?? 0) + diff(p.sys[t]?.g, x?.gaine ?? 0);
  }, 0);
}

/** Choix des types d'ancrage de la grille, communs à toutes les poutres. */
export function TypesPoutres({ types, existants, lecture, onChange }: { types: number[]; existants: number[]; lecture: boolean; onChange: (types: number[]) => void }) {
  const libres = existants.filter((t) => !types.includes(t));
  if (lecture || libres.length === 0) return null;
  return (
    <Select className="h-9 w-56" aria-label="Type d'ancrage à ajouter" value="" onChange={(e) => e.target.value && onChange([...types, Number(e.target.value)].sort((a, b) => a - b))}>
      <option value="">Ajouter un type d&apos;ancrage...</option>
      {libres.map((t) => <option key={t} value={t}>S{t}</option>)}
    </Select>
  );
}

/**
 * Les poutres d'une dalle : une ligne par poutre, son prix recalculé à la saisie. Un fichier PTTotal par poutre remplit sa ligne, qui reste
 * modifiable ; une valeur qui s'écarte du fichier est signalée. `devis` : poutres du devis validé, rappelées en pré-exécution.
 */
export function PoutresDalle({ dalle, poutres, types, coefficient, lecture, pttotal, onModifier, onRetirerType, devis, entete }: {
  dalle: { reference: string; emplacement: string }; poutres: PoutreForm[]; types: number[]; coefficient: number; lecture: boolean;
  /** Route qui lit un PTTotal (sans « /api »). */
  pttotal: string; onModifier: ModifierPoutres; onRetirerType?: (torons: number) => void; devis?: Poutre[];
  /** À droite du nom de la dalle : son montant, ses remarques. */
  entete?: React.ReactNode;
}) {
  const [erreur, setErreur] = useState("");
  const [lit, setLit] = useState("");
  const maj = (c: string, patch: Partial<PoutreForm>) => onModifier((ps) => ps.map((p) => (p.cle === c ? { ...p, ...patch } : p)));
  const majSys = (c: string, t: number, k: "a" | "g", v: string) => onModifier((ps) => ps.map((p) => (p.cle === c ? { ...p, sys: { ...p.sys, [t]: { a: p.sys[t]?.a ?? "", g: p.sys[t]?.g ?? "", [k]: filtrerDecimal(v) } } } : p)));

  async function lire(c: string, fichier: File) {
    setErreur(""); setLit(c);
    try {
      const corps = new FormData();
      corps.append("fichier", fichier);
      const res = await fetch(`/api${pttotal}`, { method: "POST", body: corps, credentials: "include", headers: { "X-Progix-Fenetre": FENETRE } });
      const r = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(r.message ?? (res.status === 403 ? "Vous n'avez pas le droit d'effectuer cette action." : "Lecture du fichier impossible."));
      const lue = r as PoutreLue;
      onModifier((ps) => ps.map((p) => (p.cle === c ? { ...p, poids: fr(lue.poids), sys: sysDe(lue.systemes), lue } : p)), lue.systemes.map((s) => s.torons));
    } catch (e) {
      setErreur(`${fichier.name} : ${e instanceof Error ? e.message : "lecture impossible."}`);
    } finally { setLit(""); }
  }

  const ajouter = () => onModifier((ps) => {
    let n = ps.length + 1;
    while (ps.some((p) => p.nom === `PPT N${n}`)) n++;
    return [...ps, { cle: cle(), nom: `PPT N${n}`, longueur: "", poids: "", sys: {}, lue: null }];
  });

  /** Sous une case : la valeur du fichier, puis celle du devis, quand la saisie s'en écarte. */
  const Rappel = ({ saisie, fichier, duDevis, d = 2 }: { saisie: string; fichier?: number; duDevis?: number; d?: number }) => {
    const diff = (v?: number) => v !== undefined && Math.abs(lireNombre(saisie) - v) > 0.0001;
    return (<>
      {diff(fichier) && <div className="mt-0.5 whitespace-nowrap text-right text-[10px] text-orange-texte">Fichier : {ent(fichier!, d)}</div>}
      {diff(duDevis) && <div className="mt-0.5 whitespace-nowrap text-right text-[10px] text-orange-texte">Devis : {ent(duDevis!, d)}</div>}
    </>);
  };
  const signale = (saisie: string, ...refs: (number | undefined)[]) => refs.some((v) => v !== undefined && Math.abs(lireNombre(saisie) - v) > 0.0001) && CELL_MODIF;

  return (
    <div data-dalle={dalle.reference} className="border-t border-bordure">
      <div className="flex flex-wrap items-center justify-between gap-3 bg-fond px-4 py-2.5">
        <NomDalle enLigne reference={dalle.reference} emplacement={dalle.emplacement} />
        <div className="flex flex-wrap items-center gap-3">{entete}</div>
      </div>
      {poutres.length === 0 ? <p className="px-4 py-3 text-[13px] text-secondaire">Aucune poutre sur cette dalle.</p> : (
        <div className="overflow-x-auto">
          <table className="w-full text-left text-[13px]">
            <thead className="text-[11px] text-secondaire">
              <tr className="border-t border-bordure">
                <th rowSpan={2} className="sticky left-0 z-10 bg-white px-4 py-1.5 font-semibold">Poutre</th>
                <th rowSpan={2} className="px-1 py-1.5 text-right font-semibold" title="Longueur indicative : elle n'entre pas dans le prix">Longueur m</th>
                {types.map((t) => (
                  <th key={t} colSpan={2} className="border-l border-bordure px-1 py-1 text-center font-semibold">
                    <span className="font-display text-texte">S{t}</span>
                    {!lecture && onRetirerType && <button type="button" onClick={() => onRetirerType(t)} aria-label={`Retirer le type d'ancrage S${t}`} className="ml-1 cursor-pointer align-middle text-attenue hover:text-rouge-texte"><X size={13} /></button>}
                  </th>
                ))}
                <th rowSpan={2} className="border-l border-bordure px-1 py-1.5 text-right font-semibold">Poids kg</th>
                <th rowSpan={2} className="px-2 py-1.5 text-right font-semibold" title="Poids divisé par la longueur">kg/ml</th>
                <th rowSpan={2} className="px-3 py-1.5 text-right font-semibold">Prix HT</th>
                {!lecture && <th rowSpan={2} className="px-3 py-1.5 font-semibold">Fichier</th>}
              </tr>
              <tr>
                {types.map((t) => (
                  <Fragment key={t}>
                    <th className="border-l border-bordure px-1 pb-1.5 text-right font-semibold">Ancr.</th>
                    <th className="px-1 pb-1.5 text-right font-semibold">Gaine m</th>
                  </Fragment>
                ))}
              </tr>
            </thead>
            <tbody>
              {poutres.map((p) => {
                const ref = devis?.find((x) => x.nom === p.nom);
                const prix = prixPoutreForm(p, types, coefficient);
                const long = lireNombre(p.longueur), poids = lireNombre(p.poids);
                const de = `poutre ${p.nom}, dalle ${dalle.reference}`;
                return (
                  <tr key={p.cle} data-poutre={p.nom} className="border-t border-bordure align-top">
                    <td className="sticky left-0 z-10 w-36 min-w-[120px] bg-white px-4 py-2">
                      <input className={cn(CELL, "text-left font-sans font-semibold")} disabled={lecture} maxLength={60} aria-label={`Nom de la ${de}`} value={p.nom} onChange={(e) => maj(p.cle, { nom: e.target.value })} />
                      {p.lue && <div className="mt-0.5 max-w-[130px] truncate text-[10px] text-secondaire" title={p.lue.fichier}>{p.lue.fichier}</div>}
                      {devis && !ref && <div className="mt-0.5 text-[10px] text-orange-texte">Hors devis</div>}
                    </td>
                    <td className="w-20 min-w-[76px] px-1 py-2"><input className={CELL} disabled={lecture} inputMode="decimal" aria-label={`Longueur, ${de}`} value={p.longueur} onChange={(e) => maj(p.cle, { longueur: filtrerDecimal(e.target.value) })} /></td>
                    {types.map((t) => {
                      const a = p.sys[t]?.a ?? "", g = p.sys[t]?.g ?? "";
                      const fa = p.lue ? p.lue.systemes.find((x) => x.torons === t)?.ancrages ?? 0 : undefined;
                      const fg = p.lue ? p.lue.systemes.find((x) => x.torons === t)?.gaine ?? 0 : undefined;
                      const da = ref ? ref.systemes.find((x) => x.torons === t)?.ancrages ?? 0 : undefined;
                      const dg = ref ? ref.systemes.find((x) => x.torons === t)?.gaine ?? 0 : undefined;
                      return (
                        <Fragment key={t}>
                          <td className="w-20 min-w-[66px] border-l border-bordure px-1 py-2"><input className={cn(CELL, signale(a, fa, da))} disabled={lecture} inputMode="decimal" aria-label={`Ancrages S${t}, ${de}`} value={a} onChange={(e) => majSys(p.cle, t, "a", e.target.value)} /><Rappel saisie={a} fichier={fa} duDevis={da} d={0} /></td>
                          <td className="w-24 min-w-[76px] px-1 py-2"><input className={cn(CELL, signale(g, fg, dg))} disabled={lecture} inputMode="decimal" aria-label={`Gaine S${t}, ${de}`} value={g} onChange={(e) => majSys(p.cle, t, "g", e.target.value)} /><Rappel saisie={g} fichier={fg} duDevis={dg} /></td>
                        </Fragment>
                      );
                    })}
                    <td className="w-24 min-w-[86px] border-l border-bordure px-1 py-2"><input className={cn(CELL, signale(p.poids, p.lue?.poids, ref?.poids))} disabled={lecture} inputMode="decimal" aria-label={`Poids, ${de}`} value={p.poids} onChange={(e) => maj(p.cle, { poids: filtrerDecimal(e.target.value) })} /><Rappel saisie={p.poids} fichier={p.lue?.poids} duDevis={ref?.poids} /></td>
                    <td className="whitespace-nowrap px-2 py-3 text-right font-display text-secondaire">{long > 0 && poids > 0 ? ent(arrondir(poids / long), 2) : ""}</td>
                    <td className="whitespace-nowrap px-3 py-3 text-right font-display font-bold">
                      {formatDH(prix)}
                      {ref && Math.abs(ref.prix - prix) > 0.0001 && <div className="text-[10px] font-normal text-orange-texte">Devis : {formatDH(ref.prix)}</div>}
                    </td>
                    {!lecture && (
                      <td className="whitespace-nowrap px-3 py-2">
                        <label className={cn("relative inline-flex h-8 cursor-pointer items-center gap-1.5 rounded-lg border border-bordure-forte bg-white px-2.5 text-[12px] font-semibold hover:bg-fond focus-within:border-marine", lit && "pointer-events-none opacity-60")}>
                          <FileUp size={13} aria-hidden />{lit === p.cle ? "Lecture..." : "PTTotal"}
                          <input type="file" className="sr-only" accept=".rtf,.doc,.txt" aria-label={`Fichier PTTotal, ${de}`}
                            onChange={(e) => { const x = e.target.files?.[0]; e.target.value = ""; if (x) void lire(p.cle, x); }} />
                        </label>
                        <Button variant="ghost" size="icon" className="ml-1 align-middle" aria-label={`Retirer la ${de}`} onClick={() => onModifier((ps) => ps.filter((x) => x.cle !== p.cle))}><Trash2 size={14} /></Button>
                      </td>
                    )}
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {erreur && <div role="alert" className="mx-4 mb-2 rounded-lg bg-rouge-fond px-3 py-2 text-[13px] text-rouge-texte">{erreur}</div>}
      {!lecture && <div className="px-4 py-2.5"><Button size="sm" variant="outline" onClick={ajouter} aria-label={`Ajouter une poutre, dalle ${dalle.reference}`}><Plus size={14} />Ajouter une poutre</Button></div>}
    </div>
  );
}
