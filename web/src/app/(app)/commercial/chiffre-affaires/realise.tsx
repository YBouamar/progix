"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { BarresHorizontales, COULEUR_UNIQUE } from "@/components/graphes";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Select } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatDH, formatNombre } from "@/lib/utils";
import { Carte, Erreur, Indicateur, TH, THEAD } from "./commun";
import { DECADES, MOIS_LONGS, ORIGINES, SOURCES_PIECE, type Periode, type TotalCommercial, type VueRealise } from "./types";

/** CA réalisé du mois : total et décades, par commercial (avec « Non affecté »), par activité, par client et décade, et les pièces avec leur attribution. */
export function Realise({ p, mien }: { p: Periode; mien: boolean }) {
  const [vue, setVue] = useState<VueRealise | null>(null);
  const [erreur, setErreur] = useState("");
  const [filtre, setFiltre] = useState("");
  const [liste, setListe] = useState<TotalCommercial[]>([]);

  // Un changement de période relâche le filtre, dont la liste dépend du mois.
  useEffect(() => { setFiltre(""); }, [p.annee, p.mois, p.entite]);
  useEffect(() => {
    let annule = false;
    const q = new URLSearchParams({ annee: String(p.annee), mois: String(p.mois) });
    if (p.entite) q.set("entite", p.entite);
    if (filtre === "non") q.set("nonAffecte", "true"); else if (filtre) q.set("commercialId", filtre);
    setVue(null);
    api<VueRealise>(`/commercial/chiffre-affaires/realise?${q}`).then((v) => {
      if (annule) return;
      setVue(v); setErreur("");
      if (!filtre) setListe(v.parCommercial);
    }).catch((e) => { if (!annule) setErreur(e instanceof ApiError ? e.message : "Le CA n'a pas pu être chargé."); });
    return () => { annule = true; };
  }, [p.annee, p.mois, p.entite, filtre]);

  if (erreur) return <Erreur message={erreur} />;
  if (!vue) return <AttenteFiche />;
  const titre = `${MOIS_LONGS[p.mois - 1]} ${p.annee}`;

  return (
    <div className="flex flex-col gap-4">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <Indicateur label={`CA commercial HT, ${titre.toLowerCase()}`} valeur={formatDH(vue.total)} aide={filtre ? "pour le filtre choisi" : undefined} />
        {vue.decades.map((d, i) => <Indicateur key={i} label={DECADES[i]} valeur={formatDH(d)} />)}
      </div>

      {!mien && liste.length > 0 && (
        <div className="flex flex-wrap items-center gap-2 text-[13px]">
          <span className="text-secondaire">Afficher</span>
          <Select className="w-auto" aria-label="Commercial" value={filtre} onChange={(e) => setFiltre(e.target.value)}>
            <option value="">Tous les commerciaux</option>
            {liste.map((c) => <option key={c.commercialId ?? "non"} value={c.commercialId ?? "non"}>{c.nom}</option>)}
          </Select>
        </div>
      )}

      <div className="grid gap-4 lg:grid-cols-2">
        <Carte titre="CA par commercial" aide="Le total comprend la ligne « Non affecté » : la somme des commerciaux retombe sur le total du mois.">
          <BarresHorizontales unite="CA commercial HT" format={(n) => `${formatNombre(n)} DH`} vide="Aucun CA ce mois-ci."
            donnees={vue.parCommercial.map((c) => ({ id: c.commercialId ?? "non", label: c.nom, valeur: c.montant, couleur: c.commercialId ? COULEUR_UNIQUE : "#8a90a6",
              detail: c.decades.map((d, i) => `${DECADES[i]} : ${formatNombre(d)} DH`).join(" · ") }))} />
        </Carte>
        <Carte titre="CA par activité" aide="Libellés du Paramétrage ; « Ventes directes » pour le négoce.">
          <BarresHorizontales unite="CA commercial HT" format={(n) => `${formatNombre(n)} DH`} vide="Aucun CA ce mois-ci."
            donnees={vue.parActivite.map((a) => ({ id: a.activite, label: a.libelle, valeur: a.montant }))} />
        </Carte>
      </div>

      <Carte titre="CA par client et par décade" aide="Un client apparaît une fois par commercial attributaire.">
        {vue.clients.length === 0 ? <p className="py-4 text-center text-[13px] text-secondaire">Aucun CA ce mois-ci.</p> : (
          <div className="overflow-auto rounded-lg border border-bordure">
            <table className="tableau-cartes w-full min-w-[820px] text-left text-[13px]">
              <thead className={THEAD}>
                <tr>
                  <th className={TH}>Client</th><th className={TH}>Région</th><th className={TH}>Commercial</th>
                  {DECADES.map((d) => <th key={d} className={`${TH} text-right`}>{d}</th>)}
                  <th className={`${TH} text-right`}>Total</th>
                </tr>
              </thead>
              <tbody>
                {vue.clients.map((c) => (
                  <tr key={`${c.partenaireId}-${c.entite}-${c.commercialId}`} className="border-b border-bordure last:border-0">
                    <td className="px-3 py-2">
                      {c.ficheId ? <Link href={`/commercial/fiches/${c.ficheId}`} className="font-semibold text-marine hover:underline">{c.nom}</Link> : <span className="font-semibold">{c.nom || "?"}</span>}
                      <div className="text-[12px] text-secondaire">{c.codeClient ?? ""}</div>
                    </td>
                    <td className="px-3 py-2 text-secondaire">{c.region ?? "Sans région"}</td>
                    <td className="px-3 py-2">{c.commercialId ? c.commercialNom : <Badge ton="orange">Non affecté</Badge>}</td>
                    {c.decades.map((d, i) => <td key={i} className="px-3 py-2 text-right font-display">{d ? formatNombre(d) : ""}</td>)}
                    <td className="px-3 py-2 text-right font-display font-semibold">{formatNombre(c.total)}</td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr className="border-t border-bordure-forte bg-fond font-semibold">
                  <td className="px-3 py-2" colSpan={3}>Total</td>
                  {vue.decades.map((d, i) => <td key={i} className="px-3 py-2 text-right font-display">{formatNombre(d)}</td>)}
                  <td className="px-3 py-2 text-right font-display">{formatNombre(vue.total)}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        )}
      </Carte>

      <details className="rounded-xl border border-bordure bg-white p-4 sm:p-5">
        <summary className="cursor-pointer font-display text-[16px] font-bold">Pièces du mois et attribution ({vue.pieces.length})</summary>
        <p className="mb-3 mt-1 text-[12px] text-secondaire">Factures et avoirs retenus (avoir en négatif, à sa date), avec le commercial attributaire et la règle qui l&apos;a désigné.</p>
        <div className="overflow-auto rounded-lg border border-bordure">
          <table className="tableau-cartes w-full min-w-[820px] text-left text-[13px]">
            <thead className={THEAD}>
              <tr><th className={TH}>Pièce</th><th className={TH}>Date</th><th className={TH}>Client</th><th className={TH}>Commercial</th><th className={TH}>Attribution</th><th className={`${TH} text-right`}>Montant HT</th></tr>
            </thead>
            <tbody>
              {vue.pieces.map((x) => (
                <tr key={`${x.source}-${x.id}`} className="border-b border-bordure last:border-0">
                  <td className="px-3 py-2"><span className="font-semibold">{x.numero}</span><div className="text-[12px] text-secondaire">{SOURCES_PIECE[x.type] ?? x.type}</div></td>
                  <td className="px-3 py-2">{formatDate(x.date)}</td>
                  <td className="px-3 py-2">{x.client ?? ""}</td>
                  <td className="px-3 py-2">{x.commercialNom}</td>
                  <td className="px-3 py-2 text-secondaire">
                    {x.affaireId ? <Link href={`/commercial/affaires/${x.affaireId}`} className="text-marine hover:underline">{ORIGINES[x.origine] ?? x.origine}</Link> : (ORIGINES[x.origine] ?? x.origine)}
                  </td>
                  <td className="px-3 py-2 text-right font-display">{formatNombre(x.montantHT)}</td>
                </tr>
              ))}
              {vue.pieces.length === 0 && <tr><td colSpan={6} className="px-3 py-6 text-center text-secondaire">Aucune pièce.</td></tr>}
            </tbody>
          </table>
        </div>
      </details>
    </div>
  );
}
