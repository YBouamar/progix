// Types des écrans « Objectifs » : réponse de GET /api/commercial/objectifs (lot 9a, voir docs/commercial/regles-lot-9a.md).

export const MOIS_COURTS = ["Janv.", "Févr.", "Mars", "Avr.", "Mai", "Juin", "Juil.", "Août", "Sept.", "Oct.", "Nov.", "Déc."];
export const MOIS_LONGS = ["Janvier", "Février", "Mars", "Avril", "Mai", "Juin", "Juillet", "Août", "Septembre", "Octobre", "Novembre", "Décembre"];

export type StatCommercial = {
  commercialId: string; nom: string; initiales: string | null;
  objectif: number; attendu: number; realise: number; ecart: number; realisation: number;
  gagnees: number; ratees: number; cloturees: number; conversion: number;
  enCours: number; prospectsConvertis: number; caMois: number;
};

export type EtapeEntonnoir = { code: string; libelle: string; nombre: number; taux: number | null; part: number };
export type MotifPerte = { motif: string; libelle: string; nombre: number };

export type DetailCommercial = {
  commercialId: string; nom: string; objectif: number; objectifMensuel: number;
  objectifs: { entite: string; montant: number }[];
  mensuel: number[]; entonnoir: EtapeEntonnoir[]; motifs: MotifPerte[];
};

export type TotauxEquipe = {
  objectif: number; attendu: number; realise: number; ecart: number; realisation: number;
  gagnees: number; cloturees: number; conversion: number; caMois: number;
};

export type VueObjectifs = {
  annee: number; entite: string | null; arreteAu: string; prorata: number; peutModifier: boolean;
  commerciaux: StatCommercial[]; equipe: TotauxEquipe; horsEquipe: number; nonAffecte: number; total: number;
  detail: DetailCommercial | null;
};
