import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";

/**
 * Liste dont on modifie des champs sur la ligne (dates du planning, ingénieurs et dates des études). Relue pendant qu'une date se tape, elle attend la fin de la frappe ;
 * une ligne qui change de place garde le focus de son champ (repéré par `data-cle`) et le défilement ne bouge pas.
 */
export function useListeStable<T>() {
  const [liste, setListe] = useState<T | null>(null);
  const enAttente = useRef<{ v: T } | null>(null);
  const focus = useRef<string | null>(null);
  const montrer = useCallback((v: T) => {
    if (document.querySelector("[data-en-saisie]")) { enAttente.current = { v }; return; }
    enAttente.current = null;
    focus.current = (document.activeElement as HTMLElement | null)?.dataset.cle ?? null;
    setListe(v);
  }, []);
  useLayoutEffect(() => {
    const cle = focus.current;
    focus.current = null;
    if (!cle || document.activeElement !== document.body) return;
    const y = window.scrollY;
    [...document.querySelectorAll<HTMLElement>(`[data-cle="${cle}"]`)].find((x) => x.offsetParent)?.focus({ preventScroll: true });
    // Chrome défile malgré « preventScroll » sur un champ date : la position est remise.
    if (window.scrollY !== y) window.scrollTo(0, y);
  }, [liste]);
  useEffect(() => {
    const fin = () => setTimeout(() => { if (enAttente.current) montrer(enAttente.current.v); }, 0);
    document.addEventListener("focusout", fin);
    return () => document.removeEventListener("focusout", fin);
  }, [montrer]);
  return [liste, montrer] as const;
}
