"use client";

import { createContext, useContext, useState } from "react";
import { peut, peutEcrire, peutLire, voitMontants, type User } from "@/lib/auth";

/** Un onglet de la fiche projet. `groupe` range les onglets dans la liste du téléphone. */
export type SectionProjet = { code: string; label: string; groupe: "Projet" | "Étapes" | "Gestion" | "Partage" };

/** Ce que le projet ouvert change à ses onglets : ceux qui n'ont pas d'objet pour son activité, et ses dalles appelées zones hors post-tension. */
export type ContexteSections = { masquees?: string[]; zones?: boolean };

/**
 * Onglets de la fiche projet que la fonction peut consulter (décidés le 2026-12-22), dans l'ordre du travail ; mêmes noms et même ordre qu'en production.
 * Les droits de chacun sont ceux d'avant le regroupement.
 */
export function sectionsProjet(user: User | null, { masquees = [], zones = false }: ContexteSections = {}): SectionProjet[] {
  const devis = peut(user, "devis"), contrats = peutLire(user, "contrats");
  const paiements = peut(user, "paiements"), depenses = voitDepenses(user);
  return ([
    ["informations", "Informations", "Projet", true],
    ["dalles", zones ? "Zones" : "Dalles", "Projet", true],
    ["commercial", devis && contrats ? "Devis et contrats" : devis ? "Devis" : "Contrats", "Étapes", devis || contrats],
    ["preexecution", "Pré-exécution", "Étapes", peut(user, "pre_execution")],
    ["execution", "Exécution", "Étapes", true],
    ["chantier", "Chantier", "Étapes", true],
    ["livraisons", "Livraisons et factures", "Gestion", peutLire(user, "livraisons") || voitFactures(user) || voitVentesDirectes(user)],
    ["paiements", paiements && depenses ? "Paiements et dépenses" : paiements ? "Paiements" : "Dépenses", "Gestion", paiements || depenses],
    ["courriers", "Courriers", "Gestion", peutLire(user, "courriers")],
    ["intervenants", "Équipe et partenaires", "Partage", true],
    ["documents", "Documents", "Partage", true],
  ] as [string, string, SectionProjet["groupe"], boolean][])
    .filter((s) => s[3] && !masquees.includes(s[0])).map(([code, label, groupe]) => ({ code, label, groupe }));
}

export const voitFactures = (user: User | null) => voitMontants(user) && peutLire(user, "facturation");
export const voitDepenses = (user: User | null) => peutEcrire(user, "depenses") || peut(user, "factures");
/** Ventes directes rattachées au projet : montrées dans l'onglet Livraisons et factures. */
export const voitVentesDirectes = (user: User | null) => ["negoce_devis", "negoce_livraisons", "negoce_factures"].some((c) => peut(user, c));

/** Anciens codes d'onglets et de sections, encore présents dans des courriels, des avis et des favoris : ils ouvrent l'onglet qui les remplace. */
const ALIAS: Record<string, string> = {
  devis: "commercial", contrat: "commercial", contrats: "commercial", equipes: "intervenants", equipe: "intervenants",
  depenses: "paiements", factures: "livraisons", ventes: "livraisons", remarques: "documents", messagerie: "documents",
};
/** Ancre de la messagerie (« messages », lien de la cloche) et ses anciens noms : elles ouvrent la bulle de la fiche. */
export const estAncreMessagerie = (ancre: string) => ["messages", "remarques", "messagerie"].includes(ancre);

export const sectionDepuisAncre = (ancre: string) => ALIAS[ancre] ?? ancre;

/** Onglet d'arrivée sans ancre : l'exécution pour un dessinateur (décidé le 2026-12-22), les informations pour les autres. */
export const sectionParDefaut = (user: User | null) => (user?.qualites?.includes("dessinateur") ? "execution" : "informations");

/** Projet ouvert, partagé entre la fiche et les onglets de la barre de navigation ; la fiche dit quel onglet est ouvert et comment en ouvrir un autre. */
export type ProjetCourant = ContexteSections & {
  id: string; code: string; libelle: string; alertes: Record<string, string>; compteurs: Record<string, string>;
  courante: string; ouvrir: (code: string) => void;
};

const Contexte = createContext<{ projet: ProjetCourant | null; definir: (p: ProjetCourant | null) => void }>({ projet: null, definir: () => undefined });

export function ProjetCourantProvider({ children }: { children: React.ReactNode }) {
  const [projet, definir] = useState<ProjetCourant | null>(null);
  return <Contexte.Provider value={{ projet, definir }}>{children}</Contexte.Provider>;
}

export const useProjetCourant = () => useContext(Contexte);
