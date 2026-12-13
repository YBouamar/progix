// Types de l'écran du carnet : réponse de GET /api/commercial/carnet (lot 10, voir docs/commercial/regles-lot-10.md).

export type MoisGrille = { annee: number; mois: number };

export type LigneCarnet = {
  affaireId: string; code: string; projet: string | null; entite: string; ficheId: string; partenaireId: string | null; client: string;
  commercialId: string; commercialNom: string; initiales: string | null; dateAccroche: string | null;
  origine: "pieces" | "estime"; estimeARelier: boolean;
  commande: number; livre: number; reste: number;
  /** previsions[i] correspond à mois[i]. */
  previsions: number[]; prevuApres: number; nonPlanifie: number; peutModifier: boolean;
};

export type VueCarnet = {
  arreteAu: string; entite: string | null; commercialId: string | null;
  mois: MoisGrille[]; lignes: LigneCarnet[];
  totaux: {
    affaires: number; commande: number; livre: number; reste: number; previsions: number[]; prevuApres: number; nonPlanifie: number;
    estimeARelier: { nombre: number; montant: number };
  };
  caTroisMois: { du: string; au: string; montant: number; moyenMensuel: number };
  /** Reste à livrer en mois de CA ; nul sans CA. */
  visibilite: number | null;
  commerciaux: { id: string; nom: string }[];
  peutModifier: boolean;
};

export const MOIS_COURTS = ["janv.", "févr.", "mars", "avr.", "mai", "juin", "juil.", "août", "sept.", "oct.", "nov.", "déc."];
