import { plusJours, type EvenementAgenda } from "@/components/agenda";
import { formatDate } from "@/lib/utils";

export type Alerte = "aucune" | "proche" | "retard";
export type Etat = "en_attente" | "en_cours" | "realisee" | "annulee";
export type Priorite = "basse" | "normale" | "haute";
export type Personne = { id: string; nom: string };
export type ProjetLie = { id: string; code: string; libelle: string; supprime: boolean; /** La personne peut consulter ce projet : le lien s'affiche. */ ouvrable: boolean };
export type ProjetChoix = { id: string; code: string; libelle: string };
export type Gestes = Record<"modifier" | "annuler" | "rouvrir" | "attente" | "commencer" | "realiser" | "revenir", boolean>;

export type Tache = {
  id: string; titre: string; etat: Etat; etatLabel: string; priorite: Priorite; prioriteLabel: string; echeance: string | null; heure: string | null; alerte: Alerte;
  termineeLe: string | null; createur: Personne; responsable: Personne; acteurs: Personne[]; projet: ProjetLie | null; commentaires: number; gestes: Gestes;
};

export type TacheDetail = Omit<Tache, "commentaires"> & {
  visible: true; version: number; description: string | null; creeLe: string; termineePar: string | null; annulationMotif: string | null;
  commentaires: { id: string; auteurId: string; auteur: string; texte: string; le: string }[];
};
/** Réponse à qui vient de se retirer de la tâche : il ne la voit plus. */
export type Retiree = { id: string; visible: false };

export type ListeTaches = { items: Tache[]; total: number; page: number; pageSize: number; compteurs: { retard: number; aujourdhui: number }; aujourdhui: string };
export type JourTaches = { retard: Tache[]; aujourdhui: Tache[]; enCours: Tache[]; terminees: Tache[]; jour: string };
export type ReferentielTaches = {
  personnes: (Personne & { fonction: string })[]; projets: ProjetChoix[]; etats: { code: Etat; label: string }[]; priorites: { code: Priorite; label: string }[];
};

export const TON_ETAT: Record<Etat, "neutre" | "violet" | "vert"> = { en_attente: "neutre", en_cours: "violet", realisee: "vert", annulee: "neutre" };
/** La couleur ne porte jamais seule l'information. */
export const TEXTE_ALERTE: Record<Alerte, string> = { aucune: "", proche: "Dans les 24 h", retard: "En retard" };
export const TEINTE: Record<Alerte, string> = { aucune: "", proche: "font-bold text-orange-texte", retard: "font-bold text-rouge-texte" };
export const estOuverte = (t: { etat: Etat }) => t.etat === "en_attente" || t.etat === "en_cours";

export function quand(t: { echeance: string | null; heure: string | null }, aujourdhui: string) {
  if (!t.echeance) return "Sans échéance";
  return `${t.echeance === aujourdhui ? "Aujourd'hui" : t.echeance === plusJours(aujourdhui, 1) ? "Demain" : formatDate(t.echeance)}${t.heure ? ` à ${t.heure}` : ""}`;
}

/** Clé d'une création : un double clic ou un nouvel essai réseau rend la même tâche. */
export function nouvelleCle() {
  if (typeof crypto.randomUUID === "function") return crypto.randomUUID();
  const o = crypto.getRandomValues(new Uint8Array(16));
  o[6] = (o[6] & 15) | 64; o[8] = (o[8] & 63) | 128;
  const h = Array.from(o, (x) => x.toString(16).padStart(2, "0")).join("");
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}

export const enEvenement = (t: Tache, ouvrir: (id: string) => void): EvenementAgenda => ({
  cle: t.id, jour: t.echeance, titre: t.heure ? `${t.heure} ${t.titre}` : t.titre, detail: `${TEXTE_ALERTE[t.alerte] || t.etatLabel} · ${t.responsable.nom}`,
  ton: t.alerte !== "aucune" ? t.alerte : t.etat === "realisee" ? "envoyee" : t.etat === "annulee" ? "annulee" : "autre", barre: !estOuverte(t), onOuvrir: () => ouvrir(t.id),
});
