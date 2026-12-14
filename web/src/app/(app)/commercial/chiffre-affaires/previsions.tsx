"use client";

import { useCallback, useEffect, useState } from "react";
import { AttenteFiche } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { filtrerDecimal, formatDH, formatNombre, lireNombre } from "@/lib/utils";
import { Erreur, TH, THEAD } from "./commun";
import { DECADES, MOIS_LONGS, type Periode, type VuePrevisions } from "./types";

const texte = (n: number | null) => (n === null ? "" : String(n).replace(".", ","));

/**
 * CA prévu par région commerciale et par décade, pour une société. Une case vide n'a rien de saisi (un zéro retire la prévision) ;
 * une région désactivée garde ses prévisions mais n'en reçoit pas de nouvelles. Sans société choisie, la lecture additionne les deux.
 */
export function Previsions({ p }: { p: Periode }) {
  const [vue, setVue] = useState<VuePrevisions | null>(null);
  const [saisie, setSaisie] = useState<Record<string, string>>({});
  const [erreur, setErreur] = useState("");
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);

  const charger = useCallback(async () => {
    const q = new URLSearchParams({ annee: String(p.annee), mois: String(p.mois) });
    if (p.entite) q.set("entite", p.entite);
    try {
      const v = await api<VuePrevisions>(`/commercial/chiffre-affaires/previsions?${q}`);
      setVue(v); setErreur("");
      setSaisie(Object.fromEntries(v.regions.flatMap((r) => r.decades.map((d, i) => [`${r.id}|${i + 1}`, texte(d)]))));
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Les prévisions n'ont pas pu être chargées."); }
  }, [p.annee, p.mois, p.entite]);
  useEffect(() => { setVue(null); setMessage(""); charger(); }, [charger]);

  if (!vue) return erreur ? <Erreur message={erreur} /> : <AttenteFiche />;
  const lecture = !vue.modifiable;
  const valeur = (id: string, d: number) => (saisie[`${id}|${d}`]?.trim() ? lireNombre(saisie[`${id}|${d}`]) : 0);
  const totalDecade = (d: number) => vue.regions.reduce((s, r) => s + valeur(r.id, d), 0);

  const enregistrer = async () => {
    setEnvoi(true); setErreur(""); setMessage("");
    try {
      const lignes = vue.regions.flatMap((r) => [1, 2, 3].map((d) => ({ regionId: r.id, decade: d, montant: saisie[`${r.id}|${d}`]?.trim() ? lireNombre(saisie[`${r.id}|${d}`]) : null })));
      await api("/commercial/chiffre-affaires/previsions", { method: "PUT", body: JSON.stringify({ annee: p.annee, mois: p.mois, entite: p.entite, lignes }) });
      setMessage("Prévisions enregistrées.");
      await charger();
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); }
    finally { setEnvoi(false); }
  };

  return (
    <div>
      <p className="mb-3 text-[13px] text-secondaire">
        CA prévu de {MOIS_LONGS[p.mois - 1].toLowerCase()} {p.annee}, par région commerciale et par décade (HT).
        {lecture && (p.entite ? " Consultation seule." : " Choisissez une société pour saisir : sans société, les deux s'additionnent en lecture seule.")}
      </p>
      <Erreur message={erreur} />
      {message && <div role="status" className="mb-4 rounded-lg bg-vert-fond px-4 py-3 text-[13px] text-vert-texte">{message}</div>}
      {vue.regions.length === 0 ? (
        <p className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">Aucune région commerciale. Créez-les dans les paramètres commerciaux.</p>
      ) : (
        <div className="overflow-auto rounded-xl border border-bordure bg-white">
          <table className="tableau-cartes w-full min-w-[640px] text-left text-[13px]">
            <thead className={THEAD}>
              <tr><th className={TH}>Région</th>{DECADES.map((d) => <th key={d} className={`${TH} text-right`}>{d}</th>)}<th className={`${TH} text-right`}>Total</th></tr>
            </thead>
            <tbody>
              {vue.regions.map((r) => (
                <tr key={r.id} className="border-b border-bordure last:border-0">
                  <td className="px-3 py-2 font-semibold">{r.nom}{!r.actif && <span className="ml-2 text-[12px] font-normal text-attenue">désactivée</span>}</td>
                  {[1, 2, 3].map((d) => (
                    <td key={d} className="px-3 py-1.5 text-right">
                      {lecture ? <span className="font-display">{r.decades[d - 1] === null ? "" : formatNombre(r.decades[d - 1]!)}</span> : (
                        <Input inputMode="decimal" aria-label={`${r.nom}, ${DECADES[d - 1]}`} className="ml-auto h-9 w-36 text-right" placeholder="0"
                          disabled={!r.actif && r.decades[d - 1] === null} value={saisie[`${r.id}|${d}`] ?? ""}
                          onChange={(e) => setSaisie((s) => ({ ...s, [`${r.id}|${d}`]: filtrerDecimal(e.target.value, true) }))} />
                      )}
                    </td>
                  ))}
                  <td className="px-3 py-2 text-right font-display font-semibold">{formatNombre([1, 2, 3].reduce((s, d) => s + (lecture ? (r.decades[d - 1] ?? 0) : valeur(r.id, d)), 0))}</td>
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr className="border-t border-bordure-forte bg-fond font-semibold">
                <td className="px-3 py-2">Total</td>
                {[1, 2, 3].map((d) => <td key={d} className="px-3 py-2 text-right font-display">{formatNombre(lecture ? vue.regions.reduce((s, r) => s + (r.decades[d - 1] ?? 0), 0) : totalDecade(d))}</td>)}
                <td className="px-3 py-2 text-right font-display">{formatDH(lecture ? vue.total : [1, 2, 3].reduce((s, d) => s + totalDecade(d), 0))}</td>
              </tr>
            </tfoot>
          </table>
        </div>
      )}
      {!lecture && vue.regions.length > 0 && (
        <div className="mt-4 flex justify-end"><Button onClick={enregistrer} disabled={envoi}>{envoi ? "Enregistrement..." : "Enregistrer les prévisions"}</Button></div>
      )}
    </div>
  );
}
