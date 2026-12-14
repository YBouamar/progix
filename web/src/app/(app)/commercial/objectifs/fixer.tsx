"use client";

import { useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { filtrerDecimal, lireNombre } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { AttenteLignes } from "@/components/ui/attente";
import { SOCIETES } from "../commun/libelles";
import type { VueObjectifs } from "./types";

/**
 * Fixer les objectifs d'une année : un objectif annuel HT par commercial et par société (décision D7). Un montant vide ou nul retire l'objectif.
 * La liste des commerciaux est celle que la lecture du serveur renvoie pour la société choisie.
 */
export function FixerObjectifs({ annee, entiteInitiale, limiteA, onClose, onEnregistre }: {
  annee: number; entiteInitiale: string; limiteA?: string | null; onClose: () => void; onEnregistre: () => void;
}) {
  const [entite, setEntite] = useState(limiteA ?? entiteInitiale);
  const [vue, setVue] = useState<VueObjectifs | null>(null);
  const [montants, setMontants] = useState<Record<string, string>>({});
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);

  useEffect(() => {
    let annule = false;
    setVue(null); setErreur("");
    api<VueObjectifs>(`/commercial/objectifs?annee=${annee}&entite=${entite}`).then((v) => {
      if (annule) return;
      setVue(v);
      setMontants(Object.fromEntries(v.commerciaux.map((c) => [c.commercialId, c.objectif ? String(c.objectif).replace(".", ",") : ""])));
    }).catch((e) => { if (!annule) setErreur(e instanceof ApiError ? e.message : "Les objectifs n'ont pas pu être chargés."); });
    return () => { annule = true; };
  }, [annee, entite]);

  const enregistrer = async () => {
    if (!vue) return;
    setEnvoi(true); setErreur("");
    try {
      await api("/commercial/objectifs", {
        method: "PUT",
        body: JSON.stringify({
          annee, entite,
          lignes: vue.commerciaux.map((c) => ({ commercialId: c.commercialId, montant: montants[c.commercialId]?.trim() ? lireNombre(montants[c.commercialId]) : null })),
        }),
      });
      onEnregistre();
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); }
    finally { setEnvoi(false); }
  };

  return (
    <Sheet open onOpenChange={(o) => { if (!o && !envoi) onClose(); }} title={`Fixer les objectifs ${annee}`}
      description="Objectif annuel de CA commercial HT, par commercial et par société. Laissez vide pour retirer un objectif."
      footer={<><Button variant="outline" onClick={onClose} disabled={envoi}>Annuler</Button><Button onClick={enregistrer} disabled={envoi || !vue}>{envoi ? "Enregistrement..." : "Enregistrer les objectifs"}</Button></>}>
      <Field label="Société" className="mb-4 max-w-xs">
        <Select value={entite} disabled={!!limiteA} onChange={(e) => setEntite(e.target.value)}>
          {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
        </Select>
      </Field>
      {erreur && <div role="alert" className="mb-3 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
      {!vue ? (erreur ? null : <AttenteLignes lignes={4} />) : vue.commerciaux.length === 0 ? (
        <p className="text-[13px] text-secondaire">Aucun commercial suivi pour cette société. Ajoutez des membres à l&apos;équipe dans les paramètres commerciaux.</p>
      ) : (
        <div className="grid gap-3 sm:grid-cols-2">
          {vue.commerciaux.map((c) => (
            <Field key={c.commercialId} label={`${c.nom} (DH HT)`}>
              <Input inputMode="decimal" value={montants[c.commercialId] ?? ""} placeholder="0"
                onChange={(e) => setMontants((m) => ({ ...m, [c.commercialId]: filtrerDecimal(e.target.value, true) }))} />
            </Field>
          ))}
        </div>
      )}
    </Sheet>
  );
}
