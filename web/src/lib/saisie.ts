/**
 * Saisie en cours non enregistrée dans la page (décidé le 2026-12-02). Une frappe dans un champ la signale ; un enregistrement
 * réussi auprès du serveur (toute requête autre qu'une lecture) la remet à zéro. Tant qu'elle existe, une modification
 * faite ailleurs ne recharge pas l'écran d'office : un avis propose d'actualiser, pour ne rien effacer.
 */
let enCours = false;

/** Identifiant de cette fenêtre du navigateur, joint à chaque appel : un avis de modification venant d'elle-même se reconnaît. */
export const FENETRE = typeof crypto !== "undefined" && "randomUUID" in crypto ? crypto.randomUUID() : Math.random().toString(36).slice(2);

export const saisieEnCours = () => enCours;
export const signalerSaisie = () => { enCours = true; };
export const saisieEnregistree = () => { enCours = false; };

/** Les champs de recherche et de filtre ne sont pas des saisies à protéger. */
export function estChampDeRecherche(el: EventTarget | null) {
  if (!(el instanceof HTMLElement)) return true;
  if (el instanceof HTMLInputElement && (el.type === "search" || el.type === "checkbox" && !el.closest("[role=dialog], form, table"))) return true;
  const indice = `${el.getAttribute("placeholder") ?? ""} ${el.getAttribute("aria-label") ?? ""}`.toLowerCase();
  return indice.includes("recherch") || indice.includes("filtr") || !!el.closest("[data-sans-saisie]");
}
