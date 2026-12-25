import Link from "next/link";
import { cn } from "@/lib/utils";

/**
 * Nom d'une dalle à l'écran (décidé le 2026-12-25) : son niveau en évidence, le bloc ou l'immeuble à côté, sa référence en gris et petite.
 * L'API compose l'emplacement « bloc · immeuble · niveau » : le niveau en est toujours la dernière partie.
 */
export type DalleNommee = { reference: string; emplacement?: string | null };

const SEPARATEUR = " · ";

function parties({ reference, emplacement }: DalleNommee): { titre: string; bloc: string; ref: string } {
  const e = (emplacement ?? "").trim();
  if (!e) return { titre: reference, bloc: "", ref: "" };
  const i = e.lastIndexOf(SEPARATEUR);
  return { titre: i < 0 ? e : e.slice(i + SEPARATEUR.length), bloc: i < 0 ? "" : e.slice(0, i), ref: reference };
}

/** « 1er étage · A » ; la référence sans emplacement. Titres de panneaux et de fenêtres. */
export const niveauDalle = (d: DalleNommee) => { const p = parties(d); return [p.titre, p.bloc].filter(Boolean).join(SEPARATEUR); };
/** « 1er étage · A · APT-2026-00001-01A ». Listes déroulantes. */
export const optionDalle = (d: DalleNommee) => [niveauDalle(d), parties(d).ref].filter(Boolean).join(SEPARATEUR);
/** « 1er étage · A (APT-2026-00001-01A) ». Phrases et messages. */
export const citerDalle = (d: DalleNommee) => { const { ref } = parties(d); return ref ? `${niveauDalle(d)} (${ref})` : niveauDalle(d); };

/**
 * `enLigne` : la référence à la suite plutôt que dessous, pour les lignes d'une seule rangée. `suite` : ce qui accompagne la référence, en gris
 * (surface, projet). `href` : le niveau devient un lien.
 */
export function NomDalle({ reference, emplacement, enLigne, suite, href, attenue, className }: DalleNommee & {
  enLigne?: boolean; suite?: React.ReactNode; href?: string;
  /** Dalle non sélectionnable : sans la couleur marine. */
  attenue?: boolean; className?: string;
}) {
  const { titre, bloc, ref } = parties({ reference, emplacement });
  // Un nom très long tient en quatre lignes au plus dans une colonne : le niveau, puis le bloc, coupés chacun à deux lignes, en entier au survol.
  const long = !enLigne && titre.length + bloc.length > 44;
  const niveau = <span title={long ? titre : undefined} className={cn("font-display text-[15px] font-bold", !attenue && "text-marine", long && "line-clamp-2")}>{titre}</span>;
  return (
    <span data-nom-dalle={reference} className={cn("min-w-0 whitespace-normal break-words text-left font-sans font-normal", enLigne ? "inline-flex flex-wrap items-baseline gap-x-2" : "block", className)}>
      <span className={cn("min-w-0 leading-snug", !enLigne && "block")}>
        {href ? <Link href={href} className="text-marine hover:underline">{niveau}</Link> : niveau}
        {bloc && (long ? <span title={bloc} className="line-clamp-2 text-[13px]">{bloc}</span> : <span className="text-[14px]">{"\u00a0"}· {bloc}</span>)}
      </span>
      {(ref || suite) && (
        <span className={cn("text-[12px]", attenue ? "" : "text-secondaire", !enLigne && "block")}>
          {ref && <span className="whitespace-nowrap">{ref}</span>}{ref && suite ? " · " : ""}{suite}
        </span>
      )}
    </span>
  );
}

/** Plusieurs dalles d'une même pièce (bon de livraison) : leurs niveaux, trois au plus, puis la fin de leurs références. */
export function NomsDalles({ dalles, enLigne }: { dalles: DalleNommee[]; enLigne?: boolean }) {
  if (dalles.length === 1) return <NomDalle {...dalles[0]} enLigne={enLigne} />;
  const vues = dalles.slice(0, 3), reste = dalles.length - vues.length;
  return (
    <span title={dalles.map(citerDalle).join(", ")} className={cn("min-w-0 break-words", enLigne ? "inline-flex flex-wrap items-baseline gap-x-2" : "block")}>
      <span className={cn("min-w-0 leading-snug", !enLigne && "block")}>
        {vues.map((d, i) => {
          const p = parties(d);
          return <span key={d.reference}>{i > 0 && ", "}<span className="font-display font-bold text-marine">{p.titre}</span>{p.bloc && ` · ${p.bloc}`}</span>;
        })}
        {reste > 0 && ` et ${reste} autre${reste > 1 ? "s" : ""}`}
      </span>
      <span className={cn("text-[12px] text-secondaire", !enLigne && "block")}>{dalles.length} dalles : {dalles.map((d) => d.reference.split("-").pop()).join(", ")}</span>
    </span>
  );
}
