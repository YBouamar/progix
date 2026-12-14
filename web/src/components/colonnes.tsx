"use client";

import { useEffect, useState } from "react";
import { api } from "@/lib/api";
import { cn } from "@/lib/utils";

/** Une colonne de travail : un état, ses éléments (les premiers seulement) et leur nombre total. */
export type Colonne<T> = { cle: string; titre: string; aide?: string; couleur: string; items: T[] | null; total: number };

const CLE_VUE = "progix-vue-";

/** Choix entre la vue en colonnes et la liste, gardé par page sur l'appareil. */
export function useVue(page: string): ["colonnes" | "liste", (v: "colonnes" | "liste") => void] {
  const [vue, setVue] = useState<"colonnes" | "liste">("colonnes");
  useEffect(() => { try { if (localStorage.getItem(CLE_VUE + page) === "liste") setVue("liste"); } catch { /* stockage indisponible */ } }, [page]);
  const choisir = (v: "colonnes" | "liste") => { setVue(v); try { localStorage.setItem(CLE_VUE + page, v); } catch { /* idem */ } };
  return [vue, choisir];
}

export function ChoixVue({ vue, onChange, libelles = ["Colonnes", "Liste"] }: { vue: "colonnes" | "liste"; onChange: (v: "colonnes" | "liste") => void; libelles?: [string, string] }) {
  return (
    <div role="group" aria-label="Affichage" className="flex overflow-hidden rounded-lg border border-bordure-forte bg-white">
      {([["colonnes", libelles[0]], ["liste", libelles[1]]] as const).map(([v, label]) => (
        <button key={v} type="button" aria-pressed={vue === v} onClick={() => onChange(v)}
          className={cn("min-h-10 cursor-pointer px-3.5 text-[13px] font-semibold", vue === v ? "bg-marine text-white" : "text-texte hover:bg-fond")}>
          {label}
        </button>
      ))}
    </div>
  );
}

/**
 * Charge une page de chaque état d'une liste paginée (même filtres, un état par appel).
 * `cle` relance le chargement (filtres, mise à jour en direct).
 */
export function useColonnesApi<T>(chemin: string, etats: string[], params: Record<string, string>, cle: unknown, actif: boolean) {
  const [donnees, setDonnees] = useState<Record<string, { items: T[]; total: number }>>({});
  const [erreur, setErreur] = useState("");
  const sig = JSON.stringify(params);
  const etatsSig = etats.join(",");
  useEffect(() => {
    if (!actif) return;
    let vivant = true;
    Promise.all(etatsSig.split(",").map((etat) => {
      const p = new URLSearchParams({ ...JSON.parse(sig), etat, page: "1" });
      return api<{ items: T[]; total: number }>(`${chemin}?${p}`).then((r) => [etat, { items: r.items, total: r.total }] as const);
    })).then((r) => { if (vivant) { setDonnees(Object.fromEntries(r)); setErreur(""); } })
      .catch(() => { if (vivant) setErreur("Chargement impossible."); });
    return () => { vivant = false; };
  }, [chemin, etatsSig, sig, cle, actif]);
  return { donnees, erreur };
}

/** Tableau de travail en colonnes : une colonne par état, une carte par élément. */
export function Colonnes<T>({ colonnes, carte, onVoirTout }: {
  colonnes: Colonne<T>[]; carte: (item: T) => React.ReactNode; onVoirTout?: (cle: string) => void;
}) {
  return (
    <div className="grid gap-3 overflow-x-auto pb-2" style={{ gridTemplateColumns: `repeat(${colonnes.length}, minmax(190px, 1fr))` }}>
      {colonnes.map((c) => (
        <section key={c.cle} aria-label={c.titre} className="flex min-w-0 flex-col gap-2 rounded-xl bg-[#eceef4] p-2.5">
          <h2 className="flex items-baseline justify-between gap-2 px-1 pt-0.5 text-[14px] font-semibold">
            <span className="flex items-center gap-2"><span aria-hidden className="h-2 w-2 shrink-0 rounded-full" style={{ background: c.couleur }} />{c.titre}</span>
            <span className="font-display text-secondaire">{c.items ? c.total : ""}</span>
          </h2>
          {c.aide && <p className="px-1 text-[12px] leading-snug text-secondaire">{c.aide}</p>}
          {!c.items ? <div className="attente h-24" /> : c.items.length === 0 ? (
            <p className="rounded-lg border border-dashed border-bordure-forte px-3 py-4 text-center text-[13px] text-attenue">Rien ici</p>
          ) : c.items.map((i) => carte(i))}
          {c.items && c.total > c.items.length && onVoirTout && (
            <button type="button" onClick={() => onVoirTout(c.cle)} className="cursor-pointer rounded-lg px-2 py-2 text-[13px] font-semibold text-marine hover:bg-white">
              Voir les {c.total}
            </button>
          )}
        </section>
      ))}
    </div>
  );
}

/** Carte d'un tableau en colonnes : un bouton qui ouvre la fiche. */
/** `style` reçoit notamment le liseré de la société du projet (`lisere(...)` de lib/themes-entite). */
export function Carte({ onClick, children, alerte, style }: { onClick: () => void; children: React.ReactNode; alerte?: boolean; style?: React.CSSProperties }) {
  return (
    <button type="button" onClick={onClick} style={style}
      className={cn("flex w-full cursor-pointer flex-col gap-1 rounded-[10px] border bg-white px-3 py-2.5 text-left transition-colors hover:border-marine",
        alerte ? "border-rouge-vif/40" : "border-bordure")}>
      {children}
    </button>
  );
}
