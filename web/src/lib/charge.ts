"use client";

import { useCallback, useEffect, useState } from "react";
import { api } from "./api";

/**
 * Charge des collaborateurs proposés à une affectation (décidé le 2026-12-14) : dossiers en cours et délai moyen de livraison,
 * de la date de lancement (planification) à la remise, sur les 6 derniers mois. Remise retenue : devis remis (ingénieur du devis),
 * pré-exécution validée (ingénieur de pré-exécution et d'exécution), étude terminée (étude d'une dalle), étape « Plans d'exécution »
 * validée (dessinateur), intervention terminée (technicien), projet remis (chef de chantier : un projet compte pour un, remis à sa
 * dernière dalle à l'étape 11 en post-tension, toutes ses zones terminées ailleurs).
 */
export type TypeCharge = "ingenieur_devis" | "ingenieur" | "etude" | "dessinateur" | "technicien" | "chef_chantier";
export type ChargePersonne = { userId: string; nom: string; enCours: number; remises: number; delaiMoyen: number | null; type?: TypeCharge };
export type Charges = Map<string, ChargePersonne>;

/** Charge de chaque personne proposée pour ce type, par identifiant ; null tant qu'elle n'est pas lue, ou sans droit (les noms s'affichent seuls). */
export function useCharge(type: TypeCharge | null): [Charges | null, () => void] {
  const [charges, setCharges] = useState<Charges | null>(null);
  const recharger = useCallback(() => {
    if (!type) { setCharges(null); return; }
    api<{ personnes: ChargePersonne[] }>(`/charge/${type}`)
      .then((r) => setCharges(new Map(r.personnes.map((p) => [p.userId, { ...p, type }]))))
      .catch(() => setCharges(null));
  }, [type]);
  useEffect(() => { recharger(); }, [recharger]);
  return [charges, recharger];
}

/**
 * « 2 en cours · délai moyen 9 j », ou « pas assez d'historique » sans remise sur la période.
 * Chef de chantier : « 2 projets en cours · délai moyen 9 j » (un projet compte pour un).
 */
export function texteCharge(c: ChargePersonne): string {
  const delai = c.delaiMoyen === null ? "pas assez d'historique" : `délai moyen ${Math.round(c.delaiMoyen)} j`;
  const enCours = c.type === "chef_chantier" ? `${c.enCours} projet${c.enCours > 1 ? "s" : ""} en cours` : `${c.enCours} en cours`;
  return `${enCours} · ${delai}`;
}

/** Libellé d'une option : le nom, suivi de sa charge quand elle est connue. */
export function libelleCharge(nom: string, c: ChargePersonne | undefined): string {
  return c ? `${nom} · ${texteCharge(c)}` : nom;
}

/** Du moins chargé au plus chargé : moins de dossiers en cours, puis délai le plus court (sans historique ensuite), puis le nom. */
export function trierParCharge<T extends { id: string; nom: string }>(liste: T[], charges: Charges | null): T[] {
  if (!charges) return liste;
  const cle = (p: T) => charges.get(p.id);
  return [...liste].sort((a, b) => {
    const ca = cle(a), cb = cle(b);
    const ea = ca?.enCours ?? Number.MAX_SAFE_INTEGER, eb = cb?.enCours ?? Number.MAX_SAFE_INTEGER;
    if (ea !== eb) return ea - eb;
    const da = ca?.delaiMoyen ?? Number.MAX_VALUE, db = cb?.delaiMoyen ?? Number.MAX_VALUE;
    if (da !== db) return da - db;
    return a.nom.localeCompare(b.nom, "fr");
  });
}

/** Rappel sous un sélecteur : ordre et période du délai. */
export const AIDE_CHARGE = "Du moins chargé au plus chargé · délai moyen sur 6 mois";
