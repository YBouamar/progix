"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { FileDown } from "lucide-react";
import { Colonnes, COULEUR_UNIQUE } from "@/components/graphes";
import { AttenteFiche } from "@/components/ui/attente";
import { Input } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { cn, formatDH, formatNombre } from "@/lib/utils";
import { Carte, Erreur, TH, THEAD } from "./commun";
import { SOCIETES } from "../commun/libelles";
import type { Periode, VueAnnuelle } from "./types";

/**
 * CA par client et par société sur cinq ans : CA commercial HT de PROGIX plus CA historique importé (d'avant PROGIX).
 * Évolution = dernière année divisée par l'année précédente. Export Excel des mêmes chiffres.
 */
export function Annuel({ p }: { p: Periode }) {
  const [vue, setVue] = useState<VueAnnuelle | null>(null);
  const [erreur, setErreur] = useState("");
  const [recherche, setRecherche] = useState("");

  const q = useMemo(() => { const x = new URLSearchParams({ annee: String(p.annee) }); if (p.entite) x.set("entite", p.entite); return x.toString(); }, [p.annee, p.entite]);
  useEffect(() => {
    let annule = false;
    setVue(null);
    api<VueAnnuelle>(`/commercial/chiffre-affaires/annuel?${q}`).then((v) => { if (!annule) { setVue(v); setErreur(""); } })
      .catch((e) => { if (!annule) setErreur(e instanceof ApiError ? e.message : "Le CA annuel n'a pas pu être chargé."); });
    return () => { annule = true; };
  }, [q]);

  if (erreur) return <Erreur message={erreur} />;
  if (!vue) return <AttenteFiche />;
  const filtre = recherche.trim().toLowerCase();
  const lignes = filtre ? vue.lignes.filter((l) => `${l.nom} ${l.codeClient ?? ""} ${l.commercialNom ?? ""} ${l.region ?? ""}`.toLowerCase().includes(filtre)) : vue.lignes;
  const n = vue.annees.length;
  const total = (i: number) => lignes.reduce((s, l) => s + l.montants[i], 0);

  return (
    <div className="flex flex-col gap-4">
      <Carte titre="CA commercial HT sur cinq ans" aide="Part facturée dans PROGIX et part historique importée, tous clients (sans le filtre de recherche).">
        <Colonnes categories={vue.annees.map(String)} format={(x) => `${formatNombre(x)} DH`} tableau surligne={n - 1}
          series={[
            { id: "progix", label: "Facturé dans PROGIX", couleur: COULEUR_UNIQUE, valeurs: vue.totaux.map((t, i) => t - vue.totauxHistorique[i]) },
            { id: "historique", label: "Historique importé", couleur: "#eda100", valeurs: vue.totauxHistorique },
          ]} />
      </Carte>

      <div className="flex flex-wrap items-center justify-between gap-2">
        <Input className="max-w-xs" placeholder="Rechercher un client, un commercial..." aria-label="Rechercher" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
        <a href={`/api/commercial/chiffre-affaires/export.xlsx?${q}`} className="inline-flex h-10 items-center gap-2 rounded-lg border border-bordure-forte bg-white px-4 text-sm font-semibold hover:bg-fond">
          <FileDown size={15} aria-hidden />Export Excel
        </a>
      </div>

      <div className="overflow-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full min-w-[980px] text-left text-[13px]">
          <thead className={THEAD}>
            <tr>
              <th className={TH}>Client</th><th className={TH}>Société</th><th className={TH}>Région</th><th className={TH}>Commercial</th>
              {vue.annees.map((a) => <th key={a} className={`${TH} text-right`}>{a}</th>)}
              <th className={`${TH} text-right`}>Évolution</th>
            </tr>
          </thead>
          <tbody>
            {lignes.map((l) => (
              <tr key={`${l.partenaireId}-${l.entite}`} className="border-b border-bordure last:border-0">
                <td className="px-3 py-2">
                  {l.ficheId ? <Link href={`/commercial/fiches/${l.ficheId}`} className="font-semibold text-marine hover:underline">{l.nom}</Link> : <span className="font-semibold">{l.nom || "?"}</span>}
                  <div className="text-[12px] text-secondaire">{l.codeClient ?? ""}</div>
                </td>
                <td className="px-3 py-2 text-secondaire">{SOCIETES[l.entite] ?? l.entite}</td>
                <td className="px-3 py-2 text-secondaire">{l.region ?? ""}</td>
                <td className="px-3 py-2">{l.commercialNom ?? ""}</td>
                {l.montants.map((m, i) => (
                  <td key={i} className="px-3 py-2 text-right font-display">
                    {m ? formatNombre(m) : ""}
                    {l.historique[i] > 0 && <div className="text-[11px] font-sans font-normal text-attenue">dont {formatNombre(l.historique[i])} historique</div>}
                  </td>
                ))}
                <td className={cn("px-3 py-2 text-right font-semibold", l.evolution === null ? "text-attenue" : l.evolution >= 0 ? "text-vert-texte" : "text-rouge-texte")}>
                  {l.evolution === null ? "" : `${l.evolution >= 0 ? "+" : ""}${l.evolution.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} %`}
                </td>
              </tr>
            ))}
            {lignes.length === 0 && <tr><td colSpan={5 + n} className="px-3 py-6 text-center text-secondaire">Aucun CA sur cette période.</td></tr>}
          </tbody>
          <tfoot>
            <tr className="border-t border-bordure-forte bg-fond font-semibold">
              <td className="px-3 py-2" colSpan={4}>Total{filtre ? " (recherche)" : ""}</td>
              {vue.annees.map((a, i) => <td key={a} className="px-3 py-2 text-right font-display">{formatNombre(total(i))}</td>)}
              <td />
            </tr>
          </tfoot>
        </table>
      </div>
      <p className="text-[12px] text-secondaire">
        CA commercial HT : factures moins avoirs (avoir à sa date), post-tension et ventes directes, cessions exclues, plus le CA historique importé d&apos;avant PROGIX. Total général {formatDH(vue.totaux.reduce((s, x) => s + x, 0))}.
      </p>
    </div>
  );
}
