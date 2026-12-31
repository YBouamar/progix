"use client";

import { useEffect, useRef, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate, formatSurface } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { SignatureDoc } from "@/components/signature-doc";
import { NomDalle } from "@/components/dalle";

export type Bon = {
  id: string; numero: string; ancienNumero: string | null; dateLivraison: string; projetId: string; projetCode: string; projet: string; entite: string; client: string;
  surface: number; /** Projet Poutre : chaque dalle se livre à la quantité 1, sans surface. */ parPoutres?: boolean; emisPar: string; emisLe: string; signePar: string | null; signeLe: string | null; facture: string | null; dalles: { dalleId: string; reference: string; emplacement: string; surface: number }[];
};
/** « surfaceExecution » : surface des commandes usine non annulées (celle de la dalle à défaut), portée par le bon (2026-12-17). */
export type DalleLivrable = { id: string; reference: string; emplacement: string; surface: number; surfaceExecution: number; livrable: boolean; etat: string; parPoutres?: boolean };
export type PreparationBon = { projetId: string; code: string; libelle: string; entite: string; client: string; refus: string | null; dalles: DalleLivrable[] };
type ProjetOption = { id: string; code: string; libelle: string; client: string };

const ENTITES: Record<string, string> = { APT: "Africa PT / MK4", BBR: "BECOMAR" };

function Apercu({ entite, numero, date, client, projet, dalles, parPoutres }: {
  parPoutres?: boolean;
  entite: string; numero: string; date: string; client: string; projet: string; dalles: { reference: string; emplacement: string; surface: number }[];
}) {
  return (
    <div className="rounded-lg border border-bordure p-5">
      <div className="flex items-start justify-between gap-4">
        <div className="font-display text-lg font-bold text-marine">{ENTITES[entite] ?? entite}</div>
        <div className="text-right">
          <div className="font-display font-bold">Bon de livraison</div>
          <div className="font-display text-[13px] text-secondaire">{numero} · {formatDate(date)}</div>
        </div>
      </div>
      <dl className="mt-4 space-y-1 text-[13px]">
        <div><dt className="inline text-secondaire">Client : </dt><dd className="inline font-semibold">{client}</dd></div>
        <div><dt className="inline text-secondaire">Projet : </dt><dd className="inline font-semibold">{projet}</dd></div>
      </dl>
      <table className="tableau-cartes mt-4 w-full text-left text-[13px]">
        <thead className="border-b border-bordure-forte text-[11px] text-secondaire">
          <tr><th className="py-1.5 font-semibold">Dalle</th><th className="py-1.5 text-right font-semibold">{parPoutres ? "Qté" : "Surface"}</th></tr>
        </thead>
        <tbody>
          {dalles.map((d) => (
            <tr key={d.reference} className="border-b border-bordure">
              <td className="py-1.5"><NomDalle enLigne reference={d.reference} emplacement={d.emplacement} /></td>
              <td className="py-1.5 text-right font-display">{parPoutres ? 1 : formatSurface(d.surface)}</td>
            </tr>
          ))}
          <tr><td className="py-1.5 font-bold">{parPoutres ? "Nombre de dalles livrées" : "Total"}</td><td className="py-1.5 text-right font-display font-bold">{parPoutres ? dalles.length : formatSurface(dalles.reduce((s, d) => s + d.surface, 0))}</td></tr>
        </tbody>
      </table>
      {dalles.length === 0 && <div className="mt-3 text-[13px] text-attenue">Sélectionnez au moins une dalle.</div>}
    </div>
  );
}

/** Bon de livraison émis : aperçu, signature et impression. */
export function FicheBon({ bon, onClose, onChange }: { bon: Bon; onClose: () => void; onChange: (b: Bon) => void }) {
  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title={bon.numero} description={`Émis le ${formatDate(bon.emisLe)} par ${bon.emisPar}${bon.ancienNumero ? ` · ancien numéro ${bon.ancienNumero}` : ""}`}>
      <Apercu entite={bon.entite} numero={bon.numero} date={bon.dateLivraison} client={bon.client} projet={`${bon.projetCode} · ${bon.projet}`} dalles={bon.dalles} parPoutres={bon.parPoutres} />
      <SignatureDoc<{ signePar: string; signeLe: string }> signePar={bon.signePar} signeLe={bon.signeLe} quoi="le bon de livraison" url={`/livraisons/${bon.id}`}
        onSigne={(r) => onChange({ ...bon, signePar: r.signePar, signeLe: r.signeLe })} />
    </Sheet>
  );
}

/**
 * Nouveau bon de livraison. Depuis la fiche d'un projet, `projetId` est donné : le projet ne se change pas,
 * et `dalles` coche d'avance les dalles d'où l'on part, si elles sont livrables.
 */
export function CreationBon({ projetId, dalles: initiales, onClose, onEmis }: { projetId?: string; dalles?: string[]; onClose: () => void; onEmis: (b: Bon) => void }) {
  const [recherche, setRecherche] = useState("");
  const [options, setOptions] = useState<ProjetOption[]>([]);
  const [prep, setPrep] = useState<PreparationBon | null>(null);
  const [date, setDate] = useState(new Date().toLocaleDateString("fr-CA"));
  const [choix, setChoix] = useState<string[]>([]);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);

  // Projet déjà choisi (fiche du projet) : ses dalles se chargent aussitôt.
  const depart = useRef(initiales ?? []);
  useEffect(() => {
    if (!projetId) return;
    api<PreparationBon>(`/livraisons/dalles?projetId=${projetId}`)
      .then((r) => { setPrep(r); setChoix(r.refus ? [] : r.dalles.filter((d) => d.livrable && depart.current.includes(d.id)).map((d) => d.id)); })
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [projetId]);

  useEffect(() => {
    if (prep || projetId) return;
    const t = setTimeout(() => {
      api<{ items: ProjetOption[] }>(`/projets?pageSize=8${recherche.trim() ? `&q=${encodeURIComponent(recherche.trim())}` : ""}`)
        .then((r) => setOptions(r.items)).catch(() => setOptions([]));
    }, 200);
    return () => clearTimeout(t);
  }, [recherche, prep, projetId]);

  const choisir = (p: ProjetOption) => {
    api<PreparationBon>(`/livraisons/dalles?projetId=${p.id}`).then((r) => { setPrep(r); setChoix([]); setErreur(""); }).catch(() => setErreur("Chargement impossible."));
  };

  async function emettre() {
    if (!prep) return;
    setEnvoi(true); setErreur("");
    try {
      onEmis(await api<Bon>("/livraisons", { method: "POST", body: JSON.stringify({ projetId: prep.projetId, dateLivraison: date, dalleIds: choix }) }));
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Émission impossible."); setEnvoi(false);
    }
  }

  // Le bon porte la surface d'exécution de chaque dalle.
  const selection = prep?.dalles.filter((d) => choix.includes(d.id)).map((d) => ({ ...d, surface: d.surfaceExecution })) ?? [];

  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title="Nouveau bon de livraison" description={projetId ? "1. Dalles · 2. Aperçu avant émission" : "1. Projet · 2. Dalles · 3. Aperçu avant émission"}
      footer={
        <>
          <Button variant="outline" onClick={onClose}>Annuler</Button>
          <Button disabled={envoi || selection.length === 0 || !date} onClick={emettre}>Émettre le bon de livraison</Button>
        </>
      }>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {!prep ? (projetId ? (!erreur && <AttenteLignes />) : (
        <Field label="Projet">
          <Input autoFocus placeholder="Rechercher par code, libellé ou client" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
          <ul className="mt-2 divide-y divide-bordure rounded-lg border border-bordure">
            {options.map((p) => (
              <li key={p.id}>
                <button type="button" onClick={() => choisir(p)} className="flex w-full cursor-pointer items-center gap-3 px-3 py-2 text-left hover:bg-fond">
                  <span className="font-display font-bold text-marine">{p.code}</span><span className="flex-1 truncate">{p.libelle}</span><span className="text-[12px] text-secondaire">{p.client}</span>
                </button>
              </li>
            ))}
            {options.length === 0 && <li className="px-3 py-2 text-[13px] text-attenue">Aucun projet.</li>}
          </ul>
        </Field>
      )) : (
        <div className="space-y-5">
          <div className="flex items-center justify-between gap-3 rounded-lg bg-fond px-4 py-3">
            <div><span className="font-display font-bold text-marine">{prep.code}</span> · {prep.libelle}<div className="text-[13px] text-secondaire">{prep.client}</div></div>
            {!projetId && <Button variant="ghost" size="sm" onClick={() => setPrep(null)}>Changer</Button>}
          </div>
          {prep.refus && <div role="alert" className="rounded-lg bg-orange-fond px-4 py-3 text-orange-texte">{prep.refus}</div>}
          <Field label="Date de livraison" className="max-w-[200px]"><Input type="date" value={date} onChange={(e) => setDate(e.target.value)} /></Field>
          <div>
            <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Dalles</div>
            <ul className="divide-y divide-bordure rounded-lg border border-bordure">
              {prep.dalles.map((d) => {
                const coche = choix.includes(d.id), possible = d.livrable && !prep.refus;
                return (
                  <li key={d.id}>
                    <label className={cn("flex items-center gap-x-3 px-3 py-2.5 max-md:flex-wrap", possible ? "cursor-pointer" : "bg-fond text-secondaire", coche && "bg-marine/5")}>
                      <input type="checkbox" className="h-4 w-4 accent-marine" disabled={!possible} checked={coche}
                        onChange={(e) => setChoix(e.target.checked ? [...choix, d.id] : choix.filter((x) => x !== d.id))} />
                      <NomDalle className="flex-1" attenue={!possible} reference={d.reference} emplacement={d.emplacement} />
                      <span className="text-right font-display text-[13px]">
                        {d.parPoutres ? "Qté 1" : formatSurface(d.surfaceExecution)}
                        {!d.parPoutres && d.surfaceExecution !== d.surface && <span className="block text-[11px] font-normal text-orange-texte">dalle {formatSurface(d.surface)}</span>}
                      </span>
                      <span className={cn("text-[12px] max-md:w-full max-md:pl-7 md:w-44 md:text-right", d.livrable ? "font-semibold text-vert-texte" : "text-secondaire")}>{d.etat}</span>
                    </label>
                  </li>
                );
              })}
              {prep.dalles.length === 0 && <li className="px-3 py-2 text-[13px] text-attenue">Ce projet n&apos;a aucune dalle.</li>}
            </ul>
            <p className="mt-1.5 text-[12px] text-attenue">
              Une dalle devient livrable dès que sa commande usine est préparée (étape 4). Une dalle déjà livrée ne peut pas figurer sur un second bon de livraison.
              {" "}{prep.dalles.some((d) => d.parPoutres) ? "Projet Poutre : chaque dalle est livrée et facturée à la quantité 1." : "Le bon porte la surface d\u2019exécution (commandes usine non annulées, celle de la dalle à défaut) ; elle est facturée par défaut."}
            </p>
          </div>
          <div>
            <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Aperçu avant émission</div>
            <Apercu entite={prep.entite} numero="Numéro attribué à l'émission" date={date} client={prep.client} projet={`${prep.code} · ${prep.libelle}`} dalles={selection} parPoutres={prep.dalles.some((d) => d.parPoutres)} />
            <p className="mt-1.5 text-[12px] text-attenue">Une fois émis, le bon de livraison ne peut plus être modifié ni supprimé.</p>
          </div>
        </div>
      )}
    </Sheet>
  );
}
