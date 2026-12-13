// Types des écrans des affaires (réponses de /api/commercial/affaires, lot 6).
import type { Coordonnee, Personne, ValeurListe } from "../commun/types";

/** Ligne de la liste et carte des colonnes (GET /commercial/affaires). */
export type LigneAffaire = {
  id: string; code: string; entite: string; ficheId: string; client: string | null; clientStatut: string | null; projet: string; ville: string | null;
  statut: string; source: string; commercialId: string; commercialNom: string; technicienId: string | null; technicienNom: string | null;
  caEstime: number | null; dateOffre: string | null; joursDepuisOffre: number | null; prochaineAction: string | null; prochaineActionDate: string | null;
  actionEnRetard: boolean; dateAccroche: string | null; dateCloture: string | null; modifieLe: string;
};

export type ListeAffaires = {
  total: number;
  caEnCours: number;
  colonnes: { statut: string; libelle: string; nombre: number; caEstime: number }[];
  items: LigneAffaire[];
};

/** GET /commercial/affaires/options. Les commerciaux sont vides pour un technico-commercial (il est le commercial de ses affaires). */
export type OptionsAffaires = {
  commerciaux: Personne[];
  techniciens: Personne[];
  statuts: { code: string; libelle: string; manuel: boolean }[];
  unites: string[];
};

/** Listes réglables lues par GET /commercial/parametres/referentiels. */
export type ReferentielsAffaires = {
  listes: Record<string, ValeurListe[]>;
  concurrents: { id: string; nom: string; ville: string | null }[];
};

export type Affaire = {
  id: string; code: string; entite: string; ficheId: string; commercialId: string; commercialNom: string; projet: string; typeProjet: string | null;
  ville: string | null; adresse: string | null; surface: number | null; caEstime: number | null; produits: string[]; source: string; statut: string;
  dateAppelOffre: string | null; dateDebutLivraison: string | null; observationsMarche: string | null;
  maitreOuvrageId: string | null; architecteId: string | null; betId: string | null; bctId: string | null;
  decideurNom: string | null; decideurFonction: string | null; decideurTelephone: Coordonnee; decideurEmail: Coordonnee;
  planArchiRecu: boolean; planArchiFormat: string | null; planBARecu: boolean; planBAFormat: string | null; optimisationEtude: boolean;
  etudeComparative: boolean; etudeParasismique: boolean; planDePose: boolean; priseDeCotes: boolean; devisUnite: string | null;
  technicienId: string | null; technicienNom: string | null; debutEtude: string | null; dateOffre: string | null; etudeDemandeeLe: string | null;
  prochaineAction: string | null; prochaineActionDate: string | null; dateAccroche: string | null; dateCloture: string | null;
  motifPerte: string | null; motifPerteDetail: string | null; produitPerdu: string | null; justificatifPerte: string | null; concurrentId: string | null;
  observationsTC: string | null; recalculeLe: string | null; creeLe: string; modifieLe: string;
};

export type Prescripteur = { id: string; nom: string | null } | null;

/** Pièce lue d'un lien : devis de projet (versions), devis ou commande de vente. */
export type PieceLue = {
  source: string; type: string; id: string; numero: string; version: number; etat: string; montantHT: number; montantTTC: number;
  envoyeLe: string | null; valideLe: string | null; devisSigne: boolean;
};

export type LienLu = {
  id: string; type: string; cibleId: string; numero: string | null; libelle: string | null; liePar: string | null; lieLe: string;
  /** actif, supprime, autre_client, autre_societe (seul « actif » compte pour le statut). */
  etat: string;
  projet: { code: string; libelle: string; ville: string | null; statut: string; supprime: boolean } | null;
  commande: { netHT: number; totalTTC: number; premiereValidation: string | null; dalles: number } | null;
  livraisons: { livreHT: number; factureHT: number; dallesLivrees: number } | null;
  pieces: PieceLue[];
  commandesVente: { id: string; numero: string; etat: string; date: string; totalHT: number; livreHT: number; factureHT: number; entierementLivree: boolean }[];
};

export type EtatPieces = {
  aLiens: boolean; niveau: string | null; remisLe: string | null; accrocheeLe: string | null; accrochee: boolean; concretisee: boolean; commandes: number; livrees: number;
};

export type Activite = { id: string; type: string; date: string; contenu: string; auteurNom: string | null };

export type Prevision = { annee: number; mois: number; montant: number };

export type DetailAffaire = {
  affaire: Affaire;
  fiche: { id: string; raisonSociale: string; statut: string; partenaireId: string | null };
  prescripteurs: { maitreOuvrage: Prescripteur; architecte: Prescripteur; bet: Prescripteur; bct: Prescripteur };
  concurrent: { id: string; nom: string } | null;
  projetLie: {
    id: string; code: string; libelle: string; ville: string | null; surface: number; dalles: number; statut: string;
    intervenants: { role: string; roleLabel: string; partenaireId: string; nom: string | null }[];
  } | null;
  liens: LienLu[];
  pieces: EtatPieces;
  chronologie: Activite[];
  livraisonsPrevues: Prevision[];
  coordonneesMasquees: boolean;
  droits: {
    peutModifier: boolean; peutEtude: boolean; peutChangerCommercial: boolean; peutLier: boolean; peutPrevoir: boolean; voitCoordonnees: boolean;
    statutsPossibles: string[]; peutPerdre: boolean;
  };
};

/** GET /commercial/affaires/{id}/candidats : pièces du client et de la société de l'affaire, pas encore liées. */
export type Candidats = {
  rattachee: boolean;
  projets: { id: string; code: string; libelle: string; ville: string | null; statut: string; surface: number }[];
  commandes: { id: string; numero: string; date: string; totalHT: number; devisId: string | null }[];
};

/** Libellé d'un code dans une liste réglable (le code lui-même si la valeur n'existe plus). */
export const libelleListe = (liste: ValeurListe[] | undefined, code: string | null | undefined) =>
  code ? liste?.find((l) => l.code === code)?.libelle ?? code : "";

/** Unités du devis demandé à l'étude. */
export const UNITES: Record<string, string> = { ml: "ml", m2: "m²" };

/** États des devis de projet et des pièces de vente, tels que la lecture des pièces les rend. */
export const ETATS_PIECE: Record<string, { label: string; ton: "neutre" | "orange" | "vert" | "rouge" | "violet" }> = {
  brouillon: { label: "Brouillon", ton: "neutre" },
  envoye: { label: "Envoyé", ton: "violet" },
  expire: { label: "Expiré", ton: "orange" },
  valide: { label: "Validé", ton: "vert" },
  annule: { label: "Rejeté", ton: "rouge" },
  remplace: { label: "Remplacé", ton: "neutre" },
  ouvert: { label: "Ouvert", ton: "orange" },
  accepte: { label: "Signé", ton: "vert" },
  refuse: { label: "Refusé", ton: "rouge" },
};

/** États d'un lien : seul « actif » compte pour le statut de l'affaire. */
export const ETATS_LIEN: Record<string, string> = {
  supprime: "Supprimée",
  autre_client: "Client changé : ne compte plus",
  autre_societe: "Société changée : ne compte plus",
};

export const LIBELLES_TYPE_PIECE: Record<string, string> = { projet: "Projet", devis_vente: "Devis de vente", commande_vente: "Commande de vente" };

export const MOIS = ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];

/** États d'un projet (module Projets) : libellés affichés pour un projet lié ou candidat. */
export const STATUTS_PROJET: Record<string, string> = { cree: "Créé", etude: "En étude", realisation: "En réalisation", termine: "Terminé" };
