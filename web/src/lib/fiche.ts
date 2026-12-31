import { createContext, useContext, useMemo } from "react";

/** Fiche d'un projet suivi par un autre ingénieur (2026-12-31) : on consulte, on ne modifie rien. L'API refuse de toute façon l'écriture. */
export const FicheFermee = createContext(false);
export const RAISON_FERMEE = "Ce projet est suivi par un autre ingénieur : vous pouvez le consulter, pas le modifier.";
export const useFicheFermee = () => useContext(FicheFermee);

/** Vue lue de l'API ; sur une fiche fermée, ses droits sont retirés. */
export function useVueFermable<T>(vue: T, fermer: (v: NonNullable<T>) => NonNullable<T>): T {
  const ferme = useFicheFermee();
  // eslint-disable-next-line react-hooks/exhaustive-deps
  return useMemo(() => (ferme && vue ? fermer(vue as NonNullable<T>) : vue), [ferme, vue]);
}
