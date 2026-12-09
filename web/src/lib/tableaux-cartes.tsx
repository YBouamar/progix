"use client";

import { useEffect } from "react";

/**
 * Sur téléphone, un tableau marqué `tableau-cartes` s'affiche en cartes (voir globals.css) : chaque cellule montre l'intitulé
 * de sa colonne. Cet intitulé est recopié de l'en-tête du tableau dans l'attribut `data-label` de chaque cellule, à chaque
 * changement de la page, pour que les écrans n'aient rien à répéter.
 */
export function EtiquettesTableaux() {
  useEffect(() => {
    const poser = () => {
      document.querySelectorAll<HTMLTableElement>("table.tableau-cartes").forEach((t) => {
        const ligne = t.tHead?.rows[t.tHead.rows.length - 1];
        if (!ligne) return;
        // Intitulés par position de colonne, en tenant compte des cellules fusionnées de l'en-tête.
        const intitules: string[] = [];
        for (const th of Array.from(ligne.cells)) {
          const texte = (th.getAttribute("data-label") ?? th.textContent ?? "").trim() || th.getAttribute("aria-label")?.trim() || "";
          for (let i = 0; i < th.colSpan; i++) intitules.push(texte);
        }
        for (const corps of [...Array.from(t.tBodies), ...(t.tFoot ? [t.tFoot] : [])]) {
          for (const tr of Array.from(corps.rows)) {
            let col = 0;
            for (const td of Array.from(tr.cells)) {
              const voulu = td.colSpan > 1 ? "" : intitules[col] ?? "";
              if (!td.hasAttribute("data-label-fixe") && td.getAttribute("data-label") !== voulu) td.setAttribute("data-label", voulu);
              col += td.colSpan;
            }
          }
        }
      });
    };
    poser();
    let attente = 0;
    const observateur = new MutationObserver(() => {
      cancelAnimationFrame(attente);
      attente = requestAnimationFrame(poser);
    });
    observateur.observe(document.body, { childList: true, subtree: true });
    return () => { observateur.disconnect(); cancelAnimationFrame(attente); };
  }, []);
  return null;
}
