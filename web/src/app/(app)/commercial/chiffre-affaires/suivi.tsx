"use client";

import { useEffect, useState } from "react";
import { AttenteFiche } from "@/components/ui/attente";
import { api, ApiError } from "@/lib/api";
import { cn, formatNombre } from "@/lib/utils";
import { Erreur, TH, THEAD } from "./commun";
import { MOIS_LONGS, type CelluleSuivi, type Periode, type VueSuivi } from "./types";

/** Écart en % : vert au-dessus du prévu, rouge en dessous ; rien pour une décade à venir ou sans prévu. */
function Ecart({ c }: { c: CelluleSuivi }) {
  if (c.aVenir) return <span className="text-[12px] text-attenue">à venir</span>;
  if (c.ecart === null) return <span className="text-[12px] text-attenue">sans prévu</span>;
  return (
    <span className={cn("text-[12px] font-semibold", c.ecart >= 0 ? "text-vert-texte" : "text-rouge-texte")}>
      {c.ecart >= 0 ? "+" : ""}{c.ecart.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} %
    </span>
  );
}

/** Suivi du réalisé contre le prévu par région et décade, avec le cumul du mois et de l'année. Une décade pas commencée n'est pas comparée. */
export function Suivi({ p }: { p: Periode }) {
  const [vue, setVue] = useState<VueSuivi | null>(null);
  const [erreur, setErreur] = useState("");
  useEffect(() => {
    let annule = false;
    const q = new URLSearchParams({ annee: String(p.annee), mois: String(p.mois) });
    if (p.entite) q.set("entite", p.entite);
    setVue(null);
    api<VueSuivi>(`/commercial/chiffre-affaires/suivi?${q}`).then((v) => { if (!annule) { setVue(v); setErreur(""); } })
      .catch((e) => { if (!annule) setErreur(e instanceof ApiError ? e.message : "Le suivi n'a pas pu être chargé."); });
    return () => { annule = true; };
  }, [p.annee, p.mois, p.entite]);

  if (erreur) return <Erreur message={erreur} />;
  if (!vue) return <AttenteFiche />;
  return (
    <div>
      <p className="mb-3 text-[13px] text-secondaire">
        CA commercial HT réalisé, prévu et écart par région de {MOIS_LONGS[p.mois - 1].toLowerCase()} {p.annee}. La région d&apos;une vente est celle du client chez la société.
        Le prévu d&apos;une décade pas encore commencée n&apos;entre pas dans les cumuls.
      </p>
      <div className="overflow-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full min-w-[860px] text-left text-[13px]">
          <thead className={THEAD}>
            <tr><th className={TH}>Région</th>{vue.colonnes.map((c) => <th key={c} className={`${TH} text-right`}>{c}</th>)}</tr>
          </thead>
          <tbody>
            {vue.lignes.map((l) => (
              <tr key={l.regionId ?? l.nom} className={cn("border-b border-bordure last:border-0", l.total && "bg-fond font-semibold")}>
                <td className="px-3 py-2 font-semibold">{l.nom}</td>
                {l.cellules.map((c, i) => (
                  <td key={i} className="px-3 py-2 text-right">
                    <div className="font-display">{formatNombre(c.reel)}</div>
                    <div className="text-[12px] font-normal text-secondaire">{c.prevu ? `prévu ${formatNombre(c.prevu)}` : "prévu : 0"}</div>
                    <Ecart c={c} />
                  </td>
                ))}
              </tr>
            ))}
            {vue.lignes.length === 0 && <tr><td colSpan={vue.colonnes.length + 1} className="px-3 py-6 text-center text-secondaire">Aucune donnée pour cette période.</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  );
}
