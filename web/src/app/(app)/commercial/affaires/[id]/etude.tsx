"use client";

import { useState } from "react";
import { useRouter } from "next/navigation";
import { FlaskConical } from "lucide-react";
import { api } from "@/lib/api";
import { peut, useAuth } from "@/lib/auth";
import { formatDateHeure } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { BandeauMessage, Carte, useEnvoi } from "../../parametres/utilitaires";
import { UNITES, type Affaire, type DetailAffaire, type OptionsAffaires } from "../types";

const CASES = [
  ["planArchiRecu", "Plan architecte reçu"], ["planBARecu", "Plan BA reçu"], ["optimisationEtude", "Optimisation d'étude"],
  ["etudeComparative", "Étude comparative"], ["etudeParasismique", "Étude parasismique"], ["planDePose", "Plan de pose"], ["priseDeCotes", "Prise de cotes"],
] as const;

type Cases = Record<(typeof CASES)[number][0], boolean>;

/** Nombre de jours entre deux dates AAAA-MM-JJ. */
const joursEntre = (du: string, au: string) => Math.round((new Date(au).getTime() - new Date(du).getTime()) / 86_400_000);

/**
 * Étude et offre : plans reçus, études demandées, unité du devis, technicien d'étude, début d'étude et date de l'offre. Le technicien d'étude
 * écrit cette partie sur ses affaires, sans changer de technicien ; le technicien se désigne par le commercial.
 */
export function Etude({ vue, options, recharger }: { vue: DetailAffaire; options: OptionsAffaires | null; recharger: () => Promise<void> }) {
  const { affaire: a, droits } = vue;
  const { envoi, message, agir } = useEnvoi(recharger);
  const [cases, setCases] = useState<Cases>(() => Object.fromEntries(CASES.map(([k]) => [k, a[k]])) as Cases);
  const [f, setF] = useState({
    planArchiFormat: a.planArchiFormat ?? "", planBAFormat: a.planBAFormat ?? "", devisUnite: a.devisUnite ?? "", technicienId: a.technicienId ?? "",
    debutEtude: a.debutEtude ?? "", dateOffre: a.dateOffre ?? "",
  });
  const lecture = !droits.peutEtude;
  const delai = a.debutEtude && a.dateOffre ? joursEntre(a.debutEtude, a.dateOffre) : null;
  const techniciens = options?.techniciens ?? [];

  const enregistrer = (e: React.FormEvent) => {
    e.preventDefault();
    agir(() => api(`/commercial/affaires/${a.id}/etude`, {
      method: "PUT",
      body: JSON.stringify({
        ...cases, planArchiFormat: f.planArchiFormat.trim() || null, planBAFormat: f.planBAFormat.trim() || null, devisUnite: f.devisUnite || null,
        technicienId: f.technicienId || null, debutEtude: f.debutEtude || null, dateOffre: f.dateOffre || null,
      }),
    }), "Étude enregistrée.");
  };

  return (
    <Carte titre="Étude et offre">
      {delai !== null && (
        <p className="-mt-2 mb-3"><span className="rounded-full bg-violet-fond px-2.5 py-1 text-[12px] font-bold text-violet-texte">Délai d&apos;étude : {delai} jour{Math.abs(delai) > 1 ? "s" : ""}</span></p>
      )}
      {a.etudeDemandeeLe && <p className="mb-3 text-[13px] text-secondaire">Devis demandé au chef de projet le {formatDateHeure(a.etudeDemandeeLe)} (voir Demandes de devis).</p>}
      <BandeauMessage message={message} />
      <form onSubmit={enregistrer}>
        <fieldset disabled={lecture || envoi} className="contents">
          <div className="grid gap-x-5 gap-y-2.5 text-[13px] sm:grid-cols-2 xl:grid-cols-4">
            {CASES.map(([k, l]) => (
              <label key={k} className="flex cursor-pointer items-center gap-2">
                <input type="checkbox" className="h-4 w-4 accent-marine" checked={cases[k]} onChange={(e) => setCases((c) => ({ ...c, [k]: e.target.checked }))} />{l}
              </label>
            ))}
          </div>
          <div className="mt-4 grid gap-4 border-t border-bordure pt-4 sm:grid-cols-2 xl:grid-cols-3">
            <Field label="Format du plan architecte"><Input value={f.planArchiFormat} maxLength={40} placeholder="PDF, DWG..." onChange={(e) => setF({ ...f, planArchiFormat: e.target.value })} /></Field>
            <Field label="Format du plan BA"><Input value={f.planBAFormat} maxLength={40} onChange={(e) => setF({ ...f, planBAFormat: e.target.value })} /></Field>
            <Field label="Devis demandé en">
              <Select value={f.devisUnite} onChange={(e) => setF({ ...f, devisUnite: e.target.value })}>
                <option value="">Non précisé</option>
                {(options?.unites ?? Object.keys(UNITES)).map((u) => <option key={u} value={u}>{UNITES[u] ?? u}</option>)}
              </Select>
            </Field>
            <Field label="Technicien d'étude">
              <Select value={f.technicienId} disabled={!droits.peutModifier} onChange={(e) => setF({ ...f, technicienId: e.target.value })}>
                <option value="">Non affecté</option>
                {techniciens.map((t) => <option key={t.id} value={t.id}>{t.nom}</option>)}
                {a.technicienId && !techniciens.some((t) => t.id === a.technicienId) && <option value={a.technicienId}>{a.technicienNom}</option>}
              </Select>
            </Field>
            <Field label="Début de l'étude"><Input type="date" value={f.debutEtude} onChange={(e) => setF({ ...f, debutEtude: e.target.value })} /></Field>
            <Field label="Offre remise le"><Input type="date" value={f.dateOffre} onChange={(e) => setF({ ...f, dateOffre: e.target.value })} /></Field>
          </div>
          {!lecture && <div className="mt-4 flex justify-end"><Button type="submit" size="sm" disabled={envoi}>{envoi ? "Enregistrement..." : "Enregistrer l'étude"}</Button></div>}
        </fieldset>
      </form>
    </Carte>
  );
}

/**
 * Demande de devis depuis l'affaire (décidée le 2026-12-14, évolution de la demande d'étude D8) : le formulaire s'ouvre prérempli avec le client,
 * la société, le projet, la ville, la surface et les produits de l'affaire ; le chef de projet décide, le projet créé se lie à l'affaire.
 */
export function DemandeDevis({ affaire }: { affaire: Affaire }) {
  const router = useRouter();
  const { user } = useAuth();
  if (!peut(user, "com_demandes_devis", 2)) return null;
  return (
    <Button variant="outline" onClick={() => router.push(`/demandes-devis/nouvelle?affaire=${affaire.id}`)}>
      <FlaskConical className="h-4 w-4" aria-hidden />{affaire.etudeDemandeeLe ? "Nouvelle demande de devis" : "Demander un devis"}
    </Button>
  );
}
