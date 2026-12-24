"use client";

import { viderCacheHorsLigne } from "@/components/hors-ligne";
import { usePathname } from "next/navigation";
import { createContext, useCallback, useContext, useEffect, useState } from "react";
import { api } from "./api";

export type User = {
  id: string; fullName: string; email: string; login: string; role: string; roleLabel: string;
  voitMontants: boolean; isActive: boolean; phoneNumber: string | null;
  /** Code de la fonction de la personne ; `role` en est la fonction de référence, l'une des douze fonctions d'origine. */
  fonction: string;
  /** Niveau d'accès par écran (0 aucun, 1 lecture, 2 écriture), déduit des fonctionnalités : sert aux menus. */
  droits: Record<string, number>;
  /** Fonctions dynamiques : niveau par fonctionnalité (0 aucun, 1 consultation ou action autorisée, 2 ajout et modification, 3 avec suppression). */
  fonctionnalites?: Record<string, number>;
  /** Qualités : listes de personnes où la fonction apparaît (ingenieur, dessinateur, chef_chantier, chef_region, responsable_chantier, commercial). */
  qualites?: string[];
  /** Limitée aux projets, dalles ou devis qui lui sont affectés. */
  seulementAffectations?: boolean;
  accesComplet?: boolean;
  pageArrivee?: string | null;
  /** Société de la personne quand elle ne travaille que pour une (APT ou BBR) ; absente, les deux. */
  entite?: string | null;
};

/** Écrans des menus et fonctionnalité qui les ouvre. */
const ECRANS: Record<string, string> = {
  projets: "projets", gestion_projets: "projets_fiche", devis: "devis", clients: "clients", livraisons: "livraisons", facturation: "factures",
  tresorerie: "tresorerie", etude: "etudes", execution: "execution", chantier: "chantier", logistique: "logistique",
  performance_dessinateurs: "performance_dessinateurs", performance_ingenieurs: "performance_ingenieurs", niveaux: "niveaux", parametrage: "parametrage",
  dalles: "dalles", contrats: "contrats", courriers: "courriers", paiements: "paiements", depenses: "depenses", types_construction: "types_construction",
  forfaits: "forfaits", commerciaux: "commerciaux", interventions: "interventions", planning: "planning",
  // Ventes directes, achats et stock : chaque écran porte le nom de sa fonctionnalité.
  ...Object.fromEntries(["articles", "prix_achat", "groupes", "devis", "livraisons", "factures", "fournisseurs", "achats", "receptions", "paiements_fournisseurs", "stock"]
    .map((c) => [`negoce_${c}`, `negoce_${c}`])),
  production_declarations: "production_declarations", production_lignes: "production_lignes", production_essais: "production_essais",
  production_types_essais: "production_types_essais",
  // Synthèse (2026-12-17) : consultation, impression et export des états.
  synthese: "synthese",
};

/** Niveaux par écran déduits des fonctionnalités : la lecture dès la consultation, l'écriture dès l'ajout et la modification. */
function ecrans(f: Record<string, number> = {}): Record<string, number> {
  const d = Object.fromEntries(Object.entries(ECRANS).map(([ecran, code]) => [ecran, Math.min(2, f[code] ?? 0)]));
  // Charge des ingénieurs : la consultation, et l'écriture pour qui affecte les ingénieurs.
  d.repartition_ingenieurs = (f.charge_ingenieurs ?? 0) > 0 ? ((f.etudes_affectation ?? 0) > 0 ? 2 : 1) : 0;
  // Activité commerciale : chaque écran et chaque action du circuit porte le code de sa fonctionnalité (com_...).
  for (const [code, n] of Object.entries(f)) if (code.startsWith("com_")) d[code] = Math.min(2, n);
  // Demandes de devis (2026-12-14) : qui les décide agit sur l'écran (pas de bandeau « lecture seule »).
  d.demandes_devis_decision = (f.demandes_devis_decision ?? 0) > 0 ? 2 : 0;
  return d;
}

/** Personne telle que l'écran l'utilise : ses écrans suivent ses fonctionnalités. */
const recue = (u: User): User => (u.fonctionnalites ? { ...u, droits: ecrans(u.fonctionnalites) } : u);

type AuthState = {
  user: User | null;
  loading: boolean;
  login: (identifiant: string, password: string) => Promise<void>;
  logout: () => Promise<void>;
};

/** Pages publiques sans session : l'API n'y est pas interrogée sur la personne connectée, et rien n'y est gardé pour le hors ligne. */
export const estSansSession = (pathname: string | null) => pathname === "/informations";

const Ctx = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const [user, setUser] = useState<User | null>(null);
  const [loading, setLoading] = useState(true);

  const sansSession = estSansSession(usePathname());

  useEffect(() => {
    if (sansSession) { setLoading(false); return; }
    api<User>("/auth/me").then((u) => setUser(recue(u))).catch(() => setUser(null)).finally(() => setLoading(false));
  }, [sansSession]);

  const login = useCallback(async (identifiant: string, password: string) => {
    const u = recue(await api<User>("/auth/login", { method: "POST", body: JSON.stringify({ login: identifiant, password }) }));
    // Session précédente expirée sans déconnexion : ses données ne restent pas pour la personne suivante.
    viderCacheHorsLigne();
    setUser(u);
  }, []);

  const logout = useCallback(async () => {
    await api("/auth/logout", { method: "POST" }).catch(() => undefined);
    viderCacheHorsLigne();
    setUser(null);
  }, []);

  return <Ctx.Provider value={{ user, loading, login, logout }}>{children}</Ctx.Provider>;
}

export function useAuth() {
  const v = useContext(Ctx);
  if (!v) throw new Error("useAuth doit être utilisé dans AuthProvider");
  return v;
}

/** Niveau d'accès de la personne sur un module : 0 aucun, 1 lecture, 2 écriture. */
export const niveauSur = (u: User | null, module: string) => u?.droits?.[module] ?? 0;
export const peutLire = (u: User | null, module: string) => niveauSur(u, module) >= 1;
export const peutEcrire = (u: User | null, module: string) => niveauSur(u, module) >= 2;
/** Niveau de la personne sur une fonctionnalité du catalogue (voir docs/FONCTIONS_DYNAMIQUES.md). */
export const niveau = (u: User | null, fonctionnalite: string) => u?.fonctionnalites?.[fonctionnalite] ?? 0;
/** Vrai si la personne atteint le niveau demandé ; sans niveau, consultation ou action autorisée. */
export const peut = (u: User | null, fonctionnalite: string, n = 1) => niveau(u, fonctionnalite) >= n;
export const aQualite = (u: User | null, qualite: string) => !!u?.qualites?.includes(qualite);
/** Limitée à ses affectations (ses projets, ses dalles, ses devis). */
export const limiteeAffectations = (u: User | null) => !!u?.seulementAffectations;
/**
 * Commercial limité à son portefeuille (technico-commercial) : il ne voit que les projets qui le concernent, en consultation seulement
 * (décidé le 2026-12-14). L'API ramène déjà ses droits sur les projets, la technique et le chantier à la consultation ; l'écran masque en plus
 * les actions qui ne dépendent pas d'un droit (remarques, documents, équipe).
 */
export const commercialLimite = (u: User | null) => !!u?.seulementAffectations && !u?.accesComplet && aQualite(u, "commercial");
/** Dessinateur en chef et rien d'autre (2026-12-24) : sa liste des projets se limite à ceux qui attendent des plans. Même règle que l'API (PerimetreDessin). */
export const dirigeLeDessin = (u: User | null) => aQualite(u, "dessinateur") && peut(u, "execution_affectation") && !peutGererProjets(u);
/** Création d'un projet et modification de sa fiche : module « Création des projets » en écriture (fonctions commerciales et ingénieurs par défaut). */
export const peutGererProjets = (u: User | null) => peutEcrire(u, "gestion_projets");
/** Suppression d'un projet : sans condition, ou tant que le projet n'a pas avancé (contrôlé par le serveur). */
export const peutSupprimerProjet = (u: User | null) => peut(u, "projets_suppression") || peut(u, "projets_suppression_engage");
/** Suppression d'un projet engagé et restauration. */
export const peutSupprimerEngage = (u: User | null) => peut(u, "projets_suppression_engage");
export const voitMontants = (u: User | null) => peut(u, "montants");
