import { Fragment } from "react";

const ADRESSE = /https?:\/\/[^\s<>"]+/gi;

/** Texte affiché comme du texte ; seules les adresses http et https deviennent des liens, sans leur ponctuation finale. */
export function TexteAvecLiens({ texte, className }: { texte: string; className?: string }) {
  const morceaux: React.ReactNode[] = [];
  let fin = 0;
  for (const m of texte.matchAll(ADRESSE)) {
    let adresse = m[0].replace(/[.,;:!?»'’]+$/, "");
    // Une parenthèse fermante n'appartient à l'adresse que si elle y est ouverte.
    while (adresse.endsWith(")") && !adresse.includes("(")) adresse = adresse.slice(0, -1);
    if (!URL.canParse(adresse)) continue;
    morceaux.push(<Fragment key={m.index}>{texte.slice(fin, m.index)}<a href={adresse} target="_blank" rel="noopener noreferrer" className="break-all underline">{adresse}</a></Fragment>);
    fin = m.index + adresse.length;
  }
  return <span className={className}>{morceaux}{texte.slice(fin)}</span>;
}
