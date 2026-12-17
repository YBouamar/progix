"use client";

import { useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, OPTIONS_SOCIETES, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Select } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate, formatDH, formatNombre } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Erreur, Indicateur, sansZero, TH, THEAD, type OuvrirRelance } from "./commun";
import type { LigneBalance, Solde, VueBalance } from "./types";

const nb = (n: number) => formatNombre(n);

/**
 * Balance âgée par tranche d'ancienneté (date de facture) : colonne « échu » (échéance passée) ; les impayés et les effets en portefeuille sont
 * compris dans les tranches et se lisent en « dont » (décision D15). Alerte quand le total d'un client dépasse son plafond chez la société.
 * La balance du jour se compare à une photo du lundi ; le regroupement par commercial additionne les clients de chacun.
 */
export function Balance({ entite, ouvrir }: { entite: string; ouvrir: OuvrirRelance }) {
  const [vue, setVue] = useState<VueBalance | null>(null);
  const [erreur, setErreur] = useState("");
  const [dates, setDates] = useState<string[]>([]);
  const [situation, setSituation] = useState("");
  const [comparer, setComparer] = useState("");
  const [commercial, setCommercial] = useState("");
  const [groupe, setGroupe] = useState<"client" | "commercial">("client");
  const [liste, setListe] = useState<{ id: string; nom: string }[]>([]);
  // Filtres par colonne de la balance par client (décidé le 2026-12-17), sur les lignes chargées ; la ligne Total reste celle de toute la balance.
  const colonnesFiltre = useMemo<ColonneFiltre<LigneBalance>[]>(() => [
    { cle: "balClient", libelle: "Client", type: "texte", valeur: (l) => [l.client, l.codeClient] },
    { cle: "balSociete", libelle: "Société", type: "choix", options: OPTIONS_SOCIETES, valeur: (l) => l.entite },
    { cle: "balBons", libelle: "Bons non facturés", type: "nombre", valeur: (l) => l.solde.blNonFactures },
    { cle: "balTotal", libelle: "Total", type: "nombre", valeur: (l) => l.solde.total },
    { cle: "balEchu", libelle: "Échu", type: "nombre", valeur: (l) => l.solde.echu },
    { cle: "balPlus60", libelle: "À plus de 60 jours", type: "nombre", valeur: (l) => l.solde.plus60 },
    { cle: "balImpayes", libelle: "dont impayés", type: "nombre", valeur: (l) => l.solde.dontImpayes },
    { cle: "balEffets", libelle: "dont effets", type: "nombre", valeur: (l) => l.solde.dontEffets },
    { cle: "balPlafond", libelle: "Plafond", type: "nombre", valeur: (l) => l.plafond },
    { cle: "balDepasse", libelle: "Plafond dépassé", type: "booleen", valeur: (l) => l.depassePlafond },
    { cle: "balRecouvre", libelle: "Recouvré 7 j", type: "nombre", valeur: (l) => l.recouvre7j },
  ], []);
  const barre = useFiltres(colonnesFiltre);
  const lignesVues = useMemo(() => filtrerLignes(vue?.lignes, barre), [vue, barre]);

  useEffect(() => { api<{ dates: string[] }>("/commercial/recouvrement/photos").then((r) => setDates(r.dates)).catch(() => setDates([])); }, []);
  useEffect(() => {
    let annule = false;
    const q = new URLSearchParams();
    if (entite) q.set("entite", entite);
    if (commercial === "sans") q.set("sansCommercial", "true"); else if (commercial) q.set("commercialId", commercial);
    if (situation) q.set("situation", situation);
    if (comparer) q.set("comparer", comparer);
    setVue(null);
    api<VueBalance>(`/commercial/recouvrement?${q}`).then((v) => {
      if (annule) return;
      setVue(v); setErreur("");
      if (!commercial) setListe(v.commerciaux);
    }).catch((e) => { if (!annule) setErreur(e instanceof ApiError ? e.message : "La balance n'a pas pu être chargée."); });
    return () => { annule = true; };
  }, [entite, commercial, situation, comparer]);

  if (erreur) return <Erreur message={erreur} />;
  if (!vue) return <AttenteFiche />;
  const ind = vue.indicateurs;
  const photo = vue.photo;
  const compare = vue.comparer !== null;
  const colonnes = vue.tranches;

  const cellulesSolde = (s: Solde, gras = false) => (
    <>
      {s.tranches.map((t, i) => <td key={i} className="px-3 py-2 text-right font-display" data-label={colonnes[i]?.libelle}>{sansZero(t, nb)}</td>)}
      <td className="px-3 py-2 text-right font-display text-secondaire" data-label="Bons non facturés">{sansZero(s.blNonFactures, nb)}</td>
      <td className={cn("px-3 py-2 text-right font-display font-bold", gras && "text-marine")} data-label="Total">{nb(s.total)}</td>
      <td className="px-3 py-2 text-right font-display" data-label="Échu">{sansZero(s.echu, nb)}</td>
      <td className="px-3 py-2 text-right font-display text-rouge-texte" data-label="Dont impayés">{sansZero(s.dontImpayes, nb)}</td>
      <td className="px-3 py-2 text-right font-display text-secondaire" data-label="Dont effets">{sansZero(s.dontEffets, nb)}</td>
    </>
  );
  const entete = (premier: string) => (
    <tr>
      <th className={TH}>{premier}</th>
      {colonnes.map((t) => <th key={t.code} className={`${TH} text-right`}>{t.libelle}</th>)}
      <th className={`${TH} text-right`}>Bons non facturés</th><th className={`${TH} text-right`}>Total</th><th className={`${TH} text-right`}>Échu</th>
      <th className={`${TH} text-right`}>dont impayés</th><th className={`${TH} text-right`}>dont effets</th>
    </tr>
  );

  return (
    <div className="flex flex-col gap-4">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4 xl:grid-cols-6">
        <Indicateur label="Encours total" valeur={formatDH(ind.total)} aide={photo ? `photo du ${formatDate(vue.arreteAu)}` : `au ${formatDate(vue.arreteAu)}`} />
        <Indicateur label="À plus de 60 jours" valeur={formatDH(ind.plus60)} />
        <Indicateur label="Échu" valeur={formatDH(ind.echu)} aide="échéance passée" alerte={ind.echu > 0} />
        <Indicateur label="dont impayés" valeur={formatDH(ind.dontImpayes)} aide={ind.nombreImpayes != null ? `${ind.nombreImpayes} retour${ind.nombreImpayes > 1 ? "s" : ""} non régularisé${ind.nombreImpayes > 1 ? "s" : ""}` : undefined} alerte={ind.dontImpayes > 0} />
        <Indicateur label="dont effets en portefeuille" valeur={formatDH(ind.dontEffets)} />
        {photo ? <Indicateur label="Plafonds dépassés" valeur={String(ind.plafondsDepasses)} alerte={ind.plafondsDepasses > 0} />
          : <Indicateur label="Recouvré, 7 jours" valeur={formatDH(ind.recouvre7j ?? 0)} aide={ind.effetsRecus7j ? `${formatDH(ind.effetsRecus7j)} d'effets reçus à part` : undefined} />}
      </div>
      {ind.plafondsDepasses > 0 && !photo && (
        <div role="status" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">
          {ind.plafondsDepasses} client{ind.plafondsDepasses > 1 ? "s dépassent" : " dépasse"} le plafond de crédit accordé par la société. C&apos;est une alerte : rien n&apos;est bloqué.
        </div>
      )}

      <div className="flex flex-wrap items-center gap-2 text-[13px]">
        <Select className="w-auto" aria-label="Situation" value={situation} onChange={(e) => { setSituation(e.target.value); if (e.target.value) setComparer(""); }}>
          <option value="">Balance du jour</option>
          {dates.map((d) => <option key={d} value={d}>Photo du {formatDate(d)}</option>)}
        </Select>
        {!photo && dates.length > 0 && (
          <Select className="w-auto" aria-label="Comparer à une photo" value={comparer} onChange={(e) => setComparer(e.target.value)}>
            <option value="">Sans comparaison</option>
            {dates.map((d) => <option key={d} value={d}>Comparer à la photo du {formatDate(d)}</option>)}
          </Select>
        )}
        {(liste.length > 0 || commercial) && (
          <Select className="w-auto" aria-label="Commercial" value={commercial} onChange={(e) => setCommercial(e.target.value)}>
            <option value="">Tous les commerciaux</option>
            <option value="sans">Sans commercial</option>
            {liste.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
          </Select>
        )}
        <div role="group" aria-label="Regroupement" className="ml-auto inline-flex overflow-hidden rounded-lg border border-bordure-forte">
          {([["client", "Par client"], ["commercial", "Par commercial"]] as const).map(([code, label]) => (
            <button key={code} type="button" aria-pressed={groupe === code} onClick={() => setGroupe(code)}
              className={cn("cursor-pointer px-3 py-2 text-[13px] font-semibold", groupe === code ? "bg-marine text-white" : "bg-white text-secondaire hover:text-texte")}>{label}</button>
          ))}
        </div>
      </div>
      {compare && ind.totalCompare != null && (
        <p className="text-[13px] text-secondaire">
          Photo du {formatDate(vue.comparer)} : {formatDH(ind.totalCompare)}. Écart depuis : <strong className={ind.total - ind.totalCompare > 0 ? "text-rouge-texte" : "text-vert-texte"}>
          {ind.total - ind.totalCompare > 0 ? "+" : ""}{formatDH(ind.total - ind.totalCompare)}</strong>.
        </p>
      )}

      {groupe === "client" && vue.lignes.length > 0 && <BarreFiltres filtres={barre} className="mb-0" />}
      {vue.lignes.length === 0 || (groupe === "client" && lignesVues.length === 0) ? (
        <p className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">{vue.lignes.length > 0 ? "Aucun client ne correspond aux filtres." : "Aucun encours client."}</p>
      ) : groupe === "commercial" ? (
        <div className="overflow-auto rounded-xl border border-bordure bg-white">
          <table className="tableau-cartes w-full min-w-[1000px] text-left text-[13px]">
            <thead className={THEAD}>{entete("Commercial")}</thead>
            <tbody>
              {vue.parCommercial.map((c) => (
                <tr key={c.commercialId ?? "sans"} className="border-b border-bordure last:border-0">
                  <td className="px-3 py-2 font-semibold">{c.nom}</td>
                  {cellulesSolde(c.solde)}
                </tr>
              ))}
            </tbody>
            <tfoot><tr className="border-t border-bordure-forte bg-fond font-semibold"><td className="px-3 py-2">Total</td>{cellulesSolde(vue.totaux, true)}</tr></tfoot>
          </table>
        </div>
      ) : (
        <div className="overflow-auto rounded-xl border border-bordure bg-white">
          <table className="tableau-cartes w-full min-w-[1300px] text-left text-[13px]">
            <thead className={THEAD}>
              <tr>
                <th className={TH}>Client</th><th className={TH}>Commercial</th>
                {colonnes.map((t) => <th key={t.code} className={`${TH} text-right`}>{t.libelle}</th>)}
                <th className={`${TH} text-right`}>Bons non facturés</th><th className={`${TH} text-right`}>Total</th><th className={`${TH} text-right`}>Échu</th>
                <th className={`${TH} text-right`}>dont impayés</th><th className={`${TH} text-right`}>dont effets</th><th className={`${TH} text-right`}>Plafond</th>
                {!photo && <th className={`${TH} text-right`}>Recouvré 7 j</th>}
                {compare && <th className={`${TH} text-right`}>Écart</th>}
              </tr>
            </thead>
            <tbody>
              {lignesVues.map((l) => (
                <tr key={`${l.partenaireId}|${l.entite}`} className={cn("border-b border-bordure last:border-0", l.depassePlafond && "bg-rouge-fond/40")}>
                  <td className="px-3 py-2">
                    <button type="button" onClick={() => ouvrir(l.partenaireId, l.entite)} className="cursor-pointer text-left font-semibold text-marine hover:underline">{l.client || "Client"}</button>
                    <div className="text-[12px] text-secondaire">{SOCIETES[l.entite] ?? l.entite}{l.codeClient ? ` · ${l.codeClient}` : ""}</div>
                  </td>
                  <td className="px-3 py-2" data-label="Commercial">{l.commercialNom ?? (l.commercialId ? "" : "Sans commercial")}</td>
                  {cellulesSolde(l.solde)}
                  <td className="px-3 py-2 text-right" data-label="Plafond">
                    {l.plafond ? <span className="font-display">{nb(l.plafond)}</span> : ""}
                    {l.depassePlafond && <Badge ton="rouge" className="ml-2">Dépassé</Badge>}
                  </td>
                  {!photo && <td className="px-3 py-2 text-right font-display" data-label="Recouvré 7 j">{sansZero(l.recouvre7j, nb)}</td>}
                  {compare && (
                    <td className={cn("px-3 py-2 text-right font-display", l.solde.total - (l.totalCompare ?? 0) > 0 ? "text-rouge-texte" : "text-vert-texte")} data-label="Écart">
                      {l.solde.total - (l.totalCompare ?? 0) !== 0 ? `${l.solde.total - (l.totalCompare ?? 0) > 0 ? "+" : ""}${nb(l.solde.total - (l.totalCompare ?? 0))}` : ""}
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
            <tfoot>
              <tr className="border-t border-bordure-forte bg-fond font-semibold">
                <td className="px-3 py-2">Total</td><td />
                {cellulesSolde(vue.totaux, true)}
                <td /> {!photo && <td className="px-3 py-2 text-right font-display" data-label="Recouvré 7 j">{nb(ind.recouvre7j ?? 0)}</td>}
                {compare && <td />}
              </tr>
            </tfoot>
          </table>
        </div>
      )}
      <p className="text-[12px] text-attenue">
        Les tranches se comptent depuis la date de facture ; « échu » = échéance passée. Les impayés et les effets sont compris dans les tranches. Total = tranches + bons non facturés.
        {photo && " Une photo ne porte ni recouvré ni impayés en cours."}
      </p>
    </div>
  );
}
