// Types des écrans de paramétrage commercial (réponses de /api/commercial/parametres).

export type Region = { id: string; nom: string; ordre: number; actif: boolean; usages: number };
export type MembreEquipe = { userId: string; nom: string; regionId: string | null; initiales: string | null; dansStatistiques: boolean };
export type Disponible = { id: string; nom: string };
export type Valeur = {
  id: string; code: string; libelle: string; ordre: number; actif: boolean;
  activite: string | null; categorieArticleId: string | null; usages: number;
};
export type Service = { id: string; code: string; libelle: string; ordre: number; actif: boolean; fonctions: string[]; usages: number };
export type Concurrent = { id: string; nom: string; ville: string | null; usages: number };
export type Delais = {
  heuresH24: number; heuresH48: number; heuresPlus48h: number;
  joursVerification: number; joursActions: number; moisConservationAvis: number;
};
export type Fonction = { code: string; label: string };
/** Activité de PROGIX ou catégorie d'articles du négoce, proposées pour rattacher un produit d'intérêt. */
export type ChoixRattachement = { code?: string; id?: string; libelle: string; actif: boolean };

export type TypeListe = "source" | "segment" | "produit" | "motif_perte" | "nature_service";

export type Vue = {
  modifiable: boolean;
  regions: Region[];
  equipe: { membres: MembreEquipe[]; disponibles: Disponible[] };
  listes: Record<TypeListe, Valeur[]>;
  services: Service[];
  concurrents: Concurrent[];
  delais: Delais;
  fonctions: Fonction[];
  activites: ChoixRattachement[];
  categories: ChoixRattachement[];
};

/** Listes paramétrables, dans l'ordre d'affichage. */
export const LISTES: { type: TypeListe; label: string; aide: string }[] = [
  { type: "source", label: "Sources", aide: "Origine d'un prospect ou d'une affaire (salon, prospection terrain, appel d'offres...)." },
  { type: "segment", label: "Segments", aide: "Catégorie de clientèle d'un prospect (négociant, BTP, promoteur...)." },
  { type: "produit", label: "Produits d'intérêt", aide: "Produits qu'un prospect ou une affaire peut viser. L'activité de PROGIX et la catégorie d'articles correspondantes, si elles existent, servent aux statistiques." },
  { type: "motif_perte", label: "Motifs de perte", aide: "Raison choisie à la clôture d'une affaire ratée." },
  { type: "nature_service", label: "Natures de service", aide: "Natures de réclamation liées au service (retard de livraison, qualité des factures...)." },
];
