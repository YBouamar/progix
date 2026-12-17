import { api } from "@/lib/api";
import { formatDate, formatNombre } from "@/lib/utils";

/** Synthèse (décidée le 2026-12-17) : types des états renvoyés par /api/synthese et formats de leurs valeurs. */

export type TypeColonne = "texte" | "montant" | "nombre" | "entier" | "surface" | "date" | "pourcentage" | "jours" | "entite";

export type DefinitionEtat = {
  code: string; titre: string; description: string; filtres: string[]; requis: string | null; paysage: boolean;
  choix: { libelle: string; defaut: string | null; options: { code: string; libelle: string }[] } | null;
};
export type Catalogue = { themes: { titre: string; etats: DefinitionEtat[] }[] };

export type Colonne = { cle: string; titre: string; type: TypeColonne; largeur: number; total: boolean };
export type Valeur = string | number | null;
export type Ligne = { valeurs: Record<string, Valeur>; lien: string | null; entite: string | null };
export type Section = { titre: string | null; colonnes: Colonne[]; lignes: Ligne[]; vide: string; totaux: Record<string, number> };
export type Indicateur = { libelle: string; type: TypeColonne; valeur: number | null; alerte: boolean };
export type Etat = { code: string; titre: string; theme: string; entite: string | null; filtres: string[]; paysage: boolean; indicateurs: Indicateur[]; sections: Section[] };

export type References = {
  entiteImposee: string | null;
  clients: { id: string; nom: string }[];
  projets: { id: string; code: string; libelle: string; entite: string; clientId: string }[];
  commerciaux: { id: string; nom: string }[];
  activites: { code: string; libelle: string }[];
};

/** Clés des filtres d'un état, telles que l'API les lit dans l'adresse. */
export const CLES_FILTRES = ["du", "au", "entite", "client", "projet", "activite", "commercial", "choix"] as const;
export type Filtres = Partial<Record<(typeof CLES_FILTRES)[number], string>>;

let catalogue: Promise<Catalogue> | null = null;

/** Catalogue des états, lu une fois par session de l'écran. */
export function lireCatalogue(): Promise<Catalogue> {
  catalogue ??= api<Catalogue>("/synthese/etats").catch((e) => { catalogue = null; throw e; });
  return catalogue;
}

export const NUMERIQUES: TypeColonne[] = ["montant", "nombre", "entier", "surface", "pourcentage", "jours"];

const un = (n: number, decimales: number) => n.toLocaleString("fr-FR", { minimumFractionDigits: decimales, maximumFractionDigits: decimales }).replace(/[\u202f\u00a0]/g, " ");

/** Valeur affichée d'une cellule ; null reste vide. */
export function formatValeur(v: Valeur, type: TypeColonne): string {
  if (v === null || v === undefined || v === "") return "";
  if (typeof v === "string") return type === "date" ? formatDate(v) : v;
  switch (type) {
    case "entier": return un(v, 0);
    case "pourcentage": return `${un(v, 1)} %`;
    case "jours": return `${un(v, Number.isInteger(v) ? 0 : 1)} j`;
    default: return formatNombre(v);
  }
}

export function formatIndicateur(i: Indicateur): string {
  if (i.valeur === null) return "Sans objet";
  if (i.type === "montant") return `${formatNombre(i.valeur)} DH`;
  if (i.type === "surface") return `${formatNombre(i.valeur)} m²`;
  return formatValeur(i.valeur, i.type);
}

/** Tri d'une liste de lignes par une colonne : textes à la française, nombres et dates dans leur ordre ; les vides d'abord. */
export function trier(lignes: Ligne[], cle: string | null, desc: boolean): Ligne[] {
  if (!cle) return lignes;
  const c = (a: Valeur, b: Valeur) => {
    if (a === b) return 0;
    if (a === null || a === undefined || a === "") return -1;
    if (b === null || b === undefined || b === "") return 1;
    if (typeof a === "number" && typeof b === "number") return a - b;
    return String(a).localeCompare(String(b), "fr", { sensitivity: "base", numeric: true });
  };
  const r = [...lignes].sort((x, y) => c(x.valeurs[cle], y.valeurs[cle]));
  return desc ? r.reverse() : r;
}

/** Adresse de l'API d'un état avec ses filtres (et le tri du premier tableau pour l'impression et l'export). */
export function cheminEtat(code: string, filtres: Filtres, suffixe = "", tri?: { cle: string | null; desc: boolean }) {
  const q = new URLSearchParams();
  for (const k of CLES_FILTRES) if (filtres[k]) q.set(k, filtres[k]!);
  if (tri?.cle) { q.set("tri", tri.cle); if (tri.desc) q.set("sens", "desc"); }
  const s = q.toString();
  return `/synthese/etats/${code}${suffixe}${s ? `?${s}` : ""}`;
}
