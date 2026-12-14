"use client";

import { useCallback, useEffect, useRef, useState } from "react";

/** Largeur réservée à un sous-menu : au-delà du bord droit de l'écran, il s'aligne sur la droite de son bouton. */
const LARGEUR_MENU = 260;

const boutonDe = (el: HTMLElement | null) => el?.querySelector<HTMLElement>("[aria-expanded]");
const liensDe = (el: HTMLElement | null) => Array.from(el?.querySelectorAll<HTMLElement>("[data-sous-menu] a, [data-sous-menu] button") ?? []);

/**
 * Sous-menu déroulant d'un bouton (menu horizontal, menu du compte) : se ferme au clic dehors et à Échap (le focus revient au bouton),
 * les flèches parcourent ses liens. `ref` va sur le conteneur qui englobe le bouton et le sous-menu.
 */
export function useDeroulant<T extends HTMLElement = HTMLDivElement>() {
  const [ouvert, setOuvert] = useState(false);
  const [aDroite, setADroite] = useState(false);
  const ref = useRef<T>(null);


  const ouvrir = useCallback((focusPremier = false) => {
    const r = ref.current?.getBoundingClientRect();
    setADroite(!!r && r.left + LARGEUR_MENU > window.innerWidth);
    setOuvert(true);
    if (focusPremier) requestAnimationFrame(() => liensDe(ref.current)[0]?.focus());
  }, []);
  const fermer = useCallback(() => setOuvert(false), []);
  const basculer = useCallback(() => (ouvert ? setOuvert(false) : ouvrir()), [ouvert, ouvrir]);

  useEffect(() => {
    if (!ouvert) return;
    const dehors = (e: PointerEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) setOuvert(false); };
    const touche = (e: KeyboardEvent) => { if (e.key === "Escape") { setOuvert(false); boutonDe(ref.current)?.focus(); } };
    // Le focus qui sort du sous-menu (tabulation) le referme aussi.
    const focus = (e: FocusEvent) => { if (ref.current && e.target instanceof Node && !ref.current.contains(e.target)) setOuvert(false); };
    document.addEventListener("pointerdown", dehors);
    document.addEventListener("keydown", touche);
    document.addEventListener("focusin", focus);
    return () => {
      document.removeEventListener("pointerdown", dehors);
      document.removeEventListener("keydown", touche);
      document.removeEventListener("focusin", focus);
    };
  }, [ouvert]);

  /** Flèche bas sur le bouton : ouvre et va au premier lien ; dans le sous-menu, les flèches passent d'un lien à l'autre. */
  const clavier = useCallback((e: React.KeyboardEvent) => {
    if (e.key !== "ArrowDown" && e.key !== "ArrowUp") return;
    const l = liensDe(ref.current);
    const i = l.indexOf(document.activeElement as HTMLElement);
    e.preventDefault();
    if (i < 0) { if (ouvert) l[e.key === "ArrowDown" ? 0 : l.length - 1]?.focus(); else ouvrir(true); return; }
    l[(i + (e.key === "ArrowDown" ? 1 : -1) + l.length) % l.length]?.focus();
  }, [ouvert, ouvrir]);

  return { ouvert, aDroite, ref, ouvrir, fermer, basculer, clavier };
}
