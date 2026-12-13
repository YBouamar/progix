// Types des écrans du recouvrement : réponses de /api/commercial/recouvrement et /api/commercial/impayes (lot 10, voir docs/commercial/regles-lot-10.md).

export type Solde = {
  /** tranches[i] correspond à tranches[i] de la vue. */
  tranches: number[]; echu: number; dontImpayes: number; dontEffets: number; blNonFactures: number; factures: number; plus60: number; total: number;
};

export type Tranche = { code: string; libelle: string };

export type LigneBalance = {
  partenaireId: string; entite: string; ficheId: string | null; client: string; codeClient: string | null;
  commercialId: string | null; commercialNom: string | null; assurance: number | null; plafond: number | null; depassePlafond: boolean;
  solde: Solde; recouvre7j: number | null; effetsRecus7j: number | null; impayes: number; totalCompare: number | null;
};

export type VueBalance = {
  arreteAu: string; photo: boolean; entite: string | null; comparer: string | null; tranches: Tranche[];
  lignes: LigneBalance[];
  parCommercial: { commercialId: string | null; nom: string; solde: Solde; recouvre7j: number }[];
  totaux: Solde;
  indicateurs: {
    total: number; plus60: number; echu: number; dontImpayes: number; dontEffets: number; impayesEnCours: number | null; nombreImpayes: number | null;
    recouvre7j: number | null; effetsRecus7j: number | null; plafondsDepasses: number; totalCompare: number | null;
  };
  commerciaux: { id: string; nom: string }[];
  peutCommenter: boolean;
};

export type Impaye = {
  source: string; id: string; entite: string; partenaireId: string; client: string; ficheId: string | null; projetId: string | null;
  mode: string; reference: string | null; montant: number; dateReglement: string; retourneLe: string; motif: string | null; regularise: boolean;
  joursDepuisRetour: number; suivis: number; dernierSuivi: { commentaire: string; par: string; le: string } | null;
};
export type VueImpayes = { total: number; items: Impaye[]; peutCommenter: boolean };

export type Suivi = { id: string; commentaire: string; parId: string; par: string; le: string };
export type VueSuivi = { retour: Omit<Impaye, "ficheId" | "joursDepuisRetour" | "suivis" | "dernierSuivi">; suivis: Suivi[]; peutCommenter: boolean };

export type Reglement = {
  source: string; id: string; entite: string; partenaireId: string; client: string; projetId: string | null;
  date: string; mode: string; montant: number; compteDansRecouvre: boolean;
};
export type VueReglements = { du: string; au: string; entite: string | null; recouvre: number; effetsRecus: number; items: Reglement[] };

export type PieceRelance = {
  source: string; type: string; id: string; numero: string; entite: string; projetId: string | null; date: string; echeance: string | null;
  age: number; tranche: string | null; joursRetard: number; reste: number; effetsEnPortefeuille: number;
};
export type RetourRelance = {
  source: string; id: string; entite: string; mode: string; reference: string | null; montant: number;
  dateReglement: string; retourneLe: string; motif: string | null; regularise: boolean;
};
export type VueRelance = {
  partenaireId: string; client: string; ficheId: string | null; entite: string | null;
  societes: { entite: string; codeClient: string | null; plafond: number | null; assurance: number | null; depassePlafond: boolean; solde: Solde }[];
  pieces: PieceRelance[]; retours: RetourRelance[];
};

export const MODES_REGLEMENT: Record<string, string> = {
  cheque: "Chèque", virement: "Virement", effet: "Effet", especes: "Espèces", carte: "Carte", prelevement: "Prélèvement",
};
export const libelleMode = (m: string) => MODES_REGLEMENT[m] ?? m.charAt(0).toUpperCase() + m.slice(1).replace(/_/g, " ");

export const TYPES_PIECE: Record<string, string> = { facture: "Facture", bl_non_facture: "Bon non facturé", bl: "Bon de livraison", avoir: "Avoir" };
