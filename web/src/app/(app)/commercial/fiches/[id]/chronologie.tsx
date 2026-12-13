"use client";

import { useState } from "react";
import { api } from "@/lib/api";
import { cn, formatDateHeure } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { TYPES_ACTIVITE } from "../../commun/libelles";
import { BandeauMessage, Carte, texteErreur, useEnvoi } from "../../parametres/utilitaires";
import type { DetailFiche } from "./identite";

/** Types de comptes rendus qui se saisissent (le changement de statut est écrit par l'application). */
const TYPES_SAISIS = ["appel", "visite_chantier", "rendez_vous", "email", "devis", "relance", "note"] as const;

/** Un instant « datetime-local » de maintenant, sans les secondes. */
const maintenant = () => { const d = new Date(); d.setMinutes(d.getMinutes() - d.getTimezoneOffset()); return d.toISOString().slice(0, 16); };

/** Chronologie de la fiche : comptes rendus (appel, visite, rendez-vous...) et traces de l'application, du plus récent au plus ancien. */
export function Chronologie({ vue, recharger }: { vue: DetailFiche; recharger: () => Promise<void> }) {
  const { envoi, message, agir } = useEnvoi(recharger);
  const [type, setType] = useState<string>("appel");
  const [contenu, setContenu] = useState("");
  const [date, setDate] = useState(maintenant);
  const [erreur, setErreur] = useState("");

  const ajouter = async (e: React.FormEvent) => {
    e.preventDefault();
    setErreur("");
    const ok = await agir(async () => {
      try {
        await api(`/commercial/fiches/${vue.fiche.id}/activites`, { method: "POST", body: JSON.stringify({ type, contenu, date: new Date(date).toISOString() }) });
      } catch (err) { setErreur(texteErreur(err)); throw err; }
    }, "Compte rendu ajouté.");
    if (ok) { setContenu(""); setDate(maintenant()); }
  };

  return (
    <Carte titre="Comptes rendus et chronologie">
      <BandeauMessage message={message} />
      {vue.droits.peutModifier && (
        <form onSubmit={ajouter} className="mb-6 grid gap-4 rounded-xl border border-bordure bg-fond p-4 sm:grid-cols-2">
          <Field label="Type">
            <Select value={type} onChange={(e) => setType(e.target.value)}>
              {TYPES_SAISIS.map((t) => <option key={t} value={t}>{TYPES_ACTIVITE[t]}</option>)}
            </Select>
          </Field>
          <Field label="Date et heure"><Input type="datetime-local" value={date} max={maintenant()} onChange={(e) => setDate(e.target.value)} /></Field>
          <Field label="Compte rendu" required error={erreur} className="sm:col-span-2">
            <textarea rows={3} maxLength={4000} aria-invalid={!!erreur} value={contenu} onChange={(e) => setContenu(e.target.value)}
              className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15 aria-[invalid=true]:border-rouge-vif" />
          </Field>
          <div className="sm:col-span-2"><Button type="submit" disabled={envoi || contenu.trim().length < 2}>{envoi ? "Enregistrement..." : "Ajouter le compte rendu"}</Button></div>
        </form>
      )}

      {vue.chronologie.length === 0 ? <p className="text-[13px] text-secondaire">Aucun compte rendu pour le moment.</p> : (
        <ol className="flex flex-col">
          {vue.chronologie.map((a) => {
            const trace = a.type === "changement_statut" || !a.auteurNom || a.auteurNom === "PROGIX";
            return (
              <li key={a.id} className="flex gap-3 border-b border-bordure py-3 last:border-0">
                <span className={cn("mt-1.5 h-2.5 w-2.5 shrink-0 rounded-full", trace ? "bg-attenue" : "bg-marine")} aria-hidden />
                <div className="min-w-0 flex-1">
                  <div className="flex flex-wrap items-center gap-2 text-[12px] text-secondaire">
                    <Badge ton={trace ? "neutre" : "violet"}>{TYPES_ACTIVITE[a.type] ?? a.type}</Badge>
                    <span>{formatDateHeure(a.date)}</span>
                    {a.auteurNom && <span>· {a.auteurNom}</span>}
                  </div>
                  <p className="mt-1 whitespace-pre-line text-sm">{a.contenu}</p>
                </div>
              </li>
            );
          })}
        </ol>
      )}
    </Carte>
  );
}
