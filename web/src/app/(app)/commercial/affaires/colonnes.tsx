"use client";

import Link from "next/link";
import { cn, formatDate, formatDH, initiales } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { SOCIETES, STATUTS_AFFAIRE } from "../commun/libelles";
import type { ValeurListe } from "../commun/types";
import { libelleListe, type LigneAffaire } from "./types";

/** Colonnes du pipeline (règle d'Accroch') : les concrétisées rejoignent les accrochées, les ratées ont leur colonne. */
const COLONNES: { statut: string; inclut: string[] }[] = [
  { statut: "contact", inclut: ["contact"] },
  { statut: "en_etude", inclut: ["en_etude"] },
  { statut: "devis_remis", inclut: ["devis_remis"] },
  { statut: "negociation", inclut: ["negociation"] },
  { statut: "accrochee", inclut: ["accrochee", "concretisee"] },
  { statut: "ratee", inclut: ["ratee"] },
];

const COULEURS: Record<string, string> = {
  contact: "#8a93a6", en_etude: "#7c5cc4", devis_remis: "#5b6fd6", negociation: "#d9822b", accrochee: "#2f9e6a", ratee: "#c8463d",
};

/** CA court pour l'en-tête d'une colonne : 1,2 M ou 850 k. */
export function caCourt(n: number) {
  if (n >= 1_000_000) return `${(n / 1_000_000).toLocaleString("fr-FR", { maximumFractionDigits: 1 })} M`;
  if (n >= 1_000) return `${Math.round(n / 1_000).toLocaleString("fr-FR")} k`;
  return n.toLocaleString("fr-FR");
}

/**
 * Suivi d'une affaire, en une ligne (règle d'Accroch') : devis remis depuis plus de 10 jours sans réponse, action en retard, action prévue,
 * sinon la source.
 */
export function suivi(a: LigneAffaire, sources: ValeurListe[] | undefined): { texte: string; retard: boolean } {
  if (a.statut === "ratee") return { texte: a.dateCloture ? `Ratée le ${formatDate(a.dateCloture)}` : "Ratée", retard: false };
  if (a.statut === "concretisee") return { texte: "Concrétisée", retard: false };
  if (a.statut === "devis_remis" && a.joursDepuisOffre !== null) {
    const j = a.joursDepuisOffre;
    return { texte: j > 10 ? `Sans réponse depuis ${j} j` : `Remis il y a ${j} j`, retard: j > 10 };
  }
  if (a.actionEnRetard) return { texte: "Action en retard", retard: true };
  if (a.prochaineActionDate) return { texte: `Action le ${formatDate(a.prochaineActionDate)}`, retard: false };
  return { texte: libelleListe(sources, a.source), retard: false };
}

/** Pipeline en colonnes : une carte par affaire, nombre et CA estimé HT par colonne. */
export function ColonnesAffaires({ items, sources, deuxSocietes }: { items: LigneAffaire[]; sources: ValeurListe[] | undefined; deuxSocietes: boolean }) {
  return (
    <div className="overflow-x-auto pb-2">
      <div className="grid min-w-[1180px] grid-cols-6 gap-3">
        {COLONNES.map((c) => {
          const liste = items.filter((a) => c.inclut.includes(a.statut));
          const somme = liste.reduce((s, a) => s + (a.caEstime ?? 0), 0);
          const libelle = STATUTS_AFFAIRE[c.statut]?.label ?? c.statut;
          return (
            <section key={c.statut} aria-label={libelle} className="flex min-w-0 flex-col gap-2 rounded-xl bg-[#eceef4] p-2.5">
              <h2 className="flex items-baseline justify-between gap-2 px-1 pt-0.5 text-[14px] font-semibold">
                <span className="flex items-center gap-2">
                  <span aria-hidden className="h-2 w-2 shrink-0 rounded-full" style={{ background: COULEURS[c.statut] }} />
                  {c.statut === "accrochee" ? "Accrochée ou concrétisée" : libelle}
                </span>
                <span className="whitespace-nowrap font-display text-[12px] text-secondaire">{liste.length} · {caCourt(somme)}</span>
              </h2>
              {liste.length === 0 ? (
                <p className="rounded-lg border border-dashed border-bordure-forte px-3 py-4 text-center text-[13px] text-attenue">Rien ici</p>
              ) : liste.map((a) => {
                const s = suivi(a, sources);
                return (
                  <Link key={a.id} href={`/commercial/affaires/${a.id}`}
                    className={cn("flex flex-col gap-1.5 rounded-[10px] border bg-white px-3 py-2.5 transition-colors hover:border-marine", s.retard ? "border-rouge-vif/40" : "border-bordure")}>
                    <span className="flex items-start justify-between gap-2">
                      <strong className="text-[14px] leading-snug">{a.client ?? "Client"}</strong>
                      <span title={a.commercialNom} className="flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-neutre-fond text-[11px] font-bold text-secondaire">
                        {initiales(a.commercialNom)}
                      </span>
                    </span>
                    <span className="text-[13px] leading-snug text-secondaire">{a.projet}{a.ville ? ` · ${a.ville}` : ""}</span>
                    <span className="flex flex-wrap items-center gap-1.5 text-[12px] text-attenue">
                      <span className="font-display">{a.code}</span>
                      {deuxSocietes && <span>· {SOCIETES[a.entite] ?? a.entite}</span>}
                      {a.statut === "concretisee" && <Badge ton="vert">Concrétisée</Badge>}
                    </span>
                    <span className="flex items-center justify-between gap-2 border-t border-bordure pt-1.5 text-[12px]">
                      <strong className="font-display text-[14px]">{a.caEstime !== null ? formatDH(a.caEstime) : "CA à estimer"}</strong>
                      <span className={cn("text-right font-semibold", s.retard ? "text-rouge-texte" : "text-attenue")}>{s.texte}</span>
                    </span>
                  </Link>
                );
              })}
            </section>
          );
        })}
      </div>
    </div>
  );
}
