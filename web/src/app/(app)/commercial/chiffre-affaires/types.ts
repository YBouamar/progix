// Types des écrans « CA commercial » : réponses de /api/commercial/chiffre-affaires (lot 9a, voir docs/commercial/regles-lot-9a.md).

export const MOIS_LONGS = ["Janvier", "Février", "Mars", "Avril", "Mai", "Juin", "Juillet", "Août", "Septembre", "Octobre", "Novembre", "Décembre"];
export const DECADES = ["1re décade", "2e décade", "3e décade"];

/** Période et société choisies en haut de l'écran, communes aux onglets. */
export type Periode = { annee: number; mois: number; entite: string };

export type TotalCommercial = { commercialId: string | null; nom: string; montant: number; decades: number[] };
export type TotalActivite = { activite: string; libelle: string; montant: number };
export type ClientDecades = {
  partenaireId: string; entite: string; nom: string; ficheId: string | null; codeClient: string | null; region: string | null;
  commercialId: string | null; commercialNom: string; decades: number[]; total: number;
};
export type PieceCa = {
  source: string; type: string; id: string; numero: string; date: string; entite: string; partenaireId: string; client: string | null;
  activite: string; decade: number; montantHT: number; commercialId: string | null; commercialNom: string; origine: string; affaireId: string | null;
};
export type VueRealise = {
  annee: number; mois: number; entite: string | null; total: number; decades: number[];
  parCommercial: TotalCommercial[]; parActivite: TotalActivite[]; clients: ClientDecades[]; pieces: PieceCa[];
};

export type RegionPrevue = { id: string; nom: string; actif: boolean; decades: (number | null)[] };
export type VuePrevisions = { annee: number; mois: number; entite: string | null; modifiable: boolean; regions: RegionPrevue[]; total: number };

export type CelluleSuivi = { reel: number; prevu: number; ecart: number | null; aVenir: boolean };
export type LigneSuivi = { regionId: string | null; nom: string; total: boolean; cellules: CelluleSuivi[] };
export type VueSuivi = { annee: number; mois: number; entite: string | null; colonnes: string[]; lignes: LigneSuivi[] };

export type LigneAnnuelle = {
  partenaireId: string; entite: string; nom: string; ficheId: string | null; codeClient: string | null; region: string | null;
  commercialId: string | null; commercialNom: string | null; montants: number[]; historique: number[]; evolution: number | null;
};
export type VueAnnuelle = { entite: string | null; annees: number[]; totaux: number[]; totauxHistorique: number[]; lignes: LigneAnnuelle[] };

export type LigneHistorique = { id: string; partenaireId: string; nom: string; entite: string; annee: number; montant: number; importePar: string | null; importeLe: string };
export type VueHistorique = { entite: string | null; total: number; annees: { annee: number; montant: number; clients: number }[]; lignes: LigneHistorique[] };

export type StatutImportCa = "a_importer" | "a_remplacer" | "deja_importe" | "inconnu" | "erreur";
export type LigneImportCa = {
  numeros: number[]; libelle: string | null; partenaireId: string | null; client: string | null; annee: number | null; montant: number | null;
  statut: StatutImportCa; message: string | null; avertissement: string | null;
};
export type ResultatImportCa = {
  entite: string; confirme: boolean; importes: number; aImporter: number; aRemplacer: number; dejaImportes: number; inconnus: number; erreurs: number; lignes: LigneImportCa[];
};

/** Libellé de l'origine d'attribution d'une pièce (décision D2). */
export const ORIGINES: Record<string, string> = { affaire: "Affaire liée", projet: "Commercial du projet", titulaire: "Titulaire du client", non_affecte: "Non affecté" };

export const SOURCES_PIECE: Record<string, string> = { facture: "Facture", avoir: "Avoir" };
