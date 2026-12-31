import type { CommercialPropose } from "@/components/options-commerciaux";
export type Ref = { code: string; label: string; actif?: boolean };
/** Type d'ouvrage (mêmes codes que le serveur) : dalles, le cas courant, ou poutres en post-tension. */
export const TYPES_OUVRAGE = [{ code: "post_tension", label: "Post-Tension" }, { code: "poutre_post_tension", label: "Poutre Post-Tension" }];
export const POUTRE = "poutre_post_tension";
export const libelleOuvrage = (code: string) => TYPES_OUVRAGE.find((t) => t.code === code)?.label ?? code;
export type Referentiel = { entites: Ref[]; types: Ref[]; statuts: Ref[]; commerciaux: CommercialPropose[] };

export type ProjetListItem = {
  id: string; code: string; libelle: string; client: string; ville: string | null; dateCreation: string; entite: string;
  typeConstruction: string; typeLabel: string; typeOuvrage: string; statut: string; statutLabel: string;
  bloque: boolean; supprime: boolean; suppressionInfo: string | null; nbDalles: number; surface: number; /** Ingénieur d'exécution. */ ingenieurs: string; ingenieurEtude: string; dallesRealisees: number;
};

export type ProjetListe = {
  items: ProjetListItem[]; total: number; page: number; pageSize: number;
  compteurs: { statut: string; label: string; nb: number }[];
  /** Dessinateur en chef : la liste ne montre que les projets de plans d'exécution. */
  limiteAuxPlans?: boolean;
  /** Ingénieur : la liste ne montre que ses projets. */
  limiteAMesProjets?: boolean;
};

export type ProjetDetail = {
  id: string; code: string; libelle: string; entite: string; entiteLabel: string;
  clientId: string; client: string; proprietaireId: string | null; proprietaireLibre: string | null; proprietaire: string;
  adresse: string | null; ville: string | null; dateCreation: string;
  typeConstruction: string; typeLabel: string; typeOuvrage: string; commercialId: string | null; commercial: string | null; description: string | null;
  statut: string; statutLabel: string;
  bloque: boolean; blocageMotif: string | null; blocagePar: string | null; blocageLe: string | null;
  supprime: boolean; suppressionMotif: string | null; suppressionPar: string | null; suppressionLe: string | null;
  creePar: string; createdAt: string;
  /** Forfait en DH/m² propre au projet ; null : la grille des forfaits s'applique. */
  forfaitPropre: number | null;
  /** Faux pour un ingénieur sur le projet d'un autre : la fiche se lit sans se modifier. */
  peutModifier: boolean;
};

export const TON_STATUT: Record<string, "neutre" | "violet" | "orange" | "vert"> = {
  cree: "neutre", etude: "violet", realisation: "orange", termine: "vert",
};
