// Types des écrans prospects, portefeuille et fiches (réponses de /api/commercial/prospects, /clients, /fiches ; lot 5).
import type { Coordonnee } from "../commun/types";

export type Choix = { code: string; libelle: string };
export type Commercial = { id: string; nom: string; entite: string | null };

/** Droits de l'écran, calculés par le serveur. */
export type DroitsProspects = {
  peutCreer: boolean; peutImporter: boolean; peutExporter: boolean; peutAffecter: boolean; peutArchiver: boolean; voitCoordonnees: boolean;
};

/** GET /commercial/prospects/options : listes du formulaire, commerciaux proposés et droits. */
export type OptionsProspect = {
  entiteParDefaut: string;
  sources: Choix[]; segments: Choix[]; produits: Choix[];
  commerciaux: Commercial[];
  droits: DroitsProspects;
};

export type Titulaire = { entite: string; commercialId: string; commercialNom: string };

export type LigneProspect = {
  id: string; partenaireId: string | null; raisonSociale: string; statut: string; statutProspect: string;
  source: string; sourceDetail: string | null; segment: string | null; ville: string | null; nature: string;
  contactNom: string | null; contactFonction: string | null; telephone: Coord; email: Coord;
  produitsInteret: string[]; archive: boolean; importRef: string | null; creeLe: string;
  commercialNom: string | null; titulaires: Titulaire[];
  derniereActivite: { date: string; contenu: string } | null;
  affaires: number;
};
type Coord = Coordonnee;

export type ListeProspects = {
  total: number;
  compteurs: {
    actifs: number; nouveauxMois: number; devenusClientsAnnee: number;
    parSource: { source: string; nombre: number }[];
    parStatut: { statut: string; nombre: number }[];
  };
  droits: DroitsProspects;
  coordonneesMasquees: boolean;
  items: LigneProspect[];
};

/** Partenaire existant proposé à la place d'un doublon. */
/** Un partenaire trouvé par son seul téléphone arrive sans identifiant ni nom pour qui ne voit pas les coordonnées (technico-commercial). */
export type PartenaireProche = { id: string | null; nom: string; type: string | null; typeLabel?: string | null; ville: string | null; motif: string };
export type DoublonsPartenaires = { bloquants: PartenaireProche[]; probables: PartenaireProche[] };

export const MOTIFS_DOUBLON: Record<string, string> = { ice: "même ICE", cin: "même CIN", nom: "même nom", telephone: "même téléphone" };

/** Libellé d'un code dans une liste (le code lui-même si la valeur n'existe plus). */
export const libelleDe = (liste: Choix[] | undefined, code: string | null | undefined) =>
  code ? liste?.find((l) => l.code === code)?.libelle ?? code : "";

/** Référentiels de GET /commercial/parametres/referentiels (listes, régions, équipe). */
export type Referentiels = {
  listes: Record<string, { code: string; libelle: string; actif: boolean }[]>;
  regions: { id: string; nom: string; actif: boolean }[];
  equipe: { userId: string; nom: string }[];
};
