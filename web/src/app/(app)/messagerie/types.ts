export type Personne = { id: string; nom: string; fonction: string };
export type Participant = { id: string; nom: string; fonction: string | null; actif: boolean; gerant: boolean };
export type Ligne = {
  id: string; groupe: boolean; nom: string | null; autre: Participant | null; participants: number; sourdine: boolean; nonLus: number;
  dernier: { date: string; texte: string; deMoi: boolean; auteur: string; evenement: boolean } | null;
};
export type Detail = {
  id: string; groupe: boolean; nom: string | null; autre: Participant | null; participants: Participant[]; sourdine: boolean;
  gestes: { ecrire: boolean; gerer: boolean; quitter: boolean };
};
export type Joint = { id: string; nom: string; taille: number; contentType: string };
export type Message = {
  id: string; numero: number; date: string; evenement: boolean; auteurId: string; auteur: string; deMoi: boolean;
  /** Identifiant d'envoi, pour ses propres messages seulement. */
  cle: string | null; texte: string | null; supprime: boolean; fichiers: Joint[];
};
/** `vuNumero` : à deux, dernier message lu par l'autre ; absent dans un groupe. */
export type PageFil = { items: Message[]; suite: boolean; supprimes: number[]; luNumero: number; vuNumero: number | null };

/** À qui l'on écrit : une conversation, ou une personne avec qui elle n'existe pas encore. */
export type Cible = { conversation: string } | { personne: string };
export const cleCible = (c: Cible) => ("conversation" in c ? `c:${c.conversation}` : `p:${c.personne}`);
export const routeEnvoi = (c: Cible) => ("conversation" in c ? `/conversations/${c.conversation}/messages` : `/conversations/directes/${c.personne}/messages`);

/** Fichier joint à un message en préparation. */
export type Piece = { cle: string; id?: string; nom: string; taille: number; pct: number; erreur?: string };
/** Message en préparation : gardé le temps de la page, jamais sur l'appareil. */
export type Brouillon = { texte: string; depotId?: string; pieces: Piece[]; erreur?: string };
export const VIDE: Brouillon = { texte: "", pieces: [] };
/** Message parti de l'écran, pas encore confirmé par le serveur. La clé reste la même d'un essai à l'autre : aucun doublon. */
export type Envoi = { cle: string; texte: string; depotId?: string; fichiers: string[]; date: string; echec?: string };

export const TEXTE_MAX = 4000;
export const FICHIERS_MAX = 10;
export const NOM_MAX = 100;

/** Images que tous les navigateurs affichent ; tout autre fichier se télécharge. */
export const estImage = (type: string) => ["image/jpeg", "image/png", "image/webp", "image/gif"].includes(type);

const plat = (s: string) => s.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();
/** Recherche sans accents ni majuscules, mot par mot. */
export const correspond = (q: string, ...textes: (string | null | undefined)[]) => {
  const dans = plat(textes.filter(Boolean).join(" "));
  return plat(q).split(/\s+/).every((mot) => dans.includes(mot));
};

export const heure = (iso: string) => new Date(iso).toLocaleTimeString("fr-FR", { hour: "2-digit", minute: "2-digit" });
export const jour = (iso: string) => new Date(iso).toLocaleDateString("fr-FR", { weekday: "long", day: "numeric", month: "long", year: "numeric" });
/** Dans la liste : l'heure aujourd'hui, « Hier », sinon la date. */
export function quand(iso: string) {
  const d = new Date(iso), hier = new Date();
  if (d.toDateString() === hier.toDateString()) return heure(iso);
  hier.setDate(hier.getDate() - 1);
  return d.toDateString() === hier.toDateString() ? "Hier" : d.toLocaleDateString("fr-FR", { day: "2-digit", month: "2-digit", year: "2-digit" });
}
