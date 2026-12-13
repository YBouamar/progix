"use client";

import { useState } from "react";
import { FlaskConical } from "lucide-react";
import { api } from "@/lib/api";
import { formatDateHeure } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { BandeauMessage, Carte, texteErreur, useEnvoi } from "../../parametres/utilitaires";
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
      {a.etudeDemandeeLe && <p className="mb-3 text-[13px] text-secondaire">Étude demandée aux ingénieurs le {formatDateHeure(a.etudeDemandeeLe)}.</p>}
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
 * Demande d'étude (D8) : les personnes qui affectent les ingénieurs sont prévenues ; l'ingénieur crée le projet depuis l'avis, prérempli
 * avec l'affaire, et le projet se lie à l'affaire. Le statut ne change pas.
 */
export function DemandeEtude({ affaire, recharger }: { affaire: Affaire; recharger: () => Promise<void> }) {
  const [ouvert, setOuvert] = useState(false);
  const [commentaire, setCommentaire] = useState("");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const relance = !!affaire.etudeDemandeeLe;

  const envoyer = async () => {
    setEnvoi(true); setErreur("");
    try {
      await api(`/commercial/affaires/${affaire.id}/demande-etude`, { method: "POST", body: JSON.stringify({ commentaire: commentaire.trim() || null }) });
      setOuvert(false); setCommentaire("");
      await recharger();
    } catch (e) { setErreur(texteErreur(e, "La demande n'a pas pu être envoyée.")); }
    finally { setEnvoi(false); }
  };

  return (
    <>
      <Button variant="outline" onClick={() => { setErreur(""); setOuvert(true); }}><FlaskConical className="h-4 w-4" aria-hidden />{relance ? "Relancer l'étude" : "Demander l'étude"}</Button>
      <Modal open={ouvert} onOpenChange={(o) => { if (!envoi) setOuvert(o); }} title={relance ? "Relancer la demande d'étude" : "Demander l'étude"}
        description="Les personnes qui affectent les ingénieurs reçoivent un avis. L'ingénieur crée le projet depuis l'affaire ; il se lie à elle."
        footer={<>
          <Button variant="outline" disabled={envoi} onClick={() => setOuvert(false)}>Annuler</Button>
          <Button disabled={envoi} onClick={envoyer}>{envoi ? "Envoi..." : "Envoyer la demande"}</Button>
        </>}>
        {relance && <p className="mb-3 text-[13px] text-secondaire">Déjà demandée le {formatDateHeure(affaire.etudeDemandeeLe)}.</p>}
        {erreur && <div role="alert" className="mb-3 rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
        <Field label="Commentaire pour les ingénieurs (facultatif)">
          <textarea rows={3} maxLength={1000} value={commentaire} onChange={(e) => setCommentaire(e.target.value)}
            className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
        </Field>
      </Modal>
    </>
  );
}
