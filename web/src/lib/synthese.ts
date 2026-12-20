import { api } from "@/lib/api";
import { formatDate, formatNombre } from "@/lib/utils";

/**
 * Synthèse : Centre d'infos (2026-12-20), sur le modèle de l'ancien logiciel de l'entreprise. Types des états renvoyés par /api/synthese,
 * critères gardés dans l'adresse et formats des valeurs.
 */

export type TypeColonne = "texte" | "montant" | "nombre" | "entier" | "surface" | "date" | "pourcentage" | "jours" | "entite";

export type DefinitionEtat = {
  code: string; titre: string; description: string; criteres: string[]; filtres: string[]; requis: string | null; paysage: boolean;
  statistique: string | null; periode: string | null;
  choix: { libelle: string; defaut: string | null; options: { code: string; libelle: string }[] } | null;
};
export type Catalogue = {
  criteres: string[]; sansDonnee: string[]; remplaces: Record<string, string>;
  themes: { titre: string; etats: DefinitionEtat[] }[];
};

export type Colonne = { cle: string; titre: string; type: TypeColonne; largeur: number; total: boolean };
export type Valeur = string | number | null;
export type Ligne = { valeurs: Record<string, Valeur>; lien: string | null; entite: string | null; genre: string | null };
export type Section = { titre: string | null; colonnes: Colonne[]; lignes: Ligne[]; vide: string; totaux: Record<string, number>; nombre: number };
export type Indicateur = { libelle: string; type: TypeColonne; valeur: number | null; alerte: boolean };
export type Etat = {
  code: string; titre: string; theme: string; entite: string | null; filtres: string[]; paysage: boolean; indicateurs: Indicateur[]; sections: Section[];
  statistique: string | null;
};

export type Option = { code: string; libelle: string };
export type References = {
  /** Société imposée à un compte limité (null : les deux sociétés). */
  entiteImposee: string | null;
  entites: Option[]; modes: Option[]; etatsReglement: Option[]; activites: Option[]; familles: string[]; mesures: string[];
  clients: { id: string; nom: string }[];
  projets: { id: string; code: string; libelle: string; entite: string; clientId: string }[];
  commerciaux: { id: string; nom: string }[];
};

/** Clés des critères dans l'adresse, telles que l'API les lit. */
export const CLES_FILTRES = [
  "du", "au", "livDu", "livAu", "entite", "client", "projet", "commercial", "activite", "mode", "etatRgl", "famille", "produit", "mesure", "solde", "confirme",
  "facture", "tva",
  "detail", "triLiv", "groupage", "parProduit", "surface", "choix",
] as const;
export type CleFiltre = (typeof CLES_FILTRES)[number];
export type Filtres = Partial<Record<CleFiltre, string>>;

/** Clés de l'adresse portées par chaque critère du catalogue (un critère inactif n'est pas envoyé). */
export const CLES_CRITERE: Record<string, CleFiltre[]> = {
  periode: ["du", "au"], livraison: ["livDu", "livAu"], entite: ["entite"], client: ["client"], projet: ["projet"], commercial: ["commercial"],
  activite: ["activite"], mode: ["mode"], etatReglement: ["etatRgl"], famille: ["famille"], produit: ["produit"], mesure: ["mesure"], solde: ["solde"], devisConfirme: ["confirme"], facture: ["facture"], tva: ["tva"],
  detail: ["detail"], triLivraison: ["triLiv"], groupage: ["groupage"], groupeProduit: ["parProduit"], devisSurface: ["surface"],
};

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
  if (!cle || lignes.some((l) => l.genre)) return lignes;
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

/** Critères de l'adresse retenus pour un état : seuls ceux qu'il prend en compte (et son choix propre) sont envoyés à l'API. */
export function filtresActifs(def: DefinitionEtat, filtres: Filtres): Filtres {
  const r: Filtres = {};
  for (const c of def.criteres) for (const k of CLES_CRITERE[c] ?? []) if (filtres[k]) r[k] = filtres[k];
  if (def.choix && filtres.choix) r.choix = filtres.choix;
  return r;
}

/** Adresse de l'API d'un état avec ses critères et le tri du premier tableau (repris par l'impression et l'export). */
export function cheminEtat(code: string, filtres: Filtres, suffixe = "", tri?: { cle: string | null; desc: boolean }) {
  const q = new URLSearchParams();
  for (const k of CLES_FILTRES) if (filtres[k]) q.set(k, filtres[k]!);
  if (tri?.cle) { q.set("tri", tri.cle); if (tri.desc) q.set("sens", "desc"); }
  const s = q.toString();
  return `/synthese/etats/${code}${suffixe}${s ? `?${s}` : ""}`;
}

/** Texte sans accents ni casse, pour la recherche. */
export const simple = (s: string) => s.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();
