"use client";

import { useCallback, useEffect, useState } from "react";
import { Target } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { cn, formatDate, formatDH } from "@/lib/utils";
import { AttenteFiche } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { SOCIETES } from "../commun/libelles";
import { DetailCommercialVue } from "./detail";
import { FixerObjectifs } from "./fixer";
import type { VueObjectifs } from "./types";

const pct = (n: number) => `${n.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} %`;

function Indicateur({ label, valeur, aide, alerte }: { label: string; valeur: string; aide?: string; alerte?: boolean }) {
  return (
    <div className="rounded-xl border border-bordure bg-white px-4 py-3">
      <div className="text-[12px] text-secondaire">{label}</div>
      <div className={cn("font-display text-xl font-bold", alerte && "text-rouge-texte")}>{valeur}</div>
      {aide && <div className="text-[11px] text-attenue">{aide}</div>}
    </div>
  );
}

/**
 * Objectifs et statistiques par commercial (directeur commercial, manager) ou « Mes objectifs » (technico-commercial, qui ne voit que ses chiffres).
 * Réalisé = CA commercial HT attribué (décisions D1 et D2) ; tous les chiffres viennent de l'API.
 */
export default function ObjectifsPage() {
  const { user } = useAuth();
  const mien = !!user?.seulementAffectations;
  const anneeCourante = new Date().getFullYear();
  const [annee, setAnnee] = useState(anneeCourante);
  const [entite, setEntite] = useState("");
  const [commercialId, setCommercialId] = useState("");
  const [vue, setVue] = useState<VueObjectifs | null>(null);
  const [erreur, setErreur] = useState("");
  const [fixer, setFixer] = useState(false);

  const charger = useCallback(async () => {
    const p = new URLSearchParams({ annee: String(annee) });
    if (entite) p.set("entite", entite);
    if (commercialId && !mien) p.set("commercialId", commercialId);
    try { setVue(await api<VueObjectifs>(`/commercial/objectifs?${p}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Les objectifs n'ont pas pu être chargés."); }
  }, [annee, entite, commercialId, mien]);
  useEffect(() => { charger(); }, [charger]);

  const annees = Array.from({ length: 5 }, (_, i) => anneeCourante + 1 - i);
  const choisi = vue?.detail ? vue.commerciaux.find((c) => c.commercialId === vue.detail!.commercialId) : undefined;
  const e = vue?.equipe;

  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">{mien ? "Mes objectifs" : "Objectifs et statistiques"}</h1>
          <p className="mt-1 text-[13px] text-secondaire">
            Objectif annuel, réalisé en CA commercial HT et conversion des affaires{vue ? `, année ${vue.annee}, arrêté au ${formatDate(vue.arreteAu)}` : ""}.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Select className="w-auto" aria-label="Année" value={annee} onChange={(ev) => { setAnnee(Number(ev.target.value)); setVue(null); }}>
            {annees.map((a) => <option key={a} value={a}>{a}</option>)}
          </Select>
          {!user?.entite && (
            <Select className="w-auto" aria-label="Société" value={entite} onChange={(ev) => { setEntite(ev.target.value); setCommercialId(""); setVue(null); }}>
              <option value="">Les deux sociétés</option>
              {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
            </Select>
          )}
          {vue?.peutModifier && <Button onClick={() => setFixer(true)}><Target className="h-4 w-4" aria-hidden />Fixer les objectifs</Button>}
        </div>
      </div>

      {erreur && <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
      {!vue ? (erreur ? null : <div className="mt-5"><AttenteFiche /></div>) : (
        <>
          {!mien && e && (
            <div className="mt-5 grid grid-cols-2 gap-3 lg:grid-cols-5">
              <Indicateur label="Équipe : objectif annuel" valeur={formatDH(e.objectif)} />
              <Indicateur label="Équipe : attendu à date" valeur={formatDH(e.attendu)} />
              <Indicateur label="Équipe : réalisé" valeur={formatDH(e.realise)} aide={`${pct(e.realisation)} de l'attendu`} alerte={e.ecart < 0} />
              <Indicateur label="Équipe : conversion" valeur={pct(e.conversion)} aide={`${e.gagnees} accrochée(s) sur ${e.cloturees} clôturée(s)`} />
              <Indicateur label="CA commercial HT de l'année" valeur={formatDH(vue.total)}
                aide={vue.horsEquipe > 0 ? `dont ${formatDH(vue.horsEquipe)} hors équipe, ${formatDH(vue.nonAffecte)} non affecté` : undefined} />
            </div>
          )}

          {vue.commerciaux.length === 0 ? (
            <p className="mt-5 rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">
              {mien ? "Aucun objectif ni chiffre à afficher pour cette année." : "Aucun commercial suivi. Ajoutez des membres à l'équipe dans les paramètres commerciaux."}
            </p>
          ) : (
            <div className={cn("mt-5 grid gap-4", !mien && "lg:grid-cols-[320px_minmax(0,1fr)]")}>
              {!mien && (
                <section className="h-fit rounded-xl border border-bordure bg-white p-3" aria-label="Commerciaux">
                  <h2 className="px-1.5 pb-2 font-display text-[15px] font-bold">Commerciaux</h2>
                  <ul className="flex flex-col gap-1.5">
                    {vue.commerciaux.map((c) => {
                      const actif = c.commercialId === vue.detail?.commercialId;
                      return (
                        <li key={c.commercialId}>
                          <button type="button" aria-pressed={actif} onClick={() => setCommercialId(c.commercialId)}
                            className={cn("grid w-full cursor-pointer grid-cols-[36px_1fr_auto] items-center gap-2.5 rounded-lg border p-2.5 text-left",
                              actif ? "border-marine bg-marine/5" : "border-bordure hover:bg-fond")}>
                            <span className="flex size-9 items-center justify-center rounded-full bg-marine/10 text-[12px] font-bold text-marine">{c.initiales ?? c.nom.slice(0, 2).toUpperCase()}</span>
                            <span className="min-w-0">
                              <span className="block truncate text-[14px] font-semibold">{c.nom}</span>
                              <span className="block text-[12px] text-secondaire">Réalisation {pct(c.realisation)}</span>
                            </span>
                            <span className="text-right">
                              <span className="block font-display text-[16px] font-bold">{pct(c.conversion)}</span>
                              <span className="block text-[11px] text-secondaire">conversion</span>
                            </span>
                          </button>
                        </li>
                      );
                    })}
                  </ul>
                </section>
              )}
              {vue.detail && choisi && <DetailCommercialVue stat={choisi} detail={vue.detail} annee={vue.annee} mienne={mien} />}
            </div>
          )}

          <p className="mt-4 text-[12px] leading-relaxed text-secondaire">
            Réalisé : CA commercial HT (factures moins avoirs, cessions exclues) attribué au commercial de l&apos;affaire, du projet ou du portefeuille du client.
            Attendu à date : objectif annuel proratisé au jour. Taux de conversion : affaires accrochées et concrétisées divisées par les affaires clôturées dans l&apos;année.
          </p>
        </>
      )}

      {fixer && vue && (
        <FixerObjectifs annee={annee} entiteInitiale={entite || user?.entite || "APT"} limiteA={user?.entite}
          onClose={() => setFixer(false)} onEnregistre={() => { setFixer(false); charger(); }} />
      )}
    </div>
  );
}
