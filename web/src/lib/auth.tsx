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
  /** Niveau d'accès par module, réglé dans les habilitations : 0 aucun, 1 lecture, 2 écriture. */
  droits: Record<string, number>;
};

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
    api<User>("/auth/me").then(setUser).catch(() => setUser(null)).finally(() => setLoading(false));
  }, [sansSession]);

  const login = useCallback(async (identifiant: string, password: string) => {
    const u = await api<User>("/auth/login", { method: "POST", body: JSON.stringify({ login: identifiant, password }) });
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

const COMMERCIAL = ["directeur", "chef_projet", "responsable_administratif", "administrateur"];
/** Niveau d'accès de la personne sur un module : 0 aucun, 1 lecture, 2 écriture. */
export const niveauSur = (u: User | null, module: string) => u?.droits?.[module] ?? 0;
export const peutLire = (u: User | null, module: string) => niveauSur(u, module) >= 1;
export const peutEcrire = (u: User | null, module: string) => niveauSur(u, module) >= 2;
/** Création et modification des projets et des dalles : fonctions commerciales, si le module Projets leur est ouvert en écriture. */
export const peutGererCommercial = (u: User | null) => !!u && COMMERCIAL.includes(u.role) && peutEcrire(u, "projets");
/** Création d'un projet et modification de sa fiche : module « Création des projets » en écriture (fonctions commerciales et ingénieurs par défaut). */
export const peutGererProjets = (u: User | null) => peutEcrire(u, "gestion_projets");
export const peutDiriger = (u: User | null) => !!u && ["directeur", "chef_projet"].includes(u.role);
/** Suppression d'un projet : la direction sans condition, les ingénieurs tant que le projet n'a pas avancé (contrôlé par le serveur). */
export const peutSupprimerProjet = (u: User | null) => peutDiriger(u) || (!!u && ["ingenieur_chef", "ingenieur"].includes(u.role));
/** Suppression logique et restauration d'un client ou partenaire : directeur, chef de projet, responsable administratif. */
export const peutSupprimerClient = (u: User | null) => (peutDiriger(u) || u?.role === "responsable_administratif") && peutEcrire(u, "clients");
const MONTANTS = ["directeur", "chef_projet", "responsable_administratif", "administrateur", "ingenieur_chef", "ingenieur"];
export const voitMontants = (u: User | null) => !!u && MONTANTS.includes(u.role);
