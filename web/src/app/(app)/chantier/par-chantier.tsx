"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { AlertTriangle } from "lucide-react";
import { api } from "@/lib/api";
import { cn } from "@/lib/utils";
import { useThemesEntite } from "@/lib/themes-entite";
import { citerDalle, niveauDalle, NomDalle } from "@/components/dalle";

type Dalle = {
  dalleId: string; projetId: string; projetCode: string; projetLibelle: string; ville: string | null; bloque: boolean;
  reference: string; niveauLabel: string; emplacement: string; surface: number; etat: string; etatLabel: string;
  etapesFaites: number; etape: number; etapeLabel: string; attente: string | null; chefs: { userId: string; nom: string }[];
};

/** Une dalle est réalisée après ses 11 étapes, coulée après la 7e. */
const TOTAL = 11;
const COULAGE = 7;

type Chantier = { projetId: string; code: string; libelle: string; ville: string | null; bloque: boolean; chefs: string[]; dalles: Dalle[] };

/**
 * Mes chantiers : les dalles qui attendent quelqu'un en tête, puis un bloc par projet en cours,
 * avec une barre par dalle et les prochaines étapes. Une dalle s'ouvre sur son suivi.
 */
export function ParChantier({ q, chef, rev, onSuivi, filtres = "" }: { q: string; chef: string; rev: number; filtres?: string; onSuivi: (s: { projetId: string; dalleId: string }) => void }) {
  const { lisere } = useThemesEntite();
  const [dalles, setDalles] = useState<Dalle[] | null>(null);
  const [erreur, setErreur] = useState("");

  useEffect(() => {
    const p = new URLSearchParams(filtres);
    p.set("etat", "actifs"); p.set("taille", "400");
    if (q) p.set("q", q);
    if (chef) p.set("chef", chef);
    api<{ items: Dalle[] }>(`/chantier?${p}`).then((r) => { setDalles(r.items); setErreur(""); }).catch(() => setErreur("Chargement impossible."));
  }, [q, chef, rev, filtres]);

  if (erreur) return <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>;
  if (!dalles) return <div className="attente h-64" />;

  const chantiers = Object.values(dalles.reduce<Record<string, Chantier>>((acc, d) => {
    const c = acc[d.projetId] ??= { projetId: d.projetId, code: d.projetCode, libelle: d.projetLibelle, ville: d.ville, bloque: d.bloque, chefs: [], dalles: [] };
    c.dalles.push(d);
    d.chefs.forEach((x) => { if (!c.chefs.includes(x.nom)) c.chefs.push(x.nom); });
    return acc;
  }, {}));
  // En attente : une dalle commencée qui attend une validation, ou dont le projet est bloqué (une dalle pas commencée n'est pas une urgence).
  const enAttente = dalles.filter((d) => d.etapesFaites < TOTAL && (d.bloque || (d.attente && d.etapesFaites > 0)));

  if (chantiers.length === 0) {
    return (
      <div className="rounded-xl border border-bordure bg-white px-6 py-14 text-center">
        <div className="font-display font-bold">Aucun chantier en cours</div>
        <div className="text-secondaire">Les projets dont une dalle reste à réaliser apparaissent ici.</div>
      </div>
    );
  }

  return (
    <div className="space-y-5">
      {enAttente.length > 0 && (
        <section aria-labelledby="attente-titre" className="rounded-xl border border-orange-texte/25 bg-orange-fond/60 p-4">
          <h2 id="attente-titre" className="mb-2 flex items-center gap-2 text-[15px] font-bold text-orange-texte"><AlertTriangle size={16} aria-hidden />En attente ({enAttente.length})</h2>
          <ul className="grid gap-2 md:grid-cols-2">
            {enAttente.slice(0, 8).map((d) => (
              <li key={d.dalleId}>
                <button type="button" onClick={() => onSuivi({ projetId: d.projetId, dalleId: d.dalleId })}
                  style={lisere(d.projetCode)} className="flex w-full cursor-pointer flex-col rounded-lg bg-white px-3 py-2 text-left text-[13px] hover:ring-1 hover:ring-orange-texte/40">
                  <NomDalle enLigne reference={d.reference} emplacement={d.emplacement} suite={<span className="font-semibold text-texte">{d.projetLibelle}</span>} />
                  <span className="text-secondaire">{d.bloque ? "Projet bloqué" : `${d.etapeLabel} : ${d.attente}`}</span>
                </button>
              </li>
            ))}
          </ul>
          {enAttente.length > 8 && <p className="mt-2 text-[13px] text-orange-texte">Et {enAttente.length - 8} autre{enAttente.length - 8 > 1 ? "s" : ""} : utilisez la vue par dalle pour les voir toutes.</p>}
        </section>
      )}

      <div className="grid gap-4 xl:grid-cols-2">
        {chantiers.map((c) => {
          const coulees = c.dalles.filter((d) => d.etapesFaites >= COULAGE).length;
          const suivantes = c.dalles.filter((d) => d.etapesFaites > 0 && d.etapesFaites < TOTAL).sort((a, b) => b.etapesFaites - a.etapesFaites).slice(0, 3);
          return (
            <section key={c.projetId} className="flex flex-col gap-3 rounded-xl border border-bordure bg-white p-4" style={lisere(c.code)}>
              <div className="flex items-start justify-between gap-3">
                <div className="min-w-0">
                  <Link href={`/projets/${c.projetId}#chantier`} className="font-display text-[17px] font-bold leading-snug hover:text-marine">{c.libelle}</Link>
                  <div className="text-[13px] text-secondaire">{[c.code, c.ville, c.chefs.join(", ") || "Aucun chef de chantier"].filter(Boolean).join(" · ")}</div>
                </div>
                <span className="shrink-0 font-display font-semibold text-secondaire">{coulees} / {c.dalles.length} coulées</span>
              </div>
              {/* Une barre par dalle, de la première à la dernière ; un clic ouvre son suivi. */}
              <div className="flex gap-[3px]" role="list" aria-label="Dalles du chantier">
                {c.dalles.map((d) => (
                  <button key={d.dalleId} type="button" role="listitem" onClick={() => onSuivi({ projetId: d.projetId, dalleId: d.dalleId })}
                    title={`${citerDalle(d)} : ${d.etapesFaites >= TOTAL ? "réalisée" : `${d.etapeLabel} (${d.etapesFaites} étape${d.etapesFaites > 1 ? "s" : ""} sur ${TOTAL})`}`}
                    aria-label={`${citerDalle(d)} : ${d.etapesFaites} étapes sur ${TOTAL}`}
                    className={cn("h-3 min-w-2 flex-1 cursor-pointer rounded-sm",
                      d.bloque ? "bg-rouge-vif" : d.etapesFaites >= TOTAL ? "bg-marine" : d.etapesFaites === 0 ? "bg-neutre-fond" : d.attente ? "bg-gaine" : "bg-[#8f9bd0]")} />
                ))}
              </div>
              {suivantes.length > 0 ? (
                <ul className="space-y-1 text-[14px]">
                  {suivantes.map((d) => (
                    <li key={d.dalleId}>
                      <button type="button" onClick={() => onSuivi({ projetId: d.projetId, dalleId: d.dalleId })} className="cursor-pointer text-left hover:text-marine">
                        <span className="font-display font-semibold">{niveauDalle(d)}</span>
                        <span className="text-secondaire"> · prochaine étape : </span>{d.etapeLabel}
                      </button>
                    </li>
                  ))}
                </ul>
              ) : <p className="text-[14px] text-secondaire">Aucune dalle commencée.</p>}
            </section>
          );
        })}
      </div>
      <p className="text-[13px] text-secondaire">Une barre par dalle : bleu marine réalisée, bleu clair en cours, orange en attente d&apos;une validation, rouge projet bloqué, gris pas commencée.</p>
    </div>
  );
}
