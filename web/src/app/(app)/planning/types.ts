import type { CommercialPropose } from "@/components/options-commerciaux";
import type { GroupeJour } from "@/components/titre-jour";

export type Alerte = "aucune" | "proche" | "retard";
export type Etat = "a_affecter" | "affectee" | "en_cours" | "envoyee" | "validee" | "annulee";
export type ProjetLie = { id: string; code: string; libelle: string; supprime: boolean };

export type Etiquette = { id: string; libelle: string; couleur: string };

export type Demande = {
  etiquettes: Etiquette[];
  id: string; libelle: string; client: string | null; ville: string | null; commercial: string | null; entite: string | null;
  dateEntree: string; dateLimite: string | null; etat: Etat; etatLabel: string; alerte: Alerte; envoyeeLe: string | null; /** Envoyée ou devenue un projet : attend le chef de projet ou le directeur. */ aValider: boolean; remarque: string | null;
  ingenieurs: { id: string; nom: string }[]; fichiers: number; projet: ProjetLie | null;
  /** Gestes permis sur la ligne : modifier la fiche, changer la date limite. */
  modifier: boolean; affecter: boolean; version: number;
};

export type DemandeDetail = Omit<Demande, "ingenieurs" | "fichiers" | "modifier" | "affecter"> & {
  description: string | null; commercialId: string | null; entiteLabel: string | null;
  ingenieurs: { id: string; nom: string; affecteLe: string; affectePar: string }[];
  creePar: string; creeLe: string; commenceLe: string | null; commencePar: string | null; envoyeePar: string | null; envoyeeParDevis: boolean;
  valideeLe: string | null; valideePar: string | null; annuleeLe: string | null; annuleePar: string | null; annulationMotif: string | null; transformeeLe: string | null; transformeePar: string | null;
  gestes: Record<"modifier" | "affecter" | "commencer" | "envoyer" | "annulerEnvoi" | "valider" | "annulerValidation" | "annuler" | "retablir" | "transformer" | "etiqueter", boolean>;
};

type Compteurs = { retard: number; proche: number; aAffecter: number; aValider: number };
export type ListeDemandes = { items: Demande[]; groupes: GroupeJour[]; total: number; page: number; pageSize: number; compteurs: Compteurs; aujourdhui: string };
export type AgendaDemandes = { items: Demande[]; sansDate: Demande[]; compteurs: Compteurs; aujourdhui: string };

export type ReferentielPlanning = {
  etiquettes: (Etiquette & { demandes: number })[]; gererEtiquettes: boolean;
  ingenieurs: { id: string; nom: string; actif: boolean }[]; commerciaux: CommercialPropose[];
  entites: { code: string; label: string }[]; etats: { code: string; label: string }[];
};

export const TON_ETAT: Record<Etat, "neutre" | "violet" | "orange" | "vert"> = {
  a_affecter: "neutre", affectee: "violet", en_cours: "violet", envoyee: "vert", validee: "vert", annulee: "neutre",
};

/** Texte de l'alerte : la couleur ne porte jamais seule l'information. */
export const TEXTE_ALERTE: Record<Alerte, string> = { aucune: "", proche: "Dans les 24 h", retard: "En retard" };

/** Le nom du client de la demande n'est qu'un texte : il sert de recherche, jamais d'association automatique. */
export type DepuisDemande = { id: string; libelle: string; description: string | null; ville: string | null; entite: string | null; commercialId: string | null; client: string | null };
