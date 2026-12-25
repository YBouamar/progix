import { useCallback, useSyncExternalStore } from "react";

/**
 * Parties pliables des onglets de la fiche projet (2026-12-24). Le choix se garde sur l'appareil, partie par partie (« paiements/depenses »),
 * pour tous les projets. Un lien ou une notification ouvre ce qu'il vise sans changer ce choix.
 */
const CLE = "progix-parties-pliees";
let pliees: Set<string> | null = null;
/** Débuts de codes visés par un lien : ces parties restent ouvertes jusqu'à ce qu'on les plie ou qu'on change d'onglet. */
let visees: string[] = [];
const montees = new Map<string, number>();
const abonnes = new Set<() => void>();
let instantane = 0;

const lire = () => {
  if (pliees) return pliees;
  try { const l: unknown = JSON.parse(localStorage.getItem(CLE) ?? "[]"); pliees = new Set(Array.isArray(l) ? l.filter((x) => typeof x === "string") : []); } catch { pliees = new Set(); }
  return pliees;
};
const annoncer = () => { instantane++; for (const a of abonnes) a(); };
const abonner = (a: () => void) => { abonnes.add(a); return () => { abonnes.delete(a); }; };
const ouverte = (code: string) => !lire().has(code) || visees.some((v) => code === v || code.startsWith(`${v}/`));

function poser(codes: string[], pliee: boolean) {
  const s = lire();
  for (const c of codes) if (pliee) s.add(c); else s.delete(c);
  if (pliee) visees = visees.filter((v) => !codes.some((c) => c === v || c.startsWith(`${v}/`)));
  try { localStorage.setItem(CLE, JSON.stringify([...s])); } catch { /* stockage indisponible */ }
  annoncer();
}

/** Parties regroupées depuis : un lien vers l'ancien code ouvre le panneau qui les reprend. */
const REGROUPEES: Record<string, string> = {
  "preexecution/adapt": "preexecution/ecarts", "preexecution/fichiers": "preexecution/ecarts",
  // Remarques des dalles (2026-12-25) : elles se lisent dans la partie qui porte la dalle.
  "commercial/remarques": "commercial/devis", "execution/dalle/remarques": "execution/dalles",
};

export function viserParties(codes: string[]) { visees = codes.map((c) => REGROUPEES[c] ?? c); annoncer(); }

export function usePartie(code: string) {
  const ouvert = useSyncExternalStore(abonner, () => ouverte(code), () => true);
  const monter = useCallback(() => {
    montees.set(code, (montees.get(code) ?? 0) + 1); annoncer();
    return () => { const n = (montees.get(code) ?? 1) - 1; if (n > 0) montees.set(code, n); else montees.delete(code); annoncer(); };
  }, [code]);
  return { ouvert, basculer: () => poser([code], ouvert), monter };
}

/** Parties affichées en ce moment, donc celles de l'onglet ouvert. */
export function useToutesParties() {
  useSyncExternalStore(abonner, () => instantane, () => 0);
  const codes = [...montees.keys()];
  return { nombre: codes.length, ouvertes: codes.filter(ouverte).length, tout: (pliee: boolean) => poser(codes, pliee) };
}
