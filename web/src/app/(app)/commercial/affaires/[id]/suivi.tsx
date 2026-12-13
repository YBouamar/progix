"use client";

import { useState } from "react";
import { api } from "@/lib/api";
import { cn, formatDate, formatDateHeure } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { TYPES_ACTIVITE } from "../../commun/libelles";
import { BandeauMessage, Carte, texteErreur, useEnvoi } from "../../parametres/utilitaires";
import type { DetailAffaire } from "../types";

/** Types de comptes rendus qui se saisissent (le changement de statut est écrit par l'application). */
const TYPES_SAISIS = ["appel", "visite_chantier", "rendez_vous", "email", "devis", "relance", "note"] as const;

/** Un instant « datetime-local » de maintenant, sans les secondes. */
const maintenant = () => { const d = new Date(); d.setMinutes(d.getMinutes() - d.getTimezoneOffset()); return d.toISOString().slice(0, 16); };
const aujourdhui = () => new Date().toLocaleDateString("fr-CA");

const CHAMP_TEXTE = "w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15 aria-[invalid=true]:border-rouge-vif";

/** Prochaine action : fixée par le commercial (ici ou avec un compte rendu), effacée quand elle est faite. Plus d'action sur une affaire ratée. */
export function ProchaineAction({ vue, recharger }: { vue: DetailAffaire; recharger: () => Promise<void> }) {
  const { affaire: a, droits } = vue;
  const { envoi, message, agir } = useEnvoi(recharger);
  const [edition, setEdition] = useState(false);
  const [action, setAction] = useState("");
  const [date, setDate] = useState("");
  const close = a.statut === "ratee" || a.statut === "accrochee" || a.statut === "concretisee";
  const jours = a.prochaineActionDate ? Math.floor((Date.now() - new Date(a.prochaineActionDate).getTime()) / 86_400_000) : 0;
  const retard = !!a.prochaineActionDate && a.prochaineActionDate < aujourdhui();

  const enregistrer = (texte: string | null, jour: string | null, reussite: string) =>
    agir(() => api(`/commercial/affaires/${a.id}/prochaine-action`, { method: "PUT", body: JSON.stringify({ action: texte, date: jour }) }), reussite);

  return (
    <section className="rounded-xl bg-marine px-5 py-4 text-white">
      <p className="text-[12px] font-bold uppercase tracking-wide text-white/70">
        Prochaine action{retard && ` · en retard de ${jours} j`}
      </p>
      {edition ? (
        <form className="mt-3 flex flex-col gap-2" onSubmit={async (e) => {
          e.preventDefault();
          if (await enregistrer(action.trim() || null, date || null, "Prochaine action enregistrée.")) setEdition(false);
        }}>
          <Input value={action} maxLength={300} autoFocus aria-label="Prochaine action" placeholder="Ex. relancer le maître d'ouvrage" onChange={(e) => setAction(e.target.value)} />
          <Input type="date" value={date} aria-label="Pour le" onChange={(e) => setDate(e.target.value)} />
          <div className="flex gap-2">
            <Button type="submit" size="sm" variant="outline" disabled={envoi || !action.trim()}>{envoi ? "Enregistrement..." : "Enregistrer"}</Button>
            <Button type="button" size="sm" variant="ghost" className="text-white hover:bg-white/10 hover:text-white" onClick={() => setEdition(false)}>Annuler</Button>
          </div>
        </form>
      ) : (
        <>
          <p className="mt-2 font-semibold">{a.prochaineAction ?? (close ? "Affaire close" : "Aucune action prévue")}</p>
          {a.prochaineActionDate && a.prochaineAction && <p className="mt-1 text-[13px] text-white/80">Prévue le {formatDate(a.prochaineActionDate)}</p>}
          {droits.peutModifier && a.statut !== "ratee" && (
            <div className="mt-3 flex flex-wrap gap-4 text-[12px] font-semibold">
              {a.prochaineAction && (
                <button type="button" disabled={envoi} className="cursor-pointer underline underline-offset-2 disabled:opacity-50"
                  onClick={() => enregistrer(null, null, "Action marquée comme faite.")}>Marquer comme faite</button>
              )}
              <button type="button" className="cursor-pointer underline underline-offset-2"
                onClick={() => { setAction(a.prochaineAction ?? ""); setDate(a.prochaineActionDate ?? ""); setEdition(true); }}>
                {a.prochaineAction ? "Modifier" : "Fixer une action"}
              </button>
            </div>
          )}
        </>
      )}
      {message && <div className="mt-3 [&>div]:mb-0"><BandeauMessage message={message} /></div>}
    </section>
  );
}

/**
 * Comptes rendus et chronologie de l'affaire (aussi dans la chronologie de la fiche). Le technicien d'étude écrit ses comptes rendus,
 * sans prochaine action ; le commercial peut fixer la prochaine action avec son compte rendu (elle remplace la précédente).
 */
export function Chronologie({ vue, recharger }: { vue: DetailAffaire; recharger: () => Promise<void> }) {
  const { affaire: a, droits } = vue;
  const { envoi, message, agir } = useEnvoi(recharger);
  const [type, setType] = useState<string>("appel");
  const [contenu, setContenu] = useState("");
  const [date, setDate] = useState(maintenant);
  const [action, setAction] = useState("");
  const [actionDate, setActionDate] = useState("");
  const [erreur, setErreur] = useState("");
  const ecrire = droits.peutModifier || droits.peutEtude;
  const avecAction = droits.peutModifier && a.statut !== "ratee";

  const ajouter = async (e: React.FormEvent) => {
    e.preventDefault();
    setErreur("");
    const ok = await agir(async () => {
      try {
        await api(`/commercial/affaires/${a.id}/activites`, {
          method: "POST",
          body: JSON.stringify({
            type, contenu, date: new Date(date).toISOString(),
            prochaineAction: avecAction ? action.trim() || null : null, prochaineActionDate: avecAction && action.trim() ? actionDate || null : null,
          }),
        });
      } catch (err) { setErreur(texteErreur(err)); throw err; }
    }, "Compte rendu ajouté.");
    if (ok) { setContenu(""); setDate(maintenant()); setAction(""); setActionDate(""); }
  };

  return (
    <Carte titre="Comptes rendus et chronologie">
      <BandeauMessage message={message} />
      {ecrire && (
        <form onSubmit={ajouter} className="mb-5 flex flex-col gap-3 rounded-xl border border-bordure bg-fond p-4">
          <div className="grid gap-3 sm:grid-cols-2">
            <Field label="Type">
              <Select value={type} onChange={(e) => setType(e.target.value)}>
                {TYPES_SAISIS.map((t) => <option key={t} value={t}>{TYPES_ACTIVITE[t]}</option>)}
              </Select>
            </Field>
            <Field label="Date et heure"><Input type="datetime-local" value={date} max={maintenant()} onChange={(e) => setDate(e.target.value)} /></Field>
          </div>
          <Field label="Compte rendu" required error={erreur}>
            <textarea rows={3} maxLength={4000} aria-invalid={!!erreur} value={contenu} placeholder="Ce qui s'est dit, ce qui est convenu..."
              onChange={(e) => setContenu(e.target.value)} className={CHAMP_TEXTE} />
          </Field>
          {avecAction && (
            <div className="grid gap-3 sm:grid-cols-[1fr_auto]">
              <Field label="Prochaine action (facultatif)">
                <Input value={action} maxLength={300} placeholder="Remplace l'action prévue" onChange={(e) => setAction(e.target.value)} />
              </Field>
              <Field label="Pour le"><Input type="date" value={actionDate} disabled={!action.trim()} onChange={(e) => setActionDate(e.target.value)} /></Field>
            </div>
          )}
          <div><Button type="submit" disabled={envoi || contenu.trim().length < 2}>{envoi ? "Enregistrement..." : "Ajouter à la chronologie"}</Button></div>
        </form>
      )}

      {vue.chronologie.length === 0 ? <p className="text-[13px] text-secondaire">Aucun compte rendu pour le moment.</p> : (
        <ol className="flex flex-col">
          {vue.chronologie.map((x) => {
            const trace = x.type === "changement_statut" || !x.auteurNom || x.auteurNom === "PROGIX";
            return (
              <li key={x.id} className="flex gap-3 border-b border-bordure py-3 last:border-0">
                <span className={cn("mt-1.5 h-2.5 w-2.5 shrink-0 rounded-full", trace ? "bg-attenue" : "bg-marine")} aria-hidden />
                <div className="min-w-0 flex-1">
                  <div className="flex flex-wrap items-center gap-2 text-[12px] text-secondaire">
                    <Badge ton={trace ? "neutre" : "violet"}>{TYPES_ACTIVITE[x.type] ?? x.type}</Badge>
                    <span>{formatDateHeure(x.date)}</span>
                    {x.auteurNom && <span>· {x.auteurNom}</span>}
                  </div>
                  <p className="mt-1 whitespace-pre-line text-sm">{x.contenu}</p>
                </div>
              </li>
            );
          })}
        </ol>
      )}
    </Carte>
  );
}
