"use client";

import { useState } from "react";
import { RotateCcw, Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";

type Fiche = { id: string; nom: string; supprime: boolean };

/** Suppression logique d'un client ou partenaire, avec motif, ou sa restauration. Le serveur refuse une fiche encore utilisée par un projet actif et cite ce projet. */
export function SupprimerClient({ fiche, onFait }: { fiche: Fiche; onFait: () => void }) {
  const [ouvert, setOuvert] = useState(false);
  const [motif, setMotif] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [erreur, setErreur] = useState("");
  const { supprime } = fiche;

  function fermer() { setOuvert(false); setMotif(""); setErreur(""); }

  async function valider() {
    setEnvoi(true); setErreur("");
    try {
      await api(`/partenaires/${fiche.id}/${supprime ? "restaurer" : "supprimer"}`, { method: "POST", body: supprime ? undefined : JSON.stringify({ motif }) });
      fermer();
      onFait();
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : supprime ? "Restauration impossible." : "Suppression impossible.");
    } finally {
      setEnvoi(false);
    }
  }

  // Les clics dans la fenêtre remontent l'arbre React jusqu'à la ligne cliquable de la liste : on les arrête ici.
  return (
    <span className="contents" onClick={(e) => e.stopPropagation()}>
      {supprime
        ? <Button size="sm" variant="outline" onClick={() => setOuvert(true)}><RotateCcw size={14} aria-hidden />Restaurer</Button>
        : <Button size="icon" variant="ghost" className="text-rouge-texte" aria-label={`Supprimer ${fiche.nom}`} title="Supprimer la fiche" onClick={() => setOuvert(true)}><Trash2 size={15} aria-hidden /></Button>}
      <Modal open={ouvert} onOpenChange={(o) => { if (!o) fermer(); }} title={supprime ? `Restaurer ${fiche.nom} ?` : `Supprimer ${fiche.nom} ?`}
        description={supprime
          ? "La fiche revient dans la liste et peut de nouveau être choisie dans un projet."
          : "La fiche quitte la liste et ne peut plus être choisie. Rien n'est effacé : elle reste restaurable. Possible seulement si aucun projet actif ne l'utilise."}
        footer={
          <>
            <Button variant="outline" onClick={fermer}>Annuler</Button>
            <Button variant={supprime ? "default" : "danger"} disabled={envoi || (!supprime && !motif.trim())} onClick={valider}>{supprime ? "Restaurer" : "Supprimer"}</Button>
          </>
        }>
        {!supprime && (
          <label className="block">
            <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Motif<span className="text-rouge-vif"> *</span></span>
            <textarea rows={3} autoFocus maxLength={500} value={motif} onChange={(e) => setMotif(e.target.value)}
              className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
          </label>
        )}
        {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    </span>
  );
}
