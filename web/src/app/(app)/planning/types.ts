export type Alerte = "aucune" | "proche" | "retard";
export type Etat = "a_affecter" | "affectee" | "en_cours" | "envoyee" | "annulee";
export type ProjetLie = { id: string; code: string; libelle: string; supprime: boolean };

export type Demande = {
  id: string; libelle: string; client: string | null; ville: string | null; commercial: string | null; entite: string | null;
  dateEntree: string; dateLimite: string | null; etat: Etat; etatLabel: string; alerte: Alerte; envoyeeLe: string | null; remarque: string | null;
  ingenieurs: { id: string; nom: string }[]; fichiers: number; projet: ProjetLie | null;
  /** Demande de devis d'un commercial : elle se décide sur son écran tant qu'elle est en attente. `visible` : la personne peut ouvrir cet écran. */
  demandeDevis: { id: string; code: string; enAttente: boolean; visible: boolean } | null;
  /** Gestes permis sur la ligne : modifier la fiche, changer la date limite. */
  modifier: boolean; affecter: boolean; version: number;
};

export type DemandeDetail = Omit<Demande, "ingenieurs" | "fichiers" | "modifier" | "affecter" | "demandeDevis"> & {
  demandeDevis: (NonNullable<Demande["demandeDevis"]> & { contexteFichiers: string }) | null;
  description: string | null; commercialId: string | null; entiteLabel: string | null;
  ingenieurs: { id: string; nom: string; affecteLe: string; affectePar: string }[];
  /** Projet passé à l'autre société, que la personne ne voit pas : la demande garde la sienne. */
  projetCache: boolean;
  creePar: string; creeLe: string; commenceLe: string | null; commencePar: string | null; envoyeePar: string | null; envoyeeParDevis: boolean;
  annuleeLe: string | null; annuleePar: string | null; annulationMotif: string | null; transformeeLe: string | null; transformeePar: string | null;
  gestes: Record<"decider" | "modifier" | "affecter" | "commencer" | "envoyer" | "annulerEnvoi" | "annuler" | "retablir" | "transformer", boolean>;
};

type Compteurs = { retard: number; proche: number; aAffecter: number };
/** Jour de date limite montré sur la page : son vrai total, et combien restent à traiter. */
export type GroupeDemandes = { date: string | null; nb: number; ouvertes: number };
export type ListeDemandes = { items: Demande[]; groupes: GroupeDemandes[]; total: number; page: number; pageSize: number; compteurs: Compteurs; aujourdhui: string };
export type AgendaDemandes = { items: Demande[]; sansDate: Demande[]; compteurs: Compteurs; aujourdhui: string };

export type ReferentielPlanning = {
  ingenieurs: { id: string; nom: string; actif: boolean }[]; commerciaux: { id: string; nom: string }[];
  entites: { code: string; label: string }[]; etats: { code: string; label: string }[];
};

export const TON_ETAT: Record<Etat, "neutre" | "violet" | "orange" | "vert"> = {
  a_affecter: "neutre", affectee: "violet", en_cours: "violet", envoyee: "vert", annulee: "neutre",
};

/** Texte de l'alerte : la couleur ne porte jamais seule l'information. */
export const TEXTE_ALERTE: Record<Alerte, string> = { aucune: "", proche: "Dans les 24 h", retard: "En retard" };

/** Le nom du client de la demande n'est qu'un texte : il sert de recherche, jamais d'association automatique. */
export type DepuisDemande = { id: string; libelle: string; description: string | null; ville: string | null; entite: string | null; commercialId: string | null; client: string | null; ingenieurs: { id: string; nom: string }[] };
