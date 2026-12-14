"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { filtrerDecimal, formatDate, formatDH, formatNombre, lireNombre } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Erreur, TH, THEAD } from "./commun";
import { MOIS_COURTS, type VueCarnet } from "./types";

const cle = (id: string, i: number) => `${id}|${i}`;
const texte = (n: number) => (n > 0 ? String(n).replace(".", ",") : "");
const nombre = (s: string | undefined) => (s?.trim() ? lireNombre(s) : 0);

/**
 * Grille du carnet : une ligne par affaire accrochée pas encore entièrement livrée. Commandé, livré et reste se lisent sur les pièces liées
 * (décision D16) ; seules les prévisions de livraison des six mois se saisissent. Un montant vide ou nul retire la prévision du mois.
 * « Non planifié » = reste moins les prévisions des mois affichés et au-delà. Sur téléphone, chaque affaire devient une carte.
 */
export function Grille({ vue, onEnregistre }: { vue: VueCarnet; onEnregistre: () => Promise<void> }) {
  const [saisie, setSaisie] = useState<Record<string, string>>({});
  const [erreur, setErreur] = useState("");
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);

  // Les valeurs repartent de l'API à chaque rechargement.
  useEffect(() => {
    setSaisie(Object.fromEntries(vue.lignes.flatMap((l) => l.previsions.map((m, i) => [cle(l.affaireId, i), texte(m)]))));
  }, [vue]);

  const modifiables = vue.lignes.filter((l) => l.peutModifier);
  const modifiees = useMemo(() => modifiables.flatMap((l) => l.previsions.map((m, i) => ({ l, i, m }))).filter(({ l, i, m }) => nombre(saisie[cle(l.affaireId, i)]) !== m),
    [modifiables, saisie]);

  const enregistrer = async () => {
    setEnvoi(true); setErreur(""); setMessage("");
    try {
      const lignes = modifiees.map(({ l, i }) => ({ affaireId: l.affaireId, annee: vue.mois[i].annee, mois: vue.mois[i].mois, montant: nombre(saisie[cle(l.affaireId, i)]) }));
      const r = await api<{ enregistrees: number; retirees: number }>("/commercial/carnet/previsions", { method: "PUT", body: JSON.stringify({ lignes }) });
      setMessage(`Prévisions enregistrées (${r.enregistrees} saisie${r.enregistrees > 1 ? "s" : ""}, ${r.retirees} retirée${r.retirees > 1 ? "s" : ""}).`);
      await onEnregistre();
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); }
    finally { setEnvoi(false); }
  };

  const prevu = (l: VueCarnet["lignes"][number]) => l.previsions.reduce((s, _, i) => s + nombre(saisie[cle(l.affaireId, i)]), 0);
  const nonPlanifie = (l: VueCarnet["lignes"][number]) => Math.max(0, l.reste - prevu(l) - l.prevuApres);
  const totalMois = (i: number) => vue.lignes.reduce((s, l) => s + nombre(saisie[cle(l.affaireId, i)]), 0);
  const totalNonPlanifie = vue.lignes.reduce((s, l) => s + nonPlanifie(l), 0);

  if (vue.lignes.length === 0)
    return <p className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">Aucune affaire accrochée en cours de livraison.</p>;

  return (
    <div>
      <Erreur message={erreur} />
      {message && <div role="status" className="mb-4 rounded-lg bg-vert-fond px-4 py-3 text-[13px] text-vert-texte">{message}</div>}
      <div className="overflow-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full min-w-[1100px] text-left text-[13px]">
          <thead className={THEAD}>
            <tr>
              <th className={TH}>Affaire</th><th className={TH}>Commercial</th><th className={TH}>Accrochée le</th>
              <th className={`${TH} text-right`}>Commandé HT</th><th className={`${TH} text-right`}>Livré HT</th><th className={`${TH} min-w-[110px]`}>Avancement</th>
              <th className={`${TH} text-right`}>Reste HT</th>
              {vue.mois.map((m, i) => <th key={i} className={`${TH} text-right`}>{MOIS_COURTS[m.mois - 1]} {String(m.annee).slice(2)}</th>)}
              <th className={`${TH} text-right`}>Au-delà</th><th className={`${TH} text-right`}>Non planifié</th>
            </tr>
          </thead>
          <tbody>
            {vue.lignes.map((l) => {
              const avance = l.commande > 0 ? Math.min(100, Math.round((l.livre * 100) / l.commande)) : 0;
              const np = nonPlanifie(l);
              return (
                <tr key={l.affaireId} className="border-b border-bordure align-top last:border-0">
                  <td className="px-3 py-2">
                    <Link href={`/commercial/fiches/${l.ficheId}`} className="font-semibold text-marine hover:underline">{l.client || l.code}</Link>
                    <div className="text-[12px] text-secondaire">
                      <Link href={`/commercial/affaires/${l.affaireId}`} className="hover:underline">{l.code}</Link>{l.projet ? ` · ${l.projet}` : ""} · {SOCIETES[l.entite] ?? l.entite}
                    </div>
                    {l.estimeARelier && <Badge ton="orange" className="mt-1">Estimé, à relier</Badge>}
                  </td>
                  <td className="px-3 py-2" data-label="Commercial">{l.commercialNom}</td>
                  <td className="px-3 py-2 text-secondaire" data-label="Accrochée le">{formatDate(l.dateAccroche)}</td>
                  <td className="px-3 py-2 text-right font-display" data-label="Commandé HT">{formatNombre(l.commande)}</td>
                  <td className="px-3 py-2 text-right font-display" data-label="Livré HT">{formatNombre(l.livre)}</td>
                  <td className="px-3 py-2" data-label="Avancement">
                    <div className="flex items-center justify-end gap-1.5">
                      <div className="h-1.5 w-16 rounded bg-fond"><div className="h-1.5 rounded bg-marine" style={{ width: `${avance}%` }} /></div>
                      <span className="w-9 text-right text-[12px] font-semibold">{avance} %</span>
                    </div>
                  </td>
                  <td className="px-3 py-2 text-right font-display font-bold" data-label="Reste HT">{formatNombre(l.reste)}</td>
                  {l.previsions.map((m, i) => (
                    <td key={i} className="px-3 py-1.5 text-right" data-label={`${MOIS_COURTS[vue.mois[i].mois - 1]} ${vue.mois[i].annee}`}>
                      {l.peutModifier ? (
                        <Input inputMode="decimal" aria-label={`${l.client} : livraison prévue ${MOIS_COURTS[vue.mois[i].mois - 1]} ${vue.mois[i].annee}`} placeholder="0"
                          className="ml-auto h-9 w-28 text-right" value={saisie[cle(l.affaireId, i)] ?? ""}
                          onChange={(e) => setSaisie((s) => ({ ...s, [cle(l.affaireId, i)]: filtrerDecimal(e.target.value, true) }))} />
                      ) : <span className="font-display">{m > 0 ? formatNombre(m) : ""}</span>}
                    </td>
                  ))}
                  <td className="px-3 py-2 text-right font-display text-secondaire" data-label="Au-delà">{l.prevuApres > 0 ? formatNombre(l.prevuApres) : ""}</td>
                  <td className={`px-3 py-2 text-right font-display font-semibold ${np > 0 ? "text-rouge-texte" : "text-secondaire"}`} data-label="Non planifié">{np > 0 ? formatNombre(np) : "0"}</td>
                </tr>
              );
            })}
          </tbody>
          <tfoot>
            <tr className="border-t border-bordure-forte bg-fond font-semibold">
              <td className="px-3 py-2">Total ({vue.totaux.affaires} affaire{vue.totaux.affaires > 1 ? "s" : ""})</td>
              <td /><td />
              <td className="px-3 py-2 text-right font-display" data-label="Commandé HT">{formatNombre(vue.totaux.commande)}</td>
              <td className="px-3 py-2 text-right font-display" data-label="Livré HT">{formatNombre(vue.totaux.livre)}</td>
              <td />
              <td className="px-3 py-2 text-right font-display" data-label="Reste HT">{formatNombre(vue.totaux.reste)}</td>
              {vue.mois.map((m, i) => <td key={i} className="px-3 py-2 text-right font-display" data-label={`${MOIS_COURTS[m.mois - 1]} ${m.annee}`}>{formatNombre(totalMois(i))}</td>)}
              <td className="px-3 py-2 text-right font-display" data-label="Au-delà">{formatNombre(vue.totaux.prevuApres)}</td>
              <td className="px-3 py-2 text-right font-display" data-label="Non planifié">{formatDH(totalNonPlanifie)}</td>
            </tr>
          </tfoot>
        </table>
      </div>
      {modifiables.length > 0 && (
        <div className="mt-4 flex flex-wrap items-center justify-between gap-3">
          <p className="max-w-3xl text-[12px] text-secondaire">
            Un montant vide ou nul retire la prévision du mois. Une affaire entièrement livrée sort du carnet et passe en « Concrétisée ». « Non planifié » = reste moins les prévisions.
          </p>
          <Button onClick={enregistrer} disabled={envoi || modifiees.length === 0}>{envoi ? "Enregistrement..." : modifiees.length === 0 ? "Aucune modification" : `Enregistrer ${modifiees.length} modification${modifiees.length > 1 ? "s" : ""}`}</Button>
        </div>
      )}
    </div>
  );
}
