// Types communs des écrans du module Commercial. Fichier gelé après le lot 0 : chaque lot déclare ses autres types dans son dossier.

/** Valeur d'une liste paramétrable (source, segment, produit, motif de perte, nature de service). */
export type ValeurListe = { code: string; libelle: string; actif: boolean };

/** Personne proposée (commercial, technicien d'étude, responsable d'une réclamation). */
export type Personne = { id: string; nom: string };

/**
 * Coordonnée telle que l'API la renvoie : sans le droit « com_coordonnees », la valeur est nulle et « masquee » vaut vrai
 * quand une valeur existe (elle ne se lit pas, mais une valeur vide peut être complétée).
 */
export type Coordonnee = { valeur: string | null; masquee: boolean };

/** Fiche commerciale résumée (listes, choix d'un client). */
export type FicheResume = {
  id: string;
  partenaireId: string | null;
  raisonSociale: string;
  statut: "prospect" | "client";
  statutProspect: string;
  ville: string | null;
  commercialNom: string | null;
};

/** Affaire résumée (listes, liens). */
export type AffaireResume = {
  id: string;
  code: string;
  entite: string;
  projet: string;
  client: string;
  commercialNom: string;
  statut: string;
  caEstime: number | null;
};

/** Avis de la cloche (même format que /notifications/etapes). */
export type AvisCommercial = { id: string; genre: "a_valider" | "affecte" | "alerte"; le: string; titre: string; texte: string; par: string | null; lien: string; lu: boolean };
