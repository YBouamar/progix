import { cn } from "@/lib/utils";
import { ecrire, plusJours } from "@/components/agenda";

/** Jour montré dans une liste rangée par date (Planning, Étude) : son vrai total, et combien restent à traiter. */
export type GroupeJour = { date: string | null; nb: number; ouvertes: number };

/** Titre d'un jour : le retard, aujourd'hui et demain se disent en toutes lettres. */
function titreJour({ date, ouvertes }: GroupeJour, aujourdhui: string, sansDate: string) {
  if (!date) return sansDate;
  const jour = ecrire(date, { weekday: "long", day: "numeric", month: "long", year: "numeric" });
  const jours = Math.round((Date.parse(aujourdhui) - Date.parse(date)) / 86_400_000);
  const quand = jours > 0 && ouvertes > 0 ? `En retard de ${jours} jour${jours > 1 ? "s" : ""}` : jours === 0 ? "Aujourd'hui" : date === plusJours(aujourdhui, 1) ? "Demain" : "";
  return quand ? `${quand} · ${jour}` : jour;
}

export function TitreGroupe({ g, montrees, aujourdhui, unite, sansDate, coupe = "sur cette page" }: {
  g: GroupeJour; montrees: number; aujourdhui: string; /** « demande », « projet » : ce que l'on compte. */ unite: string; /** Titre du groupe sans jour. */ sansDate: string; /** Où se voient ceux qui sont montrés. */ coupe?: string;
}) {
  return (
    <span className="flex flex-wrap items-baseline gap-x-3 text-[13px]">
      <span className={cn("inline-block font-bold first-letter:uppercase", g.date && g.date < aujourdhui && g.ouvertes > 0 ? "text-rouge-texte" : g.date === aujourdhui ? "text-marine" : "text-texte")}>{titreJour(g, aujourdhui, sansDate)}</span>
      <span className="font-normal text-secondaire">{g.nb} {unite}{g.nb > 1 ? "s" : ""}{montrees < g.nb && `, dont ${montrees} ${coupe}`}</span>
    </span>
  );
}

/** Choix du filtre par date, les mêmes dans le Planning et dans l'Étude. */
export const OptionsDate = () => (
  <>
    <option value="retard">En retard</option>
    <option value="aujourdhui">Aujourd&apos;hui</option>
    <option value="semaine">Cette semaine</option>
    <option value="sans_date">Sans date</option>
    <option value="periode">Du... au...</option>
  </>
);
