"use client";

import { useState } from "react";
import { cn } from "@/lib/utils";
import { TEXTE_ALERTE, type Demande } from "./types";

/* Les jours se comptent sur la date seule (AAAA-MM-JJ), en temps universel : aucun fuseau ne peut les décaler. */
const jourDe = (iso: string) => new Date(`${iso}T00:00:00Z`);
const isoDe = (d: Date) => d.toISOString().slice(0, 10);
export const plusJours = (iso: string, n: number) => { const d = jourDe(iso); d.setUTCDate(d.getUTCDate() + n); return isoDe(d); };
const lundi = (iso: string) => plusJours(iso, -((jourDe(iso).getUTCDay() + 6) % 7));
const ecrire = (iso: string, options: Intl.DateTimeFormatOptions) => jourDe(iso).toLocaleDateString("fr-FR", { timeZone: "UTC", ...options });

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
  autre: "border-marine bg-marine/5 text-texte",
};

/** Une demande dans l'agenda : libellé, puis alerte ou état, et ingénieurs. */
function Pastille({ d, onOuvrir, large, entier }: { d: Demande; onOuvrir: (id: string) => void; large?: boolean; /** Libellé sur plusieurs lignes, quand la place le permet. */ entier?: boolean }) {
  const ton = d.alerte !== "aucune" ? TONS[d.alerte] : d.etat === "envoyee" ? TONS.envoyee : d.etat === "annulee" ? TONS.annulee : TONS.autre;
  const detail = [d.demandeDevis?.code, TEXTE_ALERTE[d.alerte] || d.etatLabel, d.ingenieurs.map((i) => i.nom).join(", ")].filter(Boolean).join(" · ");
  return (
    <button type="button" onClick={() => onOuvrir(d.id)} title={`${d.libelle} · ${detail}`}
      className={cn("block w-full min-w-0 cursor-pointer rounded-md border-l-[3px] px-2 py-1 text-left hover:brightness-95", large && "px-3 py-2", ton)}>
      <span className={cn("block font-semibold leading-tight", entier ? "break-words" : "truncate", large ? "text-[14px]" : "text-[12px]", d.etat === "annulee" && "line-through")}>{d.libelle}</span>
      <span className={cn("block truncate leading-tight", large ? "mt-0.5 text-[12px]" : "text-[11px]")}>{detail}</span>
    </button>
  );
}

const VISIBLES = 3;
const SANS_DATE_VISIBLES = 8;
const SEMAINE = ["Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi", "Dimanche"];

/** Agenda des demandes, placées à leur date limite d'envoi. Sur téléphone, la grille devient une liste de jours. */
export function Agenda({ ancre, periode, items, sansDate, aujourdhui, onOuvrir }: {
  ancre: string; periode: Periode; items: Demande[]; sansDate: Demande[]; aujourdhui: string; onOuvrir: (id: string) => void;
}) {
  const [deplie, setDeplie] = useState<string | null>(null);
  const [toutSansDate, setToutSansDate] = useState(false);
  const { du, au } = bornes(ancre, periode);
  const jours: string[] = [];
  for (let j = du; j <= au; j = plusJours(j, 1)) jours.push(j);
  const parJour = new Map<string, Demande[]>();
  for (const d of items) if (d.dateLimite) parJour.set(d.dateLimite, [...(parJour.get(d.dateLimite) ?? []), d]);
  const horsMois = (j: string) => periode === "mois" && j.slice(0, 7) !== ancre.slice(0, 7);
  // Téléphone : les jours qui ont une demande, et aujourd'hui s'il est dans la période.
  const joursListe = jours.filter((j) => parJour.has(j) || (j === aujourdhui && !horsMois(j)));

  return (
    <div>
      {sansDate.length > 0 && (
        <section aria-label="Demandes sans date limite" className="mb-4 rounded-xl border border-bordure bg-white p-3 md:p-4">
          <h2 className="mb-2 text-[13px] font-bold">Sans date <span className="font-display text-attenue">{sansDate.length}</span></h2>
          <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
            {(toutSansDate ? sansDate : sansDate.slice(0, SANS_DATE_VISIBLES)).map((d) => <Pastille key={d.id} d={d} onOuvrir={onOuvrir} />)}
          </div>
          {sansDate.length > SANS_DATE_VISIBLES && (
            <button type="button" onClick={() => setToutSansDate(!toutSansDate)} className="mt-2 cursor-pointer text-[13px] font-semibold text-marine hover:underline">
              {toutSansDate ? "Réduire" : `Voir les ${sansDate.length} demandes sans date`}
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
              <li key={j} aria-label={ecrire(j, { weekday: "long", day: "numeric", month: "long" })} aria-current={j === aujourdhui ? "date" : undefined}
                className={cn("min-w-0 border-bordure p-1.5", periode === "semaine" ? "min-h-[320px]" : "min-h-[112px]", i % 7 > 0 && "border-l", i >= 7 && "border-t", horsMois(j) && "bg-fond/70")}>
                <span className={cn("mb-1 inline-flex h-6 min-w-6 items-center justify-center rounded-full px-1 font-display text-[12px] font-semibold",
                  j === aujourdhui ? "bg-marine text-white" : horsMois(j) ? "text-attenue" : "text-secondaire")}>{Number(j.slice(8))}</span>
                <div className="space-y-1">
                  {(tout ? duJour : duJour.slice(0, VISIBLES)).map((d) => <Pastille key={d.id} d={d} onOuvrir={onOuvrir} entier={periode === "semaine"} />)}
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
            <div className={cn("mb-1.5 text-[13px] font-bold first-letter:uppercase", j === aujourdhui && "text-marine")}>
              {ecrire(j, { weekday: "long", day: "numeric", month: "long" })}{j === aujourdhui && " · aujourd'hui"}
            </div>
            <div className="space-y-1.5">
              {(parJour.get(j) ?? []).map((d) => <Pastille key={d.id} d={d} onOuvrir={onOuvrir} large entier />)}
              {!parJour.has(j) && <p className="text-[13px] text-secondaire">Aucune demande à envoyer.</p>}
            </div>
          </li>
        ))}
        {joursListe.length === 0 && <li className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-secondaire">Aucune demande à envoyer sur cette période.</li>}
      </ol>
    </div>
  );
}
