export type Compteur = { type: string; label: string; nb: number };

export type PartenaireListItem = {
  id: string; type: string; typeLabel: string; nature: "morale" | "physique" | "autre"; nom: string;
  identifiant: string | null; ville: string | null; telephone: string | null; email: string | null;
  exonereTva: boolean; archive: boolean; nbContacts: number; entiteGroupe: string | null; aVerifier: boolean;
};

export type Contact = { id?: string | null; nom: string; fonction: string | null; telephone: string | null; email: string | null };

export type PartenaireForm = {
  type: string; nature: "morale" | "physique" | "autre";
  raisonSociale: string; ice: string; rc: string; identifiantFiscal: string; patente: string;
  civilite: string; nomFamille: string; prenom: string; cin: string; nationalite: string;
  dateNaissance: string; lieuNaissance: string;
  adresse: string; ville: string; telephone: string; email: string;
  exonereTva: boolean; attestationNumero: string; attestationExpiration: string; contacts: Contact[];
};

export const FORM_VIDE: PartenaireForm = {
  type: "client_final", nature: "morale",
  raisonSociale: "", ice: "", rc: "", identifiantFiscal: "", patente: "",
  civilite: "M.", nomFamille: "", prenom: "", cin: "", nationalite: "Marocaine", dateNaissance: "", lieuNaissance: "",
  adresse: "", ville: "", telephone: "", email: "", exonereTva: false, attestationNumero: "", attestationExpiration: "", contacts: [],
};

/**
 * Type des partenaires qui ne sont que maîtres d'ouvrage (décision D12). Type non exclusif : le maître d'ouvrage d'un projet ou d'une affaire
 * se choisit parmi tous les partenaires, quel que soit leur type. La liste des types et leurs libellés vient du serveur (`/partenaires/compteurs`).
 */
export const TYPE_MAITRE_OUVRAGE = "maitre_ouvrage";

/** Types qui font d'un partenaire un client (BUSINESS_RULES 14) ; tout client d'un projet en est un aussi. */
export const TYPES_CLIENT: readonly string[] = ["client_final", "entreprise_construction"];
