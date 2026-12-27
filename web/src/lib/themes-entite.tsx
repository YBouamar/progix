"use client";

import { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";
import { api } from "@/lib/api";
import { useAuth } from "@/lib/auth";

/**
 * Couleur de chaque société (décidé le 2026-12-14). Les modèles sont définis une seule fois, côté serveur
 * (`ThemesEntite` du SharedKernel), et lus par `GET /api/entites/themes` : l'écran n'en garde aucune copie.
 */
export type ModeleTheme = { code: string; nom: string; fonce: string; clair: string };
export type EntiteTheme = { code: string; libelle: string; theme: string };
type Vue = { modeles: ModeleTheme[]; entites: EntiteTheme[] };

/** Couleurs d'une société : foncée (texte, contour) et claire (fond). */
export type Couleurs = { fonce: string; clair: string; nom: string; libelle: string };

/** Avant la première lecture (ou hors ligne sans copie) : gris neutre, pour ne jamais afficher une fausse couleur. */
const NEUTRE: Omit<Couleurs, "libelle"> = { fonce: "#5b6472", clair: "#eef0f3", nom: "" };
const CLE = "progix.themes-entite";

type Contexte = { vue: Vue | null; rafraichir: () => Promise<void> };
const Ctx = createContext<Contexte>({ vue: null, rafraichir: async () => undefined });

function lireCopie(): Vue | null {
  try { const t = localStorage.getItem(CLE); return t ? (JSON.parse(t) as Vue) : null; } catch { return null; }
}

export function ThemesEntiteProvider({ children }: { children: React.ReactNode }) {
  const { user } = useAuth();
  const [vue, setVue] = useState<Vue | null>(null);
  const rafraichir = useCallback(async () => {
    try {
      const v = await api<Vue>("/entites/themes");
      setVue(v);
      try { localStorage.setItem(CLE, JSON.stringify(v)); } catch { /* stockage indisponible */ }
    } catch { /* hors ligne : la copie de l'appareil reste */ }
  }, []);
  // La dernière copie connue s'affiche tout de suite, la lecture du serveur la remplace.
  useEffect(() => { setVue((v) => v ?? lireCopie()); }, []);
  useEffect(() => { if (user) void rafraichir(); }, [user, rafraichir]);
  const valeur = useMemo(() => ({ vue, rafraichir }), [vue, rafraichir]);
  return <Ctx.Provider value={valeur}>{children}</Ctx.Provider>;
}

/** Modèles proposés, couleur de chaque société, et relecture après un changement dans le paramétrage. */
export function useThemesEntite() {
  const { vue, rafraichir } = useContext(Ctx);
  const couleurs = useCallback((entite: string | null | undefined): Couleurs => {
    const e = vue?.entites.find((x) => x.code === entite);
    const m = vue?.modeles.find((x) => x.code === e?.theme);
    return { ...(m ? { fonce: m.fonce, clair: m.clair, nom: m.nom } : NEUTRE), libelle: e?.libelle ?? entite ?? "" };
  }, [vue]);
  return { modeles: vue?.modeles ?? [], entites: vue?.entites ?? [], couleurs, rafraichir };
}

/** Couleurs d'une société. */
export function useCouleursEntite(entite: string | null | undefined) {
  return useThemesEntite().couleurs(entite);
}
