"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, optionsDepuis, OPTIONS_SOCIETES, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import Link from "next/link";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Sheet } from "@/components/ui/sheet";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatDateHeure, formatDH, formatNombre } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Erreur, Indicateur, TH, THEAD } from "./commun";
import { libelleMode, type Impaye, type VueImpayes, type VueSuivi } from "./types";

/**
 * Retours impayés des deux sources. La régularisation se constate sur les factures soldées (décision D15) : elle ne se marque pas à la main.
 * Le commentaire de suivi est libre et reste possible après régularisation.
 */
export function Impayes({ entite }: { entite: string }) {
  const [vue, setVue] = useState<VueImpayes | null>(null);
  const [erreur, setErreur] = useState("");
  const [regularises, setRegularises] = useState(false);
  const [suivi, setSuivi] = useState<Impaye | null>(null);
  // Filtres par colonne (décidé le 2026-12-17), sur la liste chargée ; clés « imp... » propres à cet onglet.
  const colonnes = useMemo<ColonneFiltre<Impaye>[]>(() => [
    { cle: "impClient", libelle: "Client", type: "texte", valeur: (r) => r.client },
    { cle: "impSociete", libelle: "Société", type: "choix", options: OPTIONS_SOCIETES, valeur: (r) => r.entite },
    { cle: "impMode", libelle: "Mode de règlement", type: "choix", options: optionsDepuis(vue?.items, (r) => r.mode, (r) => libelleMode(r.mode)), valeur: (r) => r.mode },
    { cle: "impReference", libelle: "Référence", type: "texte", valeur: (r) => r.reference },
    { cle: "impDateReglement", libelle: "Règlement du", type: "date", valeur: (r) => r.dateReglement },
    { cle: "impRetourneLe", libelle: "Retourné le", type: "date", valeur: (r) => r.retourneLe },
    { cle: "impMotif", libelle: "Motif", type: "texte", valeur: (r) => r.motif },
    { cle: "impMontant", libelle: "Montant", type: "nombre", valeur: (r) => r.montant },
    { cle: "impRegularise", libelle: "Régularisé", type: "booleen", valeur: (r) => r.regularise },
    { cle: "impSuivi", libelle: "Dernier suivi", type: "texte", valeur: (r) => r.dernierSuivi ? [r.dernierSuivi.commentaire, r.dernierSuivi.par] : null },
  ], [vue]);
  const barre = useFiltres(colonnes);
  const lignes = useMemo(() => filtrerLignes(vue?.items, barre), [vue, barre]);

  const charger = useCallback(async () => {
    const q = new URLSearchParams();
    if (entite) q.set("entite", entite);
    if (regularises) q.set("regularises", "true");
    try { setVue(await api<VueImpayes>(`/commercial/recouvrement/impayes?${q}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Les impayés n'ont pas pu être chargés."); }
  }, [entite, regularises]);
  useEffect(() => { setVue(null); charger(); }, [charger]);

  if (erreur) return <Erreur message={erreur} />;
  if (!vue) return <AttenteFiche />;
  const ouverts = vue.items.filter((i) => !i.regularise);

  return (
    <div className="flex flex-col gap-4">
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <Indicateur label="Impayés en cours" valeur={formatDH(vue.total)} alerte={vue.total > 0} />
        <Indicateur label="Retours non régularisés" valeur={String(ouverts.length)} />
      </div>
      <label className="flex w-fit cursor-pointer items-center gap-2 text-[13px]">
        <input type="checkbox" checked={regularises} onChange={(e) => setRegularises(e.target.checked)} />
        Afficher aussi les retours régularisés
      </label>
      <BarreFiltres filtres={barre} className="mb-0" />

      {lignes.length === 0 ? (
        <p className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">{vue.items.length > 0 ? "Aucun impayé ne correspond aux filtres." : "Aucun impayé."}</p>
      ) : (
        <div className="overflow-auto rounded-xl border border-bordure bg-white">
          <table className="tableau-cartes w-full min-w-[980px] text-left text-[13px]">
            <thead className={THEAD}>
              <tr>
                <th className={TH}>Client</th><th className={TH}>Règlement</th><th className={TH}>Retourné le</th><th className={TH}>Motif</th>
                <th className={`${TH} text-right`}>Montant</th><th className={TH}>État</th><th className={TH}>Dernier suivi</th><th className={TH} />
              </tr>
            </thead>
            <tbody>
              {lignes.map((r) => (
                <tr key={`${r.source}|${r.id}`} className="border-b border-bordure align-top last:border-0">
                  <td className="px-3 py-2">
                    {r.ficheId ? <Link href={`/commercial/fiches/${r.ficheId}`} className="font-semibold text-marine hover:underline">{r.client}</Link> : <span className="font-semibold">{r.client}</span>}
                    <div className="text-[12px] text-secondaire">{SOCIETES[r.entite] ?? r.entite}</div>
                  </td>
                  <td className="px-3 py-2" data-label="Règlement">{libelleMode(r.mode)}{r.reference ? ` ${r.reference}` : ""}<div className="text-[12px] text-secondaire">du {formatDate(r.dateReglement)}</div></td>
                  <td className="px-3 py-2" data-label="Retourné le">{formatDate(r.retourneLe)}<div className="text-[12px] text-secondaire">il y a {r.joursDepuisRetour} j</div></td>
                  <td className="px-3 py-2" data-label="Motif">{r.motif ?? ""}</td>
                  <td className="px-3 py-2 text-right font-display font-semibold" data-label="Montant">{formatNombre(r.montant)}</td>
                  <td className="px-3 py-2" data-label="État"><Badge ton={r.regularise ? "vert" : "rouge"}>{r.regularise ? "Régularisé" : "Non régularisé"}</Badge></td>
                  <td className="max-w-[260px] px-3 py-2" data-label="Dernier suivi">
                    {r.dernierSuivi ? (<><div className="line-clamp-2">{r.dernierSuivi.commentaire}</div><div className="text-[12px] text-secondaire">{r.dernierSuivi.par}, {formatDate(r.dernierSuivi.le)} ({r.suivis})</div></>) : ""}
                  </td>
                  <td className="px-3 py-2 text-right" data-label=""><Button variant="outline" size="sm" onClick={() => setSuivi(r)}>{r.suivis > 0 ? "Suivi" : vue.peutCommenter ? "Commenter" : "Voir"}</Button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {suivi && <SuiviImpaye impaye={suivi} onFerme={() => setSuivi(null)} onChange={charger} />}
    </div>
  );
}

/** Commentaires de suivi d'un retour impayé, du plus récent au plus ancien, avec la saisie d'un nouveau commentaire. */
export function SuiviImpaye({ impaye, onFerme, onChange }: { impaye: Pick<Impaye, "source" | "id" | "client" | "montant">; onFerme: () => void; onChange?: () => void }) {
  const [vue, setVue] = useState<VueSuivi | null>(null);
  const [erreur, setErreur] = useState("");
  const [texte, setTexte] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const chemin = `/commercial/impayes/${impaye.source}/${impaye.id}/suivi`;

  const charger = useCallback(async () => {
    try { setVue(await api<VueSuivi>(chemin)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Le suivi n'a pas pu être chargé."); }
  }, [chemin]);
  useEffect(() => { charger(); }, [charger]);

  const ajouter = async () => {
    setEnvoi(true); setErreur("");
    try {
      await api(chemin, { method: "POST", body: JSON.stringify({ commentaire: texte }) });
      setTexte(""); await charger(); onChange?.();
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Le commentaire n'a pas pu être enregistré."); }
    finally { setEnvoi(false); }
  };

  return (
    <Sheet open onOpenChange={(o) => !o && onFerme()} title={`Suivi de l'impayé de ${impaye.client}`} description={formatDH(impaye.montant)}
      footer={vue?.peutCommenter ? <Button onClick={ajouter} disabled={envoi || !texte.trim()}>{envoi ? "Enregistrement..." : "Ajouter le commentaire"}</Button> : undefined}>
      <Erreur message={erreur} />
      {!vue ? (erreur ? null : <AttenteFiche />) : (
        <div className="flex flex-col gap-4">
          <div className="rounded-lg bg-fond px-4 py-3 text-[13px]">
            <div className="flex flex-wrap items-center gap-2"><Badge ton={vue.retour.regularise ? "vert" : "rouge"}>{vue.retour.regularise ? "Régularisé" : "Non régularisé"}</Badge>
              <span>{libelleMode(vue.retour.mode)}{vue.retour.reference ? ` ${vue.retour.reference}` : ""}, retourné le {formatDate(vue.retour.retourneLe)}</span></div>
            {vue.retour.motif && <div className="mt-1 text-secondaire">Motif : {vue.retour.motif}</div>}
            <div className="mt-1 text-[12px] text-attenue">La régularisation se constate sur les factures soldées ; elle ne se marque pas à la main.</div>
          </div>
          {vue.peutCommenter && (
            <label className="block">
              <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Nouveau commentaire</span>
              <textarea value={texte} onChange={(e) => setTexte(e.target.value)} maxLength={2000} rows={3} placeholder="Relance faite, promesse de paiement, contact joint..."
                className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm placeholder:text-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
            </label>
          )}
          {vue.suivis.length === 0 ? <p className="text-[13px] text-secondaire">Aucun commentaire de suivi.</p> : (
            <ul className="flex flex-col gap-3">
              {vue.suivis.map((s) => (
                <li key={s.id} className="rounded-lg border border-bordure px-4 py-3 text-[13px]">
                  <div className="whitespace-pre-wrap">{s.commentaire}</div>
                  <div className="mt-1 text-[12px] text-secondaire">{s.par}, {formatDateHeure(s.le)}</div>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </Sheet>
  );
}
