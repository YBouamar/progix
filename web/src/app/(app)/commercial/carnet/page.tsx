"use client";

import { useCallback, useEffect, useState } from "react";
import { AttenteFiche } from "@/components/ui/attente";
import { Select } from "@/components/ui/input";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { formatDate, formatDH } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { Erreur, Indicateur } from "./commun";
import { Grille } from "./grille";
import type { VueCarnet } from "./types";

/**
 * Carnet de commandes HT : affaires accrochées pas encore entièrement livrées, avec commandé, livré et reste lus sur les pièces liées (décision D16),
 * prévisions de livraison sur six mois, et visibilité (reste à livrer en mois de CA commercial HT des trois derniers mois complets).
 * Un technico-commercial ne voit que ses affaires ; un compte limité à une société ne voit que celle-ci.
 */
export default function CarnetPage() {
  const { user } = useAuth();
  const [vue, setVue] = useState<VueCarnet | null>(null);
  const [erreur, setErreur] = useState("");
  const [entite, setEntite] = useState("");
  const [commercial, setCommercial] = useState("");

  const charger = useCallback(async () => {
    const q = new URLSearchParams();
    const e = user?.entite ?? entite;
    if (e) q.set("entite", e);
    if (commercial) q.set("commercialId", commercial);
    try { setVue(await api<VueCarnet>(`/commercial/carnet?${q}`)); setErreur(""); }
    catch (x) { setErreur(x instanceof ApiError ? x.message : "Le carnet n'a pas pu être chargé."); }
  }, [user?.entite, entite, commercial]);
  useEffect(() => { charger(); }, [charger]);

  const v = vue;
  const visibilite = v?.visibilite;

  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">Carnet de commandes</h1>
          <p className="mt-1 max-w-3xl text-[13px] text-secondaire">
            Montants HT des affaires accrochées pas encore entièrement livrées. Commandé et livré se lisent sur les devis, commandes et bons de livraison liés ; seules les livraisons prévues se saisissent.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {v && v.commerciaux.length > 0 && (
            <Select className="w-auto" aria-label="Commercial" value={commercial} onChange={(e) => setCommercial(e.target.value)}>
              <option value="">Tous les commerciaux</option>
              {v.commerciaux.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
            </Select>
          )}
          {!user?.entite && (
            <Select className="w-auto" aria-label="Société" value={entite} onChange={(e) => setEntite(e.target.value)}>
              <option value="">Les deux sociétés</option>
              {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
            </Select>
          )}
        </div>
      </div>

      <div className="mt-5">
        <Erreur message={erreur} />
        {!v ? (erreur ? null : <AttenteFiche />) : (
          <div className="flex flex-col gap-4">
            <div className="grid grid-cols-2 gap-3 lg:grid-cols-5">
              <Indicateur label="Commandé HT" valeur={formatDH(v.totaux.commande)} aide={`${v.totaux.affaires} affaire${v.totaux.affaires > 1 ? "s" : ""}`} />
              <Indicateur label="Livré HT" valeur={formatDH(v.totaux.livre)} />
              <Indicateur label="Reste à livrer HT" valeur={formatDH(v.totaux.reste)} />
              <Indicateur label="Non planifié" valeur={formatDH(v.totaux.nonPlanifie)} alerte={v.totaux.nonPlanifie > 0} aide="reste sans prévision" />
              <Indicateur label="Visibilité" valeur={visibilite == null ? "Sans CA" : `${String(visibilite).replace(".", ",")} mois`}
                aide={`CA moyen ${formatDH(v.caTroisMois.moyenMensuel)} par mois (${formatDate(v.caTroisMois.du)} au ${formatDate(v.caTroisMois.au)})`} />
            </div>
            {v.totaux.estimeARelier.nombre > 0 && (
              <div role="status" className="rounded-lg bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
                {v.totaux.estimeARelier.nombre} affaire{v.totaux.estimeARelier.nombre > 1 ? "s" : ""} accrochée{v.totaux.estimeARelier.nombre > 1 ? "s" : ""} sans commande retenue ({formatDH(v.totaux.estimeARelier.montant)}) :
                le carnet y compte le CA estimé. Reliez le devis ou la commande à l&apos;affaire pour obtenir le montant réel.
              </div>
            )}
            <Grille vue={v} onEnregistre={charger} />
            <p className="text-[12px] text-attenue">Arrêté au {formatDate(v.arreteAu)}.</p>
          </div>
        )}
      </div>
    </div>
  );
}
