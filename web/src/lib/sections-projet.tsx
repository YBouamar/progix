"use client";

import { createContext, useContext, useEffect, useState } from "react";
import { peut, peutEcrire, peutLire, voitMontants, type User } from "@/lib/auth";

/** Une section de la fiche projet. `groupe` range les sections dans le sommaire. */
export type SectionProjet = { code: string; label: string; groupe: "Projet" | "Phases" | "Gestion" | "Partage" };


/**
 * Sections de la fiche projet que la fonction peut consulter, dans l'ordre du sommaire.
 * `masquees` retire celles qui n'ont pas de sens pour le projet ouvert (pré-exécution hors post-tension).
 */
export function sectionsProjet(user: User | null, masquees: string[] = []): SectionProjet[] {
  const montants = voitMontants(user);
  const depenses = peutEcrire(user, "depenses");
  return ([
    ["informations", "Informations du projet", "Projet", true],
    ["equipes", "Équipes et partenaires", "Projet", true],
    ["devis", "Devis", "Phases", peut(user, "devis")],
    ["preexecution", "Pré-exécution", "Phases", peut(user, "pre_execution")],
    ["execution", "Exécution", "Phases", true],
    ["contrat", "Contrat et courriers", "Gestion", peutLire(user, "contrats") || peutLire(user, "courriers")],
    ["livraisons", "Livraisons et factures", "Gestion", peutLire(user, "livraisons") || (montants && peutLire(user, "facturation"))],
    ["paiements", "Paiements et dépenses", "Gestion", peut(user, "paiements") || depenses],
    ["ventes", "Ventes directes", "Gestion", ["negoce_devis", "negoce_livraisons", "negoce_factures"].some((c) => peut(user, c))],
    ["documents", "Documents", "Partage", true],
    ["messagerie", "Messagerie", "Partage", true],
  ] as [string, string, SectionProjet["groupe"], boolean][])
    .filter((s) => s[3] && !masquees.includes(s[0])).map(([code, label, groupe]) => ({ code, label, groupe }));
}

/** Anciens codes d'onglets, encore présents dans des liens : ils ouvrent la section qui les remplace. */
const ALIAS: Record<string, string> = { dalles: "execution", commercial: "devis", intervenants: "equipes", courriers: "contrat", depenses: "paiements" };

export const sectionDepuisAncre = (ancre: string) => ALIAS[ancre] ?? ancre;

/** Section ouverte, lue dans l'ancre de l'adresse et suivie à chaque changement d'ancre. */
export function useSectionOuverte(sections: SectionProjet[]): [string, (code: string) => void] {
  const [ancre, setAncre] = useState("");
  useEffect(() => {
    const lire = () => setAncre(sectionDepuisAncre(window.location.hash.slice(1)));
    lire();
    window.addEventListener("hashchange", lire);
    return () => window.removeEventListener("hashchange", lire);
  }, []);
  const courante = sections.some((s) => s.code === ancre) ? ancre : "informations";
  const ouvrir = (code: string) => {
    if (window.location.hash !== `#${code}`) window.location.hash = code;
    setAncre(code);
  };
  return [courante, ouvrir];
}

/** Projet ouvert, partagé entre la fiche et le sommaire de la barre de navigation. */
export type ProjetCourant = { id: string; code: string; libelle: string; alertes: Record<string, string>; compteurs: Record<string, string>; masquees?: string[] };

/** Sections sans objet pour une activité hors post-tension : la pré-exécution chiffre les données ADAPT de la post-tension. */
export const sectionsMasquees = (activite: string | undefined) => (activite && activite !== "post_tension" ? ["preexecution"] : []);

const Contexte = createContext<{ projet: ProjetCourant | null; definir: (p: ProjetCourant | null) => void }>({ projet: null, definir: () => undefined });

export function ProjetCourantProvider({ children }: { children: React.ReactNode }) {
  const [projet, definir] = useState<ProjetCourant | null>(null);
  return <Contexte.Provider value={{ projet, definir }}>{children}</Contexte.Provider>;
}

export const useProjetCourant = () => useContext(Contexte);
