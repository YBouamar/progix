/** Demandes de devis (décidées le 2026-12-14) : types partagés par la liste, la création et le détail. */
import type { Ton } from "../commercial/commun/libelles";

export type Libelle = { code: string; libelle: string };

export type Demande = {
  id: string; code: string; entite: string; ficheId: string; client: string; libelle: string; ville: string | null;
  typeConstruction: string; typeLibelle: string; surface: number; activites: Libelle[];
  commercialId: string; commercialNom: string; creeLe: string; affaireId: string | null;
  statut: "en_attente" | "validee" | "annulee"; statutLibelle: string; decideLe: string | null;
  joursAttente: number | null; delaiReponseJours: number | null; enRetard: boolean;
  estimationHT: number | null; estimationTTC: number | null; estimationDevis: number;
  projetId: string | null; projetCode: string | null; devisId: string | null; devisNumero: string | null;
};

export type Estimation = {
  disponible: boolean; montantHT: number | null; montantTTC: number | null; devis: number;
  activites: { activite: string; libelle?: string; base: "type" | "activite" | "aucune"; devis: number; prixM2: number | null; montantHT: number | null }[];
};

export const STATUTS: Record<Demande["statut"], { label: string; ton: Ton }> = {
  en_attente: { label: "En attente", ton: "orange" },
  validee: { label: "Validée", ton: "vert" },
  annulee: { label: "Annulée", ton: "neutre" },
};

/** Base de l'estimation, en clair. */
export const BASES: Record<Estimation["activites"][number]["base"], string> = {
  type: "même activité et même type de construction",
  activite: "même activité, tous types (moins de 3 devis du type)",
  aucune: "pas assez d'historique",
};

/** « 1,5 j », « 12 j ». */
export const jours = (n: number | null | undefined) => (n === null || n === undefined ? "-" : `${n.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} j`);
