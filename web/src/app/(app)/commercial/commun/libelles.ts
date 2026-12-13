// Libellés et tons des codes du module Commercial (backend : Progix.Modules.Commercial/Domain/Constantes.cs).
// Fichier commun gelé après le lot 0 : un ajout passe par le coordinateur.

export type Ton = "neutre" | "orange" | "vert" | "rouge" | "violet";

export const STATUTS_AFFAIRE: Record<string, { label: string; ton: Ton }> = {
  contact: { label: "Contact", ton: "neutre" },
  en_etude: { label: "En étude", ton: "violet" },
  devis_remis: { label: "Devis remis", ton: "violet" },
  negociation: { label: "Négociation", ton: "orange" },
  accrochee: { label: "Accrochée", ton: "vert" },
  concretisee: { label: "Concrétisée", ton: "vert" },
  ratee: { label: "Ratée", ton: "rouge" },
};

/** Ordre du pipeline (« ratée » à part). */
export const PIPELINE = ["contact", "en_etude", "devis_remis", "negociation", "accrochee", "concretisee"] as const;

export const STATUTS_PROSPECT: Record<string, { label: string; ton: Ton }> = {
  nouveau: { label: "Nouveau", ton: "neutre" },
  a_qualifier: { label: "À qualifier", ton: "orange" },
  qualifie: { label: "Qualifié", ton: "violet" },
  abandonne: { label: "Abandonné", ton: "rouge" },
};

export const ETAPES_RECLAMATION: Record<string, { label: string; ton: Ton }> = {
  identification: { label: "Identification", ton: "neutre" },
  traitement: { label: "Traitement", ton: "orange" },
  verification: { label: "Vérification", ton: "violet" },
  analyse: { label: "Analyse", ton: "violet" },
  cloturee: { label: "Clôturée", ton: "vert" },
};

export const DELAIS_RECLAMATION: Record<string, string> = { h24: "24 h", h48: "48 h", plus_48h: "Plus de 48 h" };

export const ETAPES_OUVERTURE: Record<string, string> = {
  validation_manager: "Validation du manager commercial",
  revue_ressources: "Revue par la direction des ressources",
  saisie_comptabilite: "Saisie par la comptabilité client",
  terminee: "Compte ouvert",
  refusee: "Refusée",
};

export const STATUTS_PLAFOND: Record<string, { label: string; ton: Ton }> = {
  attente_dc: { label: "Avis du directeur commercial attendu", ton: "orange" },
  attente_direction: { label: "Décision de la direction attendue", ton: "orange" },
  accordee: { label: "Accordée", ton: "vert" },
  refusee: { label: "Refusée", ton: "rouge" },
};

export const TYPES_ACTIVITE: Record<string, string> = {
  appel: "Appel", visite_chantier: "Visite chantier", rendez_vous: "Rendez-vous", email: "Courriel", devis: "Devis", relance: "Relance",
  note: "Note", changement_statut: "Changement de statut",
};

/** Sociétés : seul le libellé s'affiche. */
export const SOCIETES: Record<string, string> = { APT: "Africa PT / MK4", BBR: "BECOMAR" };
