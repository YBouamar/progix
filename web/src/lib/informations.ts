/** Champs d'un client ou partenaire, communs à l'import Word, au formulaire public et au suivi des informations reçues. */
export type Champ = { cle: string; label: string; large?: boolean; requis?: boolean; type?: string; inputMode?: "numeric" | "tel" | "email"; max: number; choix?: string[] };

export const CHAMPS_MORALE: Champ[] = [
  { cle: "raisonSociale", label: "Raison sociale", large: true, requis: true, max: 200 },
  { cle: "ice", label: "ICE", inputMode: "numeric", max: 20 },
  { cle: "rc", label: "Registre de commerce", max: 50 },
  { cle: "identifiantFiscal", label: "Identifiant fiscal", max: 30 },
  { cle: "patente", label: "Patente", max: 30 },
];
export const CHAMPS_PHYSIQUE: Champ[] = [
  { cle: "civilite", label: "Civilité", choix: ["M.", "Mme"], max: 10 },
  { cle: "cin", label: "CIN", max: 20 },
  { cle: "prenom", label: "Prénom", requis: true, max: 100 },
  { cle: "nomFamille", label: "Nom", requis: true, max: 100 },
  { cle: "nationalite", label: "Nationalité", max: 60 },
  { cle: "dateNaissance", label: "Date de naissance", type: "date", max: 10 },
  { cle: "lieuNaissance", label: "Lieu de naissance", large: true, max: 100 },
];
export const CHAMPS_COORDONNEES: Champ[] = [
  { cle: "adresse", label: "Adresse", large: true, max: 300 },
  { cle: "ville", label: "Ville", max: 100 },
  { cle: "telephone", label: "Téléphone", type: "tel", inputMode: "tel", max: 30 },
  { cle: "email", label: "E-mail", type: "email", inputMode: "email", large: true, max: 200 },
];

export const LABELS: Record<string, string> = Object.fromEntries(
  [...CHAMPS_MORALE, ...CHAMPS_PHYSIQUE, ...CHAMPS_COORDONNEES].map((c) => [c.cle, c.label]).concat([["identite", "Identité"], ["nom", "Nom"]]));

/** Partenaires cités par le client, avec le nom de leur champ dans l'envoi. */
export const PARTENAIRES: { cle: "bureauEtudes" | "bureauControle" | "architecte" | "laboratoire"; label: string }[] = [
  { cle: "bureauEtudes", label: "Bureau d'études techniques" },
  { cle: "bureauControle", label: "Bureau de contrôle" },
  { cle: "architecte", label: "Architecte" },
  { cle: "laboratoire", label: "Laboratoire" },
];
