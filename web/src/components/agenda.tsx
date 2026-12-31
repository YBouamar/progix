"use client";

import { useState } from "react";
import { ChevronLeft, ChevronRight, Plus } from "lucide-react";
import { cn } from "@/lib/utils";
import { Bascule } from "@/components/ui/bascule";
import { Button } from "@/components/ui/button";

/* Les jours se comptent sur la date seule (AAAA-MM-JJ), en temps universel : aucun fuseau ne peut les décaler. */
const jourDe = (iso: string) => new Date(`${iso}T00:00:00Z`);
const isoDe = (d: Date) => d.toISOString().slice(0, 10);
export const plusJours = (iso: string, n: number) => { const d = jourDe(iso); d.setUTCDate(d.getUTCDate() + n); return isoDe(d); };
const lundi = (iso: string) => plusJours(iso, -((jourDe(iso).getUTCDay() + 6) % 7));
export const ecrire = (iso: string, options: Intl.DateTimeFormatOptions) => jourDe(iso).toLocaleDateString("fr-FR", { timeZone: "UTC", ...options });

export type Periode = "mois" | "semaine";

/** Jours affichés autour d'une date : la semaine, ou les semaines entières qui couvrent le mois. */
export function bornes(ancre: string, periode: Periode) {
  if (periode === "semaine") { const du = lundi(ancre); return { du, au: plusJours(du, 6) }; }
  const premier = `${ancre.slice(0, 7)}-01`;
  const d = jourDe(premier);
  const dernier = isoDe(new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth() + 1, 0)));
  return { du: lundi(premier), au: plusJours(lundi(dernier), 6) };
}

export function decaler(ancre: string, periode: Periode, sens: number) {
  if (periode === "semaine") return plusJours(ancre, 7 * sens);
  const d = jourDe(`${ancre.slice(0, 7)}-01`);
  return isoDe(new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth() + sens, 1)));
}

export function titrePeriode(ancre: string, periode: Periode) {
  if (periode === "mois") return ecrire(ancre, { month: "long", year: "numeric" });
  const { du, au } = bornes(ancre, periode);
  return `${ecrire(du, { day: "numeric", month: "short" })} au ${ecrire(au, { day: "numeric", month: "short", year: "numeric" })}`;
}

const TONS = {
  retard: "border-rouge-vif bg-rouge-fond text-rouge-texte",
  proche: "border-gaine bg-orange-fond text-orange-texte",
  envoyee: "border-vert-texte bg-vert-fond text-vert-texte",
  annulee: "border-bordure-forte bg-neutre-fond text-secondaire",
  suspendue: "border-bordure-forte bg-neutre-fond text-secondaire",
  autre: "border-marine bg-marine/5 text-texte",
  planning: "border-violet-texte bg-violet-fond text-violet-texte",
};

/** Ce que l'agenda place à un jour : une demande du planning, une tâche... Le détail dit en texte ce que montre la couleur. */
export type EvenementAgenda = { cle: string; jour: string | null; titre: string; /** Repères de couleur devant le titre, avec leur texte. */ marques?: React.ReactNode; detail: string; /** Ligne de plus, écrite en entier. */ suite?: string; ton: keyof typeof TONS; barre?: boolean; onOuvrir: () => void };

/** Un événement dans l'agenda : son titre, puis son détail. */
function Pastille({ e, large, entier }: { e: EvenementAgenda; large?: boolean; /** Titre sur plusieurs lignes, quand la place le permet. */ entier?: boolean }) {
  return (
    <button type="button" onClick={e.onOuvrir} title={[e.titre, e.detail, e.suite].filter(Boolean).join(" · ")}
      className={cn("block w-full min-w-0 cursor-pointer rounded-md border-l-[3px] px-2 py-1 text-left hover:brightness-95", large && "px-3 py-2", TONS[e.ton])}>
      <span className={cn("block font-semibold leading-tight", entier ? "break-words" : "truncate", large ? "text-[14px]" : "text-[12px]", e.barre && "line-through")}>{e.marques}{e.titre}</span>
      <span className={cn("block truncate leading-tight", large ? "mt-0.5 text-[12px]" : "text-[11px]")}>{e.detail}</span>
      {e.suite && <span className={cn("block break-words leading-tight", large ? "text-[12px]" : "text-[11px]")}>{e.suite}</span>}
    </button>
  );
}

/** Période affichée : précédente, suivante, aujourd'hui, mois ou semaine. */
export function BarrePeriode({ ancre, periode, aujourdhui, onAncre, onPeriode }: {
  ancre: string; periode: Periode; aujourdhui: string; onAncre: (a: string) => void; onPeriode: (p: Periode) => void;
}) {
  return (
    <div className="mb-3 flex flex-wrap items-center gap-2">
      <Button variant="outline" size="icon" aria-label={periode === "mois" ? "Mois précédent" : "Semaine précédente"} onClick={() => onAncre(decaler(ancre, periode, -1))}><ChevronLeft size={17} /></Button>
      <Button variant="outline" size="icon" aria-label={periode === "mois" ? "Mois suivant" : "Semaine suivante"} onClick={() => onAncre(decaler(ancre, periode, 1))}><ChevronRight size={17} /></Button>
      <Button variant="outline" className="h-9" onClick={() => onAncre(aujourdhui)}>Aujourd&apos;hui</Button>
      <h2 aria-live="polite" className="text-[16px] font-bold first-letter:uppercase max-md:order-last max-md:w-full md:ml-2">{titrePeriode(ancre, periode)}</h2>
      <div className="ml-auto"><Bascule label="Période" valeur={periode} options={[{ code: "mois", label: "Mois" }, { code: "semaine", label: "Semaine" }]} onChange={onPeriode} /></div>
    </div>
  );
}

const VISIBLES = 3;
const SANS_DATE_VISIBLES = 8;
const SEMAINE = ["Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi", "Dimanche"];

/** Agenda d'un mois ou d'une semaine. Sur téléphone, la grille devient une liste de jours. */
export function Agenda({ ancre, periode, items, sansDate = [], aujourdhui, textes, onJour }: {
  ancre: string; periode: Periode; items: EvenementAgenda[]; sansDate?: EvenementAgenda[]; aujourdhui: string;
  textes: { jourVide: string; periodeVide: string; sansDate?: string; toutSansDate?: (n: number) => string; nouveau?: string };
  /** Clic sur un jour, pour y préparer une saisie. */
  onJour?: (jour: string) => void;
}) {
  const [deplie, setDeplie] = useState<string | null>(null);
  const [toutSansDate, setToutSansDate] = useState(false);
  const { du, au } = bornes(ancre, periode);
  const jours: string[] = [];
  for (let j = du; j <= au; j = plusJours(j, 1)) jours.push(j);
  const parJour = new Map<string, EvenementAgenda[]>();
  for (const e of items) if (e.jour) parJour.set(e.jour, [...(parJour.get(e.jour) ?? []), e]);
  const horsMois = (j: string) => periode === "mois" && j.slice(0, 7) !== ancre.slice(0, 7);
  // Téléphone : les jours qui ont un événement, et aujourd'hui s'il est dans la période.
  const joursListe = jours.filter((j) => parJour.has(j) || (j === aujourdhui && !horsMois(j)));

  return (
    <div>
      {sansDate.length > 0 && (
        <section aria-label={textes.sansDate} className="mb-4 rounded-xl border border-bordure bg-white p-3 md:p-4">
          <h2 className="mb-2 text-[13px] font-bold">Sans date <span className="font-display text-attenue">{sansDate.length}</span></h2>
          <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
            {(toutSansDate ? sansDate : sansDate.slice(0, SANS_DATE_VISIBLES)).map((e) => <Pastille key={e.cle} e={e} />)}
          </div>
          {sansDate.length > SANS_DATE_VISIBLES && (
            <button type="button" onClick={() => setToutSansDate(!toutSansDate)} className="mt-2 cursor-pointer text-[13px] font-semibold text-marine hover:underline">
              {toutSansDate ? "Réduire" : textes.toutSansDate?.(sansDate.length)}
            </button>
          )}
        </section>
      )}

      <div className="overflow-hidden rounded-xl border border-bordure bg-white max-md:hidden">
        <div className="grid grid-cols-7 border-b border-bordure bg-fond text-[12px] font-semibold text-secondaire" aria-hidden>
          {SEMAINE.map((s) => <div key={s} className="px-2 py-2">{s}</div>)}
        </div>
        <ol className="grid grid-cols-7">
          {jours.map((j, i) => {
            const duJour = parJour.get(j) ?? [];
            const tout = periode === "semaine" || deplie === j || duJour.length <= VISIBLES + 1;
            return (
              <li key={j} onClick={onJour ? (e) => { if (!(e.target as HTMLElement).closest("button")) onJour(j); } : undefined} aria-label={ecrire(j, { weekday: "long", day: "numeric", month: "long" })} aria-current={j === aujourdhui ? "date" : undefined}
                className={cn("min-w-0 border-bordure p-1.5", onJour && "group cursor-pointer", periode === "semaine" ? "min-h-[320px]" : "min-h-[112px]", i % 7 > 0 && "border-l", i >= 7 && "border-t", horsMois(j) && "bg-fond/70")}>
                <span className="flex items-start justify-between">
                <span className={cn("mb-1 inline-flex h-6 min-w-6 items-center justify-center rounded-full px-1 font-display text-[12px] font-semibold",
                  j === aujourdhui ? "bg-marine text-white" : horsMois(j) ? "text-attenue" : "text-secondaire")}>{Number(j.slice(8))}</span>
                {onJour && (
                  <button type="button" onClick={() => onJour(j)} aria-label={`${textes.nouveau} le ${ecrire(j, { day: "numeric", month: "long" })}`}
                    className="cursor-pointer rounded-md p-1 text-marine opacity-0 hover:bg-neutre-fond focus-visible:opacity-100 group-hover:opacity-100"><Plus size={15} aria-hidden /></button>
                )}
                </span>
                <div className="space-y-1">
                  {(tout ? duJour : duJour.slice(0, VISIBLES)).map((e) => <Pastille key={e.cle} e={e} entier={periode === "semaine"} />)}
                  {!tout && (
                    <button type="button" onClick={() => setDeplie(j)} className="w-full cursor-pointer rounded-md px-2 py-1 text-left text-[12px] font-semibold text-marine hover:bg-fond">
                      {duJour.length - VISIBLES} autres
                    </button>
                  )}
                </div>
              </li>
            );
          })}
        </ol>
      </div>

      <ol className="space-y-3 md:hidden">
        {joursListe.map((j) => (
          <li key={j}>
            <div className={cn("mb-1.5 flex items-center justify-between gap-3 text-[13px] font-bold", j === aujourdhui && "text-marine")}>
              <span className="block first-letter:uppercase">{ecrire(j, { weekday: "long", day: "numeric", month: "long" })}{j === aujourdhui && " · aujourd'hui"}</span>
              {onJour && (
                <button type="button" onClick={() => onJour(j)} aria-label={`${textes.nouveau} le ${ecrire(j, { day: "numeric", month: "long" })}`}
                  className="flex h-9 w-9 cursor-pointer items-center justify-center rounded-lg text-marine hover:bg-neutre-fond"><Plus size={17} aria-hidden /></button>
              )}
            </div>
            <div className="space-y-1.5">
              {(parJour.get(j) ?? []).map((e) => <Pastille key={e.cle} e={e} large entier />)}
              {!parJour.has(j) && <p className="text-[13px] text-secondaire">{textes.jourVide}</p>}
            </div>
          </li>
        ))}
        {joursListe.length === 0 && <li className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-secondaire">{textes.periodeVide}</li>}
      </ol>
    </div>
  );
}
