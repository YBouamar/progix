export type Ref = { code: string; label: string; actif?: boolean };
export type Referentiel = { entites: Ref[]; types: Ref[]; statuts: Ref[]; commerciaux: { id: string; nom: string }[] };

export type ProjetListItem = {
  id: string; code: string; libelle: string; client: string; ville: string | null; dateCreation: string; entite: string;
  typeConstruction: string; typeLabel: string; statut: string; statutLabel: string;
  bloque: boolean; supprime: boolean; suppressionInfo: string | null; nbDalles: number; surface: number; ingenieurs: string; dallesRealisees: number;
  activite: string;
};

export type ProjetListe = {
  items: ProjetListItem[]; total: number; page: number; pageSize: number;
  compteurs: { statut: string; label: string; nb: number }[];
  /** Dessinateur en chef : la liste ne montre que les projets de plans d'exécution. */
  limiteAuxPlans?: boolean;
};

export type ProjetDetail = {
  id: string; code: string; libelle: string; entite: string; entiteLabel: string;
  clientId: string; client: string; proprietaireId: string | null; proprietaireLibre: string | null; proprietaire: string;
  adresse: string | null; ville: string | null; dateCreation: string;
  typeConstruction: string; typeLabel: string; commercialId: string | null; commercial: string | null; description: string | null;
  statut: string; statutLabel: string;
  bloque: boolean; blocageMotif: string | null; blocagePar: string | null; blocageLe: string | null;
  supprime: boolean; suppressionMotif: string | null; suppressionPar: string | null; suppressionLe: string | null;
  creePar: string; createdAt: string;
  /** Forfait en DH/m² propre au projet ; null : la grille des forfaits s'applique. */
  forfaitPropre: number | null;
  /** Activité du projet : « post_tension », ou une activité réglée dans « Activités et étapes ». */
  activite: string;
};

export const TON_STATUT: Record<string, "neutre" | "violet" | "orange" | "vert"> = {
  cree: "neutre", etude: "violet", realisation: "orange", termine: "vert",
};
