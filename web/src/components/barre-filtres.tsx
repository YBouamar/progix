"use client";

import { useCallback, useEffect, useId, useMemo, useState } from "react";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { ChevronDown, Filter, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { cn, dansIntervalle, filtrerDecimal, formatDate, lireNombre } from "@/lib/utils";

/**
 * Filtres des pages de liste (décidé le 2026-12-17) : un filtre par colonne affichée, adapté à son type.
 * - texte : « contient » ; liste fermée : choix multiple ; date : période du / au ; nombre et montant : minimum / maximum ; oui / non.
 * Les valeurs vivent dans l'adresse de la page : un lien partagé ou un retour arrière garde les filtres.
 * Clés de l'adresse : `cle` (texte, choix séparés par des virgules, « oui » ou « non »), `cleDu` et `cleAu` (dates), `cleMin` et `cleMax` (nombres).
 * Une liste paginée par le serveur passe ces mêmes clés à l'API ; une liste chargée en entier se filtre avec `filtrerLignes`.
 */
export type TypeFiltre = "texte" | "choix" | "date" | "nombre" | "booleen";
export type OptionFiltre = { valeur: string; libelle: string };
export type ColonneFiltre<T = never> = {
  cle: string;
  libelle: string;
  type: TypeFiltre;
  /** Valeurs proposées d'une liste fermée. */
  options?: OptionFiltre[];
  /** Lecture de la valeur sur une ligne, pour le filtrage sur le client. Une liste de valeurs est acceptée pour un choix. */
  valeur?: (ligne: T) => unknown;
};

/** Clés de l'adresse occupées par une colonne. */
function clesDe(c: { cle: string; type: TypeFiltre }) {
  if (c.type === "date") return [`${c.cle}Du`, `${c.cle}Au`];
  if (c.type === "nombre") return [`${c.cle}Min`, `${c.cle}Max`];
  return [c.cle];
}

const sansAccent = (s: string) => s.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();

/** Options distinctes d'une liste fermée, tirées des lignes chargées (triées par libellé). */
export function optionsDepuis<T>(lignes: T[] | null | undefined, lire: (l: T) => string | null | undefined, libelle?: (l: T) => string | null | undefined): OptionFiltre[] {
  const vues = new Map<string, string>();
  for (const l of lignes ?? []) {
    const v = lire(l);
    if (v === null || v === undefined || v === "" || vues.has(v)) continue;
    vues.set(v, (libelle ? libelle(l) : null) || v);
  }
  return [...vues].map(([valeur, lib]) => ({ valeur, libelle: lib })).sort((a, b) => a.libelle.localeCompare(b.libelle, "fr"));
}

/** Options « code, libellé » depuis un dictionnaire ou une liste de paires. */
export function optionsDe(source: Record<string, string> | { code: string; libelle?: string; label?: string }[]): OptionFiltre[] {
  if (Array.isArray(source)) return source.map((s) => ({ valeur: s.code, libelle: s.libelle ?? s.label ?? s.code }));
  return Object.entries(source).map(([valeur, libelle]) => ({ valeur, libelle }));
}

export type Filtres<T = never> = {
  colonnes: ColonneFiltre<T>[];
  /** Valeur brute d'une clé de l'adresse (chaîne vide si absente). */
  lire: (cle: string) => string;
  modifier: (changements: Record<string, string>) => void;
  effacer: () => void;
  /** Nombre de colonnes filtrées. */
  nbActifs: number;
  /** Chaîne stable des filtres actifs (forme d'une adresse). */
  signature: string;
  /** Ajoute les filtres actifs à des paramètres d'appel de l'API ; ne change qu'avec les filtres, à mettre dans les dépendances d'un chargement. */
  versApi: (p: URLSearchParams) => URLSearchParams;
};

/**
 * Filtres gardés dans l'adresse. `auChangement` est appelé à chaque modification (retour à la première page d'une liste paginée).
 * La page qui l'utilise doit être enveloppée dans un `<Suspense>` (lecture de l'adresse côté client).
 */
export function useFiltres<T = never>(colonnes: ColonneFiltre<T>[], auChangement?: () => void): Filtres<T> {
  const adresse = useSearchParams();
  const router = useRouter();
  const chemin = usePathname();
  const cles = useMemo(() => colonnes.flatMap(clesDe), [colonnes]);
  const signature = useMemo(() => {
    const p = new URLSearchParams();
    for (const k of cles) { const v = adresse.get(k); if (v) p.set(k, v); }
    return p.toString();
  }, [cles, adresse]);
  const lire = useCallback((cle: string) => adresse.get(cle) ?? "", [adresse]);

  const modifier = useCallback((changements: Record<string, string>) => {
    const p = new URLSearchParams(window.location.search);
    for (const [k, v] of Object.entries(changements)) { if (v) p.set(k, v); else p.delete(k); }
    const s = p.toString();
    router.replace(s ? `${chemin}?${s}` : chemin, { scroll: false });
    auChangement?.();
  }, [router, chemin, auChangement]);

  const effacer = useCallback(() => modifier(Object.fromEntries(cles.map((k) => [k, ""]))), [modifier, cles]);
  const nbActifs = colonnes.filter((c) => clesDe(c).some((k) => adresse.get(k))).length;
  // Dépend de la seule signature : un chargement qui l'utilise ne se relance que si un filtre change.
  const versApi = useCallback((p: URLSearchParams) => {
    // Nombres saisis à la française (virgule) : l'API les lit avec un point.
    for (const [k, v] of new URLSearchParams(signature)) p.set(k, /(Min|Max)$/.test(k) ? v.replace(/\s/g, "").replace(",", ".") : v);
    return p;
  }, [signature]);

  return { colonnes, lire, modifier, effacer, nbActifs, signature, versApi };
}

/** Filtrage sur le client d'une liste chargée en entier, d'après les colonnes qui savent lire leur valeur. */
export function filtrerLignes<T>(lignes: T[] | null | undefined, f: Filtres<T>): T[] {
  if (!lignes) return [];
  const actives = f.colonnes.filter((c) => c.valeur && clesDe(c).some((k) => f.lire(k)));
  if (actives.length === 0) return lignes;
  return lignes.filter((l) => actives.every((c) => correspond(c.valeur!(l), c, f.lire)));
}

function correspond(v: unknown, c: ColonneFiltre<never>, lire: (k: string) => string) {
  switch (c.type) {
    case "texte": {
      const cherche = sansAccent(lire(c.cle).trim());
      const texte = Array.isArray(v) ? v.join(" ") : v === null || v === undefined ? "" : String(v);
      return sansAccent(texte).includes(cherche);
    }
    case "choix": {
      const choisis = lire(c.cle).split(",");
      const valeurs = (Array.isArray(v) ? v : [v]).map((x) => (x === null || x === undefined ? "" : String(x)));
      return valeurs.some((x) => choisis.includes(x));
    }
    case "date": return dansIntervalle(v as string | null | undefined, lire(`${c.cle}Du`), lire(`${c.cle}Au`));
    case "nombre": {
      if (v === null || v === undefined || v === "") return false;
      const n = Number(v);
      const min = lire(`${c.cle}Min`), max = lire(`${c.cle}Max`);
      return (!min || n >= lireNombre(min)) && (!max || n <= lireNombre(max));
    }
    case "booleen": return lire(c.cle) === "oui" ? !!v : !v;
  }
}

/** Libellé court d'un filtre actif, pour sa puce. */
function resume(c: ColonneFiltre<never>, lire: (k: string) => string) {
  switch (c.type) {
    case "texte": return `contient « ${lire(c.cle)} »`;
    case "choix": return lire(c.cle).split(",").map((v) => c.options?.find((o) => o.valeur === v)?.libelle ?? v).join(", ");
    case "booleen": return lire(c.cle) === "oui" ? "oui" : "non";
    case "date": {
      const du = lire(`${c.cle}Du`), au = lire(`${c.cle}Au`);
      return du && au ? `du ${formatDate(du)} au ${formatDate(au)}` : du ? `depuis le ${formatDate(du)}` : `jusqu'au ${formatDate(au)}`;
    }
    case "nombre": {
      const min = lire(`${c.cle}Min`), max = lire(`${c.cle}Max`);
      return min && max ? `de ${min} à ${max}` : min ? `au moins ${min}` : `au plus ${max}`;
    }
  }
}

/**
 * Barre de filtres : bouton « Filtres » (panneau sous la barre sur ordinateur, panneau latéral sur téléphone),
 * puces retirables des filtres actifs et bouton « Effacer les filtres ». `children` : contrôles placés avant le bouton (recherche, onglets).
 */
export function BarreFiltres({ filtres, children, className }: { filtres: Filtres<never>; children?: React.ReactNode; className?: string }) {
  const [ouvert, setOuvert] = useState(false);
  const [telephone, setTelephone] = useState(false);
  const idPanneau = useId();
  useEffect(() => {
    const m = window.matchMedia("(max-width: 767px)");
    const lireTaille = () => setTelephone(m.matches);
    lireTaille();
    m.addEventListener("change", lireTaille);
    return () => m.removeEventListener("change", lireTaille);
  }, []);

  const { colonnes, lire, modifier, effacer, nbActifs } = filtres;
  const actifs = colonnes.filter((c) => clesDe(c).some((k) => lire(k)));
  const champs = <Champs colonnes={colonnes} lire={lire} modifier={modifier} />;

  return (
    <div className={cn("mb-4", className)}>
      <div className="flex flex-wrap items-center gap-2">
        {children}
        <Button type="button" variant="outline" aria-expanded={ouvert} aria-controls={telephone ? undefined : idPanneau} onClick={() => setOuvert((o) => !o)}
          className="max-md:flex-1">
          <Filter size={15} aria-hidden />Filtres{nbActifs > 0 && <span className="rounded-full bg-marine px-1.5 text-[11px] text-white">{nbActifs}</span>}
          <ChevronDown size={14} aria-hidden className={cn("transition-transform max-md:hidden", ouvert && "rotate-180")} />
        </Button>
      </div>

      {!telephone && ouvert && (
        <div id={idPanneau} role="region" aria-label="Filtres de la liste" className="mt-2 rounded-xl border border-bordure bg-white p-4">
          {champs}
          <div className="mt-3 flex justify-end gap-2">
            {nbActifs > 0 && <Button type="button" variant="ghost" size="sm" onClick={effacer}>Effacer les filtres</Button>}
            <Button type="button" variant="outline" size="sm" onClick={() => setOuvert(false)}>Fermer</Button>
          </div>
        </div>
      )}
      {telephone && (
        <Sheet open={ouvert} onOpenChange={setOuvert} title="Filtres" description="Les résultats se mettent à jour à chaque choix."
          footer={<>
            {nbActifs > 0 && <Button type="button" variant="outline" onClick={effacer}>Effacer les filtres</Button>}
            <Button type="button" onClick={() => setOuvert(false)}>Voir les résultats</Button>
          </>}>
          {champs}
        </Sheet>
      )}

      {actifs.length > 0 && (
        <ul className="mt-2 flex flex-wrap items-center gap-1.5" aria-label="Filtres actifs">
          {actifs.map((c) => (
            <li key={c.cle} className="flex items-center gap-1 rounded-full border border-marine/30 bg-marine/5 py-0.5 pl-3 pr-1 text-[12px]">
              <span><span className="font-semibold">{c.libelle}</span> : {resume(c, lire)}</span>
              <button type="button" onClick={() => modifier(Object.fromEntries(clesDe(c).map((k) => [k, ""])))}
                className="cursor-pointer rounded-full p-1 text-secondaire hover:bg-neutre-fond hover:text-texte" aria-label={`Retirer le filtre ${c.libelle}`}>
                <X size={12} aria-hidden />
              </button>
            </li>
          ))}
          <li><button type="button" onClick={effacer} className="cursor-pointer px-2 text-[12px] font-semibold text-marine underline">Effacer les filtres</button></li>
        </ul>
      )}
    </div>
  );
}

function Champs({ colonnes, lire, modifier }: { colonnes: ColonneFiltre<never>[]; lire: (k: string) => string; modifier: (c: Record<string, string>) => void }) {
  return (
    <div className="grid gap-x-4 gap-y-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4">
      {colonnes.map((c) => <Champ key={c.cle} c={c} lire={lire} modifier={modifier} />)}
    </div>
  );
}

const legende = "mb-1 block text-[12px] font-semibold text-secondaire";

function Champ({ c, lire, modifier }: { c: ColonneFiltre<never>; lire: (k: string) => string; modifier: (c: Record<string, string>) => void }) {
  const id = useId();
  switch (c.type) {
    case "texte":
      return (
        <div>
          <label htmlFor={id} className={legende}>{c.libelle} contient</label>
          <ChampTexte id={id} valeur={lire(c.cle)} onChange={(v) => modifier({ [c.cle]: v })} />
        </div>
      );
    case "booleen":
      return (
        <div>
          <label htmlFor={id} className={legende}>{c.libelle}</label>
          <select id={id} value={lire(c.cle)} onChange={(e) => modifier({ [c.cle]: e.target.value })}
            className="h-10 w-full rounded-lg border border-bordure-forte bg-white px-3 pr-8 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15">
            <option value="">Indifférent</option><option value="oui">Oui</option><option value="non">Non</option>
          </select>
        </div>
      );
    case "date":
      return (
        <fieldset>
          <legend className={legende}>{c.libelle}</legend>
          <div className="flex items-center gap-2">
            <label className="flex flex-1 items-center gap-1.5 text-[12px] text-secondaire">Du
              <Input type="date" className="h-10 min-w-0 flex-1 px-2" value={lire(`${c.cle}Du`)} onChange={(e) => modifier({ [`${c.cle}Du`]: e.target.value })} />
            </label>
            <label className="flex flex-1 items-center gap-1.5 text-[12px] text-secondaire">au
              <Input type="date" className="h-10 min-w-0 flex-1 px-2" value={lire(`${c.cle}Au`)} onChange={(e) => modifier({ [`${c.cle}Au`]: e.target.value })} />
            </label>
          </div>
        </fieldset>
      );
    case "nombre":
      return (
        <fieldset>
          <legend className={legende}>{c.libelle}</legend>
          <div className="flex items-center gap-2">
            <label className="flex flex-1 items-center gap-1.5 text-[12px] text-secondaire">Min.
              <ChampTexte numerique valeur={lire(`${c.cle}Min`)} onChange={(v) => modifier({ [`${c.cle}Min`]: v })} />
            </label>
            <label className="flex flex-1 items-center gap-1.5 text-[12px] text-secondaire">Max.
              <ChampTexte numerique valeur={lire(`${c.cle}Max`)} onChange={(v) => modifier({ [`${c.cle}Max`]: v })} />
            </label>
          </div>
        </fieldset>
      );
    case "choix":
      return <ChoixMultiple c={c} valeur={lire(c.cle)} onChange={(v) => modifier({ [c.cle]: v })} />;
  }
}

/** Saisie appliquée après une courte pause de frappe, pour ne pas relancer la liste à chaque lettre. */
function ChampTexte({ id, valeur, onChange, numerique }: { id?: string; valeur: string; onChange: (v: string) => void; numerique?: boolean }) {
  const [saisie, setSaisie] = useState(valeur);
  useEffect(() => { setSaisie(valeur); }, [valeur]);
  useEffect(() => {
    if (saisie.trim() === valeur) return;
    const t = setTimeout(() => onChange(saisie.trim()), 350);
    return () => clearTimeout(t);
  }, [saisie, valeur, onChange]);
  return (
    <Input id={id} type={numerique ? "text" : "search"} inputMode={numerique ? "decimal" : undefined} className={numerique ? "h-10 min-w-0 flex-1 px-2" : "h-10"}
      value={saisie} onChange={(e) => setSaisie(numerique ? filtrerDecimal(e.target.value, true) : e.target.value)} />
  );
}

/** Choix multiple : liste déroulante de cases à cocher, fermée par Échap ou par un clic en dehors. */
function ChoixMultiple({ c, valeur, onChange }: { c: ColonneFiltre<never>; valeur: string; onChange: (v: string) => void }) {
  const [ouvert, setOuvert] = useState(false);
  const id = useId();
  const choisis = valeur ? valeur.split(",") : [];
  const options = c.options ?? [];
  const basculer = (v: string) => onChange((choisis.includes(v) ? choisis.filter((x) => x !== v) : [...choisis, v]).join(","));
  const texte = choisis.length === 0 ? "Tous" : choisis.length === 1 ? (options.find((o) => o.valeur === choisis[0])?.libelle ?? choisis[0]) : `${choisis.length} choisis`;
  return (
    <div className="relative" onKeyDown={(e) => { if (e.key === "Escape" && ouvert) { e.stopPropagation(); setOuvert(false); } }}
      onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget as Node | null)) setOuvert(false); }}>
      <span id={`${id}-l`} className={legende}>{c.libelle}</span>
      <button type="button" aria-haspopup="true" aria-expanded={ouvert} aria-controls={`${id}-p`} aria-labelledby={`${id}-l ${id}-v`} onClick={() => setOuvert((o) => !o)}
        className="flex h-10 w-full cursor-pointer items-center justify-between rounded-lg border border-bordure-forte bg-white px-3 text-left text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15">
        <span id={`${id}-v`} className={cn("truncate", choisis.length === 0 && "text-attenue")}>{texte}</span>
        <ChevronDown size={14} aria-hidden className="shrink-0 text-secondaire" />
      </button>
      {ouvert && (
        <fieldset id={`${id}-p`} className="absolute left-0 right-0 z-30 mt-1 max-h-64 overflow-y-auto rounded-lg border border-bordure bg-white p-1 shadow-lg">
          <legend className="sr-only">{c.libelle}</legend>
          {options.length === 0 && <p className="px-2 py-1.5 text-[13px] text-secondaire">Aucune valeur</p>}
          {options.map((o) => (
            <label key={o.valeur} className="flex cursor-pointer items-center gap-2 rounded px-2 py-1.5 text-[13px] hover:bg-fond">
              <input type="checkbox" className="h-4 w-4 accent-marine" checked={choisis.includes(o.valeur)} onChange={() => basculer(o.valeur)} />
              {o.libelle}
            </label>
          ))}
        </fieldset>
      )}
    </div>
  );
}

/** Sociétés du groupe, pour les filtres par société. */
export const OPTIONS_SOCIETES: OptionFiltre[] = [{ valeur: "APT", libelle: "AFRICA PT" }, { valeur: "BBR", libelle: "BECOMAR" }];

/** Colonnes communes des listes de dalles de travail (études, plans d'exécution, chantier), filtrées par l'API. */
export const COLONNES_DALLES: ColonneFiltre[] = [
  { cle: "nomProjet", libelle: "Projet", type: "texte" },
  { cle: "ville", libelle: "Ville", type: "texte" },
  { cle: "societe", libelle: "Société", type: "choix", options: OPTIONS_SOCIETES },
  { cle: "zone", libelle: "Dalle (bloc, immeuble, détail)", type: "texte" },
  { cle: "niveau", libelle: "Niveau", type: "nombre" },
  { cle: "surface", libelle: "Surface (m²)", type: "nombre" },
];
