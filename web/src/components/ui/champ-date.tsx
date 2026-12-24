"use client";

import * as React from "react";

/** Une date se transmet avec une année sur quatre chiffres, de 1900 à 2100 : les mêmes bornes que le serveur (DatePlausible). */
const plausible = (v: string) => /^\d{4}-\d{2}-\d{2}$/.test(v) && v >= "1900-01-01" && v <= "2100-12-31";

export type ChampDateProps = React.InputHTMLAttributes<HTMLInputElement> & {
  /** Transmet la date à la sortie du champ, à Entrée ou au choix dans le calendrier, jamais à chaque touche : pour un champ qui enregistre seul. */
  auLacher?: boolean;
};

/**
 * Champ de date (2026-12-24). Le navigateur annonce une date à chaque chiffre de l'année (0002, 0020, 0202...) et une valeur vide dès qu'elle est effacée :
 * ces saisies en cours restent dans le champ. L'écran ne reçoit que du vide ou une date plausible. Une saisie abandonnée reprend la valeur de l'écran.
 */
export const ChampDate = React.forwardRef<HTMLInputElement, ChampDateProps>(({ value, onChange, onBlur, onKeyDown, onKeyUp, auLacher, max, ...props }, ref) => {
  const champ = React.useRef<HTMLInputElement>(null);
  React.useImperativeHandle(ref, () => champ.current!);
  const valeur = typeof value === "string" ? value : "";
  const [depart] = React.useState(valeur);
  /** Le champ montre une saisie que l'écran n'a pas encore reçue. */
  const enSaisie = React.useRef(false);
  /** Repère lisible par l'écran : une liste attend la fin de la frappe pour se remettre à jour. */
  const marquer = (oui: boolean) => { enSaisie.current = oui; champ.current?.toggleAttribute("data-en-saisie", oui); };
  const touche = React.useRef(false);
  const transmise = React.useRef(valeur);
  const lue = React.useRef(valeur);

  const remettre = () => { marquer(false); if (champ.current) champ.current.value = valeur; };
  const transmettre = (e: React.SyntheticEvent<HTMLInputElement>) => {
    marquer(false);
    transmise.current = champ.current!.value;
    onChange?.(e as React.ChangeEvent<HTMLInputElement>);
  };
  const incomplete = (n: HTMLInputElement) => n.validity.badInput || (n.value !== "" && !plausible(n.value));

  // La valeur de l'écran s'affiche, sauf pendant une saisie ; une valeur venue d'ailleurs l'emporte.
  React.useLayoutEffect(() => {
    const n = champ.current!;
    const dAilleurs = valeur !== lue.current && valeur !== transmise.current;
    lue.current = valeur;
    if (dAilleurs) transmise.current = valeur;
    const occupe = document.activeElement === n && (enSaisie.current || n.validity.badInput);
    if (n.value !== valeur && (dAilleurs || !occupe)) { marquer(false); n.value = valeur; }
  });

  /** Fin de saisie : transmet ce qui est complet, reprend la valeur de l'écran sinon. */
  const finir = (e: React.SyntheticEvent<HTMLInputElement>) => {
    const n = champ.current!;
    if (incomplete(n)) remettre();
    else if (enSaisie.current && n.value !== valeur) transmettre(e);
    else marquer(false);
  };

  return (
    <input {...props} ref={champ} type="date" max={max || "2100-12-31"} defaultValue={depart}
      onChange={(e) => {
        marquer(true);
        if (!incomplete(e.target) && !(auLacher && touche.current)) transmettre(e);
      }}
      onKeyDown={(e) => {
        touche.current = true;
        onKeyDown?.(e);
        // Un champ vide dont on tape le jour n'annonce encore rien : la frappe suffit à le savoir en saisie.
        if (auLacher && /^([0-9]|Backspace|Delete|ArrowUp|ArrowDown)$/.test(e.key) && !e.ctrlKey && !e.metaKey) marquer(true);
        if (e.key === "Enter" && !incomplete(e.currentTarget)) finir(e);
        else if (e.key === "Escape" && auLacher && (enSaisie.current || incomplete(e.currentTarget))) { e.stopPropagation(); remettre(); }
      }}
      onKeyUp={(e) => { touche.current = false; onKeyUp?.(e); }}
      onBlur={(e) => { touche.current = false; finir(e); onBlur?.(e); }} />
  );
});
ChampDate.displayName = "ChampDate";
