"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { usePathname } from "next/navigation";
import { RefreshCw } from "lucide-react";
import { estChampDeRecherche, FENETRE, saisieEnCours, saisieEnregistree, signalerSaisie } from "./saisie";

/**
 * Mises à jour en direct (décidé le 2026-12-02). Le serveur annonce chaque enregistrement sur /api/evenements par des sujets
 * (« projet:…, dalle:…, devis:…, client:…, type:Facture ») ; chaque écran ouvert s'abonne aux siens et se recharge.
 * Une saisie non enregistrée n'est jamais effacée : l'écran affiche alors un avis « Actualiser ».
 */
type Abonne = { filtre: (sujets: string[]) => boolean; rappel: (deCetteFenetre: boolean) => void };
const abonnes = new Set<Abonne>();

/** Événement de fenêtre : la cloche demande à la fiche affichée d'ouvrir sa messagerie. */
export const OUVRIR_MESSAGERIE = "progix:ouvrir-messagerie";

const TYPES_MESSAGERIE = ["type:Remarque", "type:RemarqueTrace", "type:RemarqueDalle", "type:Conversation", "type:LectureConversation"];

/**
 * Vrai si l'avis ne concerne que les messages (d'un projet ou entre utilisateurs), les remarques de dalle ou leur lecture (2026-12-22) : leurs composants les suivent eux-mêmes,
 * le reste de l'écran n'a pas à se recharger pour un message.
 */
export function messagerieSeule(sujets: string[]) {
  const types = sujets.filter((s) => s.startsWith("type:"));
  return types.length > 0 ? types.every((t) => TYPES_MESSAGERIE.includes(t)) : sujets.every((s) => s.startsWith("lecture:"));
}

/** Après une coupure du flux, des avis ont pu être perdus : tous les écrans se rechargent une fois. */
function toutRecharger() { for (const a of abonnes) a.rappel(false); }

/**
 * Abonne un écran aux modifications de ses sujets. Sujets : liste exacte (« projet:<id> »), ou fonction de filtre.
 * `recharger` relit les données de l'écran ; il reçoit vrai quand tous les avis regroupés viennent de cette fenêtre même
 * (l'écran est déjà à jour de sa propre action : inutile de refermer un panneau ouvert). Options : `delai` avant rechargement (ms), `retenir` signale une modification non
 * enregistrée propre à l'écran (en plus des frappes), `forcer` recharge même pendant une saisie (listes : leurs formulaires
 * gardent leurs propres valeurs). Renvoie l'avis à afficher quand une saisie en cours a retenu le rechargement.
 */
export function useActualisation(sujets: string[] | ((s: string[]) => boolean) | null, recharger: (deCetteFenetre: boolean) => void,
  { delai = 700, retenir, forcer = false }: { delai?: number; retenir?: () => boolean; forcer?: boolean } = {}) {
  const [enAttente, setEnAttente] = useState(false);
  const rappel = useRef(recharger);
  rappel.current = recharger;
  const filtre = useRef(sujets);
  filtre.current = sujets;
  const garde = useRef(retenir);
  garde.current = retenir;
  const cle = sujets === null ? "" : typeof sujets === "function" ? "fonction" : [...sujets].sort().join("|");

  useEffect(() => {
    if (!cle) return;
    let minuteur: ReturnType<typeof setTimeout> | undefined;
    let toutesDIci = true;
    const a: Abonne = {
      filtre: (s) => {
        const f = filtre.current;
        if (!f) return false;
        return typeof f === "function" ? f(s) : s.some((x) => f.includes(x));
      },
      rappel: (dIci) => {
        clearTimeout(minuteur);
        toutesDIci = toutesDIci && dIci;
        // Plusieurs enregistrements rapprochés ne donnent qu'un rechargement.
        minuteur = setTimeout(() => {
          const dIciSeulement = toutesDIci;
          toutesDIci = true;
          // Sa propre action ne bloque rien : la saisie vient d'être enregistrée par cette fenêtre.
          if (!forcer && !dIciSeulement && (saisieEnCours() || garde.current?.())) setEnAttente(true); else rappel.current(dIciSeulement);
        }, delai);
      },
    };
    abonnes.add(a);
    return () => { abonnes.delete(a); clearTimeout(minuteur); };
  }, [cle, delai, forcer]);

  const actualiser = useCallback(() => { setEnAttente(false); saisieEnregistree(); rappel.current(false); }, []);
  return { enAttente, actualiser };
}

/**
 * Compteur qui avance à chaque modification correspondant au filtre (par défaut : toutes, sauf les messages), après un délai : à mettre dans les
 * dépendances d'un chargement pour qu'il se refasse, sans vider l'écran (tableaux de bord, synthèses en lecture seule).
 */
export function useRelecture(filtre: ((s: string[]) => boolean) | null = (s) => !messagerieSeule(s), delai = 3000) {
  const [n, setN] = useState(0);
  useActualisation(filtre, () => setN((x) => x + 1), { delai, forcer: true });
  return n;
}

/** Avis affiché quand une modification faite ailleurs attend, parce qu'une saisie est en cours sur l'écran. */
export function AvisActualisation({ visible, onActualiser, sujet = "cet écran" }: { visible: boolean; onActualiser: () => void; sujet?: string }) {
  if (!visible) return null;
  return (
    <div role="status" className="mb-4 flex flex-wrap items-center gap-3 rounded-xl border border-marine/20 bg-marine/5 px-4 py-2.5 text-[13px]">
      <RefreshCw size={15} className="text-marine" aria-hidden />
      <span>Des modifications ont été enregistrées sur {sujet} depuis son ouverture. Actualiser efface votre saisie non enregistrée.</span>
      <button type="button" onClick={onActualiser} className="ml-auto cursor-pointer rounded-lg bg-marine px-3 py-1 font-semibold text-white hover:bg-marine/90">Actualiser</button>
    </div>
  );
}

const VERSION = process.env.NEXT_PUBLIC_VERSION ?? "";

/**
 * Écoute du flux des modifications et de la version déployée, une fois pour toute l'application connectée.
 * Nouvelle version : un bandeau propose de recharger, et l'application se recharge d'elle-même au prochain changement de page.
 */
export function TempsReel() {
  const pathname = usePathname();
  const [nouvelleVersion, setNouvelleVersion] = useState(false);
  const premierePage = useRef(pathname);

  // Frappe dans un champ (hors recherche) : saisie en cours à protéger.
  useEffect(() => {
    const surSaisie = (e: Event) => { if (!estChampDeRecherche(e.target)) signalerSaisie(); };
    document.addEventListener("input", surSaisie, true);
    return () => document.removeEventListener("input", surSaisie, true);
  }, []);

  // Flux des modifications ; reconnexion automatique du navigateur, puis rechargement de tous les écrans abonnés.
  useEffect(() => {
    if (typeof EventSource === "undefined") return;
    let coupe = false;
    const flux = new EventSource("/api/evenements");
    flux.onmessage = (m) => {
      try {
        const { sujets, origine } = JSON.parse(m.data) as { sujets: string[]; origine: string | null };
        for (const a of abonnes) if (a.filtre(sujets)) a.rappel(origine === FENETRE);
      } catch { /* avis illisible : ignoré */ }
    };
    flux.onerror = () => { coupe = true; };
    flux.onopen = () => { if (coupe) { coupe = false; toutRecharger(); } };
    return () => flux.close();
  }, []);

  // Version déployée : vérifiée à l'ouverture, toutes les 5 minutes et au retour sur l'onglet.
  useEffect(() => {
    if (!VERSION) return;
    const verifier = () => fetch("/version", { cache: "no-store" }).then((r) => r.ok ? r.json() : null)
      .then((v: { version?: string } | null) => { if (v?.version && v.version !== VERSION) setNouvelleVersion(true); }).catch(() => undefined);
    verifier();
    const minuteur = setInterval(verifier, 5 * 60 * 1000);
    const auRetour = () => { if (document.visibilityState === "visible") verifier(); };
    document.addEventListener("visibilitychange", auRetour);
    return () => { clearInterval(minuteur); document.removeEventListener("visibilitychange", auRetour); };
  }, []);

  // Au changement de page suivant, la nouvelle version se charge d'elle-même, sauf saisie en cours.
  useEffect(() => {
    if (nouvelleVersion && pathname !== premierePage.current && !saisieEnCours()) window.location.reload();
    premierePage.current = pathname;
  }, [pathname, nouvelleVersion]);

  if (!nouvelleVersion) return null;
  return (
    <div role="status" className="fixed inset-x-0 bottom-24 z-50 mx-auto flex w-fit md:bottom-4 max-w-[calc(100%-2rem)] flex-wrap items-center gap-3 rounded-xl bg-[#14213d] px-4 py-2.5 text-[13px] text-white shadow-lg">
      <RefreshCw size={15} aria-hidden />
      <span>Une nouvelle version de PROGIX est installée.</span>
      <button type="button" onClick={() => window.location.reload()} className="cursor-pointer rounded-lg bg-white px-3 py-1 font-semibold text-[#14213d] hover:bg-white/90">Recharger</button>
    </div>
  );
}
