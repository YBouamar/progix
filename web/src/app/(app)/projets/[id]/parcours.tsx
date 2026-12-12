"use client";

import { cn, formatDate } from "@/lib/utils";

export type DevisResume = { numero: string; version: number; etat: string; dateDevis: string };
export type PreExecutionResume = { etat: string; ecartPct: number | null };
type Etat = "fait" | "encours" | "avenir";
type Phase = { nom: string; detail: string; etat: Etat };

/**
 * Parcours du projet, toujours visible sous son titre : devis, pré-exécution, exécution, réception.
 * Le trait reprend le tracé d'un câble de précontrainte ; il est plein jusqu'à la phase en cours.
 */
export function ParcoursProjet({ devis, preExecution, avancement, voitDevis, activite }: {
  devis: DevisResume[] | null; preExecution?: PreExecutionResume | null; voitDevis: boolean;
  avancement: { nb: number; realisees: number; etapes: number; coulees: number } | null;
  /** Libellé de l'activité hors post-tension : pas de pré-exécution, et l'avancement se compte en zones. */
  activite?: string;
}) {
  // La pré-exécution est chiffrée : elle ne paraît qu'aux fonctions qui voient les devis, et seulement en post-tension.
  const phases: Phase[] = activite
    ? [phaseDevis(devis, voitDevis), phaseZones(avancement), phaseFinZones(avancement)]
    : [phaseDevis(devis, voitDevis), ...(voitDevis ? [phasePreExecution(preExecution, devis)] : []), phaseExecution(avancement), phaseReception(avancement)];
  // Le trait est plein jusqu'à la dernière phase commencée.
  const derniere = phases.reduce((d, p, i) => (p.etat !== "avenir" ? i : d), -1);
  const n = phases.length;
  const x = (i: number) => (i / (n - 1)) * 1000;
  const arc = (i: number) => `M ${x(i)} 6 Q ${(x(i) + x(i + 1)) / 2} 40 ${x(i + 1)} 6`;

  return (
    <div className="mt-5 border-t border-bordure pt-4">
      <h3 className="sr-only">Parcours du projet</h3>
      <div className="relative px-2">
        <svg viewBox="-8 0 1016 44" preserveAspectRatio="none" aria-hidden className="absolute inset-x-2 top-0 h-9 w-[calc(100%-16px)]">
          {phases.slice(0, -1).map((_, i) => (
            <path key={i} d={arc(i)} fill="none" vectorEffect="non-scaling-stroke"
              className={i < derniere ? "stroke-gaine" : "stroke-bordure-forte"} strokeWidth={i < derniere ? 3 : 2} strokeDasharray={i < derniere ? undefined : "6 6"} />
          ))}
        </svg>
        <ol className="relative grid gap-3" style={{ gridTemplateColumns: `repeat(${n}, minmax(0, 1fr))` }}>
          {phases.map((p, i) => (
            <li key={p.nom} className={cn("flex flex-col gap-1", i === n - 1 ? "items-end text-right" : i > 0 ? "items-center text-center" : "items-start")}>
              <span aria-hidden className={cn("block h-4 w-4 rounded-full",
                p.etat === "fait" ? "border-[3px] border-white bg-gaine shadow-[0_0_0_2px_var(--color-gaine)]"
                  : p.etat === "encours" ? "border-4 border-marine bg-white" : "border-2 border-bordure-forte bg-white")} />
              <span className="mt-3 font-display text-[15px] font-bold">{p.nom}</span>
              <span className="text-[12px] text-secondaire">
                <span className="sr-only">{p.etat === "fait" ? "Terminée : " : p.etat === "encours" ? "En cours : " : "À venir : "}</span>{p.detail}
              </span>
            </li>
          ))}
        </ol>
      </div>
    </div>
  );
}

function phaseDevis(devis: DevisResume[] | null, voitDevis: boolean): Phase {
  if (!voitDevis || !devis) return { nom: "Devis", detail: voitDevis ? "Chargement" : "Suivi par le commercial", etat: "fait" };
  const valide = devis.filter((d) => d.etat === "valide").sort((a, b) => b.version - a.version)[0];
  if (valide) return { nom: "Devis", detail: `Validé, V${valide.version} du ${formatDate(valide.dateDevis)}`, etat: "fait" };
  const dernier = [...devis].filter((d) => !["annule", "remplace"].includes(d.etat)).sort((a, b) => b.version - a.version)[0];
  if (!dernier) return { nom: "Devis", detail: "Aucun devis", etat: "encours" };
  return { nom: "Devis", detail: dernier.etat === "envoye" ? `Envoyé, V${dernier.version}` : `En étude, V${dernier.version}`, etat: "encours" };
}

function phasePreExecution(p: PreExecutionResume | null | undefined, devis: DevisResume[] | null): Phase {
  const nom = "Pré-exécution";
  const ecart = p?.ecartPct == null ? "" : `, écart ${p.ecartPct > 0 ? "+" : ""}${p.ecartPct.toLocaleString("fr-FR")} %`;
  if (p?.etat === "validee") return { nom, detail: `Validée${ecart}`, etat: "fait" };
  if (p) return { nom, detail: `En cours${ecart}`, etat: "encours" };
  return { nom, detail: devis?.some((d) => d.etat === "valide") ? "À commencer" : "Après le devis validé", etat: "avenir" };
}

function phaseExecution(a: { nb: number; realisees: number; etapes: number; coulees: number } | null): Phase {
  if (!a || a.nb === 0) return { nom: "Exécution", detail: "Aucune dalle", etat: "avenir" };
  if (a.etapes === 0) return { nom: "Exécution", detail: `${a.nb} dalle${a.nb > 1 ? "s" : ""} à réaliser`, etat: "avenir" };
  if (a.realisees === a.nb) return { nom: "Exécution", detail: `${a.nb} dalle${a.nb > 1 ? "s" : ""} réalisée${a.nb > 1 ? "s" : ""}`, etat: "fait" };
  return { nom: "Exécution", detail: `${a.coulees} dalle${a.coulees > 1 ? "s" : ""} coulée${a.coulees > 1 ? "s" : ""} sur ${a.nb}`, etat: "encours" };
}

/** Autres activités : zones commencées (au moins une étape faite) et zones terminées (toutes leurs étapes). */
function phaseZones(a: { nb: number; realisees: number; etapes: number; coulees: number } | null): Phase {
  const z = (n: number) => `${n} zone${n > 1 ? "s" : ""}`;
  if (!a || a.nb === 0) return { nom: "Exécution", detail: "Aucune zone", etat: "avenir" };
  if (a.etapes === 0) return { nom: "Exécution", detail: `${z(a.nb)} à réaliser`, etat: "avenir" };
  if (a.realisees === a.nb) return { nom: "Exécution", detail: `${z(a.nb)} terminée${a.nb > 1 ? "s" : ""}`, etat: "fait" };
  return { nom: "Exécution", detail: `${a.coulees} commencée${a.coulees > 1 ? "s" : ""} sur ${a.nb}`, etat: "encours" };
}

function phaseFinZones(a: { nb: number; realisees: number } | null): Phase {
  if (!a || a.nb === 0 || a.realisees === 0) return { nom: "Fin des travaux", detail: "Aucune zone terminée", etat: "avenir" };
  if (a.realisees === a.nb) return { nom: "Fin des travaux", detail: "Toutes les zones terminées", etat: "fait" };
  return { nom: "Fin des travaux", detail: `${a.realisees} zone${a.realisees > 1 ? "s" : ""} terminée${a.realisees > 1 ? "s" : ""} sur ${a.nb}`, etat: "encours" };
}

function phaseReception(a: { nb: number; realisees: number } | null): Phase {
  if (!a || a.nb === 0 || a.realisees === 0) return { nom: "Réception", detail: "Aucune dalle réceptionnée", etat: "avenir" };
  if (a.realisees === a.nb) return { nom: "Réception", detail: "Toutes les dalles réceptionnées", etat: "fait" };
  return { nom: "Réception", detail: `${a.realisees} dalle${a.realisees > 1 ? "s" : ""} réceptionnée${a.realisees > 1 ? "s" : ""} sur ${a.nb}`, etat: "encours" };
}
