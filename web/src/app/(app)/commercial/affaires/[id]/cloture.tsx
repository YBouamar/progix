"use client";

import { useState } from "react";
import { api, ApiError } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { STATUTS_AFFAIRE } from "../../commun/libelles";
import { BandeauMessage, Carte, texteErreur, useEnvoi } from "../../parametres/utilitaires";
import type { DetailAffaire, ReferentielsAffaires } from "../types";

const CHAMP_TEXTE = "w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15";

/**
 * Statut à la main et clôture ratée. Le serveur donne les statuts permis : « concrétisée » ne se choisit jamais (D16), et quand des pièces
 * sont liées, le statut suit leur lecture (pas d'accroche sans devis validé ni commande, pas de recul tant qu'un devis lié est validé).
 * Une affaire ratée se rouvre à la main ; sa perte reste écrite.
 */
export function Cloture({ vue, referentiels, recharger }: { vue: DetailAffaire; referentiels: ReferentielsAffaires | null; recharger: () => Promise<void> }) {
  const { affaire: a, droits, pieces } = vue;
  const { envoi, message, agir } = useEnvoi(recharger);
  const possibles = droits.statutsPossibles;
  const [cible, setCible] = useState("");
  const [perte, setPerte] = useState(false);
  if (!droits.peutModifier) return null;

  const ratee = a.statut === "ratee";
  const choisi = cible && possibles.includes(cible) ? cible : possibles[0] ?? "";
  const changer = () => agir(() => api(`/commercial/affaires/${a.id}/statut`, { method: "POST", body: JSON.stringify({ statut: choisi }) }),
    ratee ? "Affaire rouverte." : "Statut mis à jour.");

  return (
    <Carte titre={ratee ? "Rouvrir l'affaire" : "Faire avancer l'affaire"}
      aide={pieces.aLiens ? "Des pièces sont liées : le statut suit leur lecture (devis envoyé, validé, commande, livraison). Concrétisée se constate à la livraison complète." : undefined}>
      <BandeauMessage message={message} />
      {possibles.length > 0 ? (
        <div className="flex flex-wrap items-end gap-2">
          <Field label={ratee ? "Rouvrir au statut" : "Nouveau statut"}>
            <Select value={choisi} onChange={(e) => setCible(e.target.value)} className="w-auto">
              {possibles.map((s) => <option key={s} value={s}>{STATUTS_AFFAIRE[s]?.label ?? s}</option>)}
            </Select>
          </Field>
          <Button disabled={envoi || !choisi} onClick={changer}>{envoi ? "Enregistrement..." : ratee ? "Rouvrir l'affaire" : "Mettre à jour"}</Button>
        </div>
      ) : (
        <p className="text-[13px] text-secondaire">Aucun changement de statut possible à la main pour le moment.</p>
      )}
      {!ratee && (
        <div className="mt-5 border-t border-bordure pt-4">
          {droits.peutPerdre ? (
            <Button variant="outline" className="text-rouge-texte" onClick={() => setPerte(true)}>Clore comme ratée</Button>
          ) : (
            <p className="text-[13px] text-secondaire">Un devis lié est validé ou une commande est en cours : rejetez le devis ou annulez la commande avant de clore l&apos;affaire comme ratée.</p>
          )}
        </div>
      )}
      {perte && <Perte vue={vue} referentiels={referentiels} onFermer={() => setPerte(false)} onFait={async () => { setPerte(false); await recharger(); }} />}
    </Carte>
  );
}

/** Clôture ratée : motif obligatoire (liste réglable), concurrent choisi ou créé à la volée par son nom, précisions et observations. */
function Perte({ vue, referentiels, onFermer, onFait }: { vue: DetailAffaire; referentiels: ReferentielsAffaires | null; onFermer: () => void; onFait: () => Promise<void> }) {
  const { affaire: a } = vue;
  const motifs = (referentiels?.listes.motif_perte ?? []).filter((m) => m.actif);
  const produits = (referentiels?.listes.produit ?? []).filter((p) => p.actif);
  const concurrents = referentiels?.concurrents ?? [];
  const [f, setF] = useState({ motif: "", detail: "", concurrent: "", produitPerdu: "", justificatif: "", observations: a.observationsTC ?? "" });
  const [erreurs, setErreurs] = useState<Record<string, string>>({});
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);

  const confirmer = async () => {
    setEnvoi(true); setErreurs({}); setMessage("");
    const nom = f.concurrent.trim();
    const connu = concurrents.find((c) => c.nom.toLowerCase() === nom.toLowerCase());
    const vide = (s: string) => s.trim() || null;
    try {
      await api(`/commercial/affaires/${a.id}/perte`, {
        method: "POST",
        body: JSON.stringify({
          motif: f.motif || null, detail: vide(f.detail), concurrentId: connu?.id ?? null, concurrentNom: connu ? null : nom || null,
          produitPerdu: vide(f.produitPerdu), justificatif: vide(f.justificatif), observations: vide(f.observations),
        }),
      });
      await onFait();
    } catch (e) {
      if (e instanceof ApiError && e.errors && Object.keys(e.errors).length > 0) {
        setErreurs(Object.fromEntries(Object.entries(e.errors).map(([k, v]) => [k.charAt(0).toLowerCase() + k.slice(1), v[0]])));
        setMessage("Corrigez les champs signalés.");
      } else setMessage(texteErreur(e));
    } finally { setEnvoi(false); }
  };

  return (
    <Modal open large onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} title={`Clore l'affaire ${a.code} comme ratée`}
      description="La date de clôture est celle du jour ; la prochaine action est effacée. Une affaire ratée peut être rouverte ensuite."
      footer={<>
        <Button variant="outline" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button variant="danger" disabled={envoi || !f.motif} onClick={confirmer}>{envoi ? "Enregistrement..." : "Confirmer : affaire ratée"}</Button>
      </>}>
      {message && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{message}</div>}
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Motif de la perte" required error={erreurs.motif}>
          <Select value={f.motif} autoFocus aria-invalid={!!erreurs.motif} onChange={(e) => setF({ ...f, motif: e.target.value })}>
            <option value="">Choisir...</option>
            {motifs.map((m) => <option key={m.code} value={m.code}>{m.libelle}</option>)}
          </Select>
        </Field>
        <Field label="Concurrent retenu" error={erreurs.concurrentNom}>
          <Input value={f.concurrent} list="concurrents-affaire" maxLength={150} placeholder="Choisir ou saisir un nom" onChange={(e) => setF({ ...f, concurrent: e.target.value })} />
          <datalist id="concurrents-affaire">{concurrents.map((c) => <option key={c.id} value={c.nom} />)}</datalist>
        </Field>
        <Field label="Précision du motif" error={erreurs.detail}><Input value={f.detail} maxLength={500} onChange={(e) => setF({ ...f, detail: e.target.value })} /></Field>
        <Field label="Produit perdu" error={erreurs.produitPerdu}>
          <Input value={f.produitPerdu} list="produits-affaire" maxLength={150} onChange={(e) => setF({ ...f, produitPerdu: e.target.value })} />
          <datalist id="produits-affaire">{produits.map((p) => <option key={p.code} value={p.libelle} />)}</datalist>
        </Field>
        <Field label="Justificatif (prix et modalités du concurrent)" error={erreurs.justificatif} className="sm:col-span-2">
          <Input value={f.justificatif} maxLength={500} onChange={(e) => setF({ ...f, justificatif: e.target.value })} />
        </Field>
        <Field label="Observations du commercial" error={erreurs.observations} className="sm:col-span-2">
          <textarea rows={3} maxLength={2000} value={f.observations} onChange={(e) => setF({ ...f, observations: e.target.value })} className={CHAMP_TEXTE} />
        </Field>
        {f.concurrent.trim() && !concurrents.some((c) => c.nom.toLowerCase() === f.concurrent.trim().toLowerCase()) && (
          <p className="text-[12px] text-attenue sm:col-span-2">« {f.concurrent.trim()} » sera ajouté à la liste des concurrents.</p>
        )}
      </div>
    </Modal>
  );
}
