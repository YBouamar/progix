"use client";

import { useCallback, useEffect, useState } from "react";
import { Trash2, Upload } from "lucide-react";
import { Colonnes, COULEUR_UNIQUE } from "@/components/graphes";
import { AttenteFiche } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { api, ApiError } from "@/lib/api";
import { useAuth, peut } from "@/lib/auth";
import { formatDate, formatDH, formatNombre } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Carte, Erreur, Indicateur, TH, THEAD } from "./commun";
import { ImportHistorique } from "./import-historique";
import type { LigneHistorique, Periode, VueHistorique } from "./types";

/** CA historique importé (d'avant PROGIX) : liste par année, import en deux temps (aperçu puis confirmation) et retrait d'une ligne importée par erreur. */
export function Historique({ p }: { p: Periode }) {
  const { user } = useAuth();
  const ecriture = peut(user, "com_ca", 2);
  const [vue, setVue] = useState<VueHistorique | null>(null);
  const [erreur, setErreur] = useState("");
  const [import_, setImport] = useState(false);
  const [aRetirer, setARetirer] = useState<LigneHistorique | null>(null);
  const [envoi, setEnvoi] = useState(false);

  const charger = useCallback(async () => {
    try { setVue(await api<VueHistorique>(`/commercial/chiffre-affaires/historique${p.entite ? `?entite=${p.entite}` : ""}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Le CA historique n'a pas pu être chargé."); }
  }, [p.entite]);
  useEffect(() => { setVue(null); charger(); }, [charger]);

  const retirer = async () => {
    if (!aRetirer) return;
    setEnvoi(true);
    try { await api(`/commercial/chiffre-affaires/historique/${aRetirer.id}`, { method: "DELETE" }); setARetirer(null); await charger(); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Retrait impossible."); setARetirer(null); }
    finally { setEnvoi(false); }
  };

  if (!vue) return erreur ? <Erreur message={erreur} /> : <AttenteFiche />;
  const annees = [...vue.annees].sort((a, b) => a.annee - b.annee);
  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <p className="max-w-3xl text-[13px] text-secondaire">
          CA commercial HT d&apos;avant PROGIX, importé une fois par client et par année. Il s&apos;ajoute au CA facturé dans PROGIX dans le CA par client sur cinq ans.
        </p>
        {ecriture && <Button onClick={() => setImport(true)}><Upload className="h-4 w-4" aria-hidden />Importer un fichier</Button>}
      </div>
      <Erreur message={erreur} />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <Indicateur label="CA historique importé" valeur={formatDH(vue.total)} />
        <Indicateur label="Lignes importées" valeur={String(vue.lignes.length)} />
      </div>

      {annees.length > 0 && (
        <Carte titre="CA historique par année" aide="Somme des montants importés ; le nombre de clients est dans l'infobulle du tableau.">
          <Colonnes categories={annees.map((a) => String(a.annee))} format={(n) => `${formatNombre(n)} DH`} tableau
            series={[{ id: "h", label: "CA historique", couleur: COULEUR_UNIQUE, valeurs: annees.map((a) => a.montant) }]}
            detailCategorie={(i) => `${annees[i].annee} · ${annees[i].clients} client(s)`} />
        </Carte>
      )}

      <div className="overflow-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full min-w-[720px] text-left text-[13px]">
          <thead className={THEAD}>
            <tr><th className={TH}>Client</th><th className={TH}>Société</th><th className={TH}>Année</th><th className={`${TH} text-right`}>CA HT</th><th className={TH}>Importé</th>{ecriture && <th className={TH}><span className="sr-only">Actions</span></th>}</tr>
          </thead>
          <tbody>
            {vue.lignes.map((l) => (
              <tr key={l.id} className="border-b border-bordure last:border-0">
                <td className="px-3 py-2 font-semibold">{l.nom || "?"}</td>
                <td className="px-3 py-2 text-secondaire">{SOCIETES[l.entite] ?? l.entite}</td>
                <td className="px-3 py-2 font-display">{l.annee}</td>
                <td className="px-3 py-2 text-right font-display">{formatNombre(l.montant)}</td>
                <td className="px-3 py-2 text-secondaire">{formatDate(l.importeLe)}{l.importePar ? `, ${l.importePar}` : ""}</td>
                {ecriture && (
                  <td className="px-3 py-2 text-right">
                    <button type="button" aria-label={`Retirer ${l.nom} ${l.annee}`} className="cursor-pointer rounded-lg p-2 text-secondaire hover:bg-rouge-fond hover:text-rouge-texte" onClick={() => setARetirer(l)}>
                      <Trash2 size={15} aria-hidden />
                    </button>
                  </td>
                )}
              </tr>
            ))}
            {vue.lignes.length === 0 && <tr><td colSpan={6} className="px-3 py-6 text-center text-secondaire">Aucun CA historique importé.</td></tr>}
          </tbody>
        </table>
      </div>

      {import_ && <ImportHistorique entiteInitiale={p.entite || user?.entite || "APT"} limiteA={user?.entite} onClose={() => setImport(false)} onImporte={charger} />}
      <Modal open={!!aRetirer} onOpenChange={(o) => { if (!o && !envoi) setARetirer(null); }} title="Retirer cette ligne ?"
        description={aRetirer ? `${aRetirer.nom}, ${aRetirer.annee}, ${formatDH(aRetirer.montant)} : le CA par client de cette année ne comptera plus ce montant.` : ""}
        footer={<><Button variant="outline" onClick={() => setARetirer(null)} disabled={envoi}>Annuler</Button><Button variant="danger" onClick={retirer} disabled={envoi}>{envoi ? "Retrait..." : "Retirer"}</Button></>}>
        <p className="text-[13px] text-secondaire">À utiliser pour une ligne importée par erreur. Elle pourra être importée de nouveau.</p>
      </Modal>
    </div>
  );
}
