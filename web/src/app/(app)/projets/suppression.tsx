"use client";

import { useState } from "react";
import { Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";

/**
 * Suppression logique d'un projet depuis la liste, avec motif. La direction supprime sans condition ;
 * un ingénieur seulement un projet qui n'a pas avancé (contrôlé par le serveur, qui donne le motif du refus).
 */
export function SupprimerProjet({ projet, direction, onSupprime }: { projet: { id: string; code: string; libelle: string }; direction: boolean; onSupprime: () => void }) {
  const [ouvert, setOuvert] = useState(false);
  const [motif, setMotif] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [erreur, setErreur] = useState("");

  function fermer() { setOuvert(false); setMotif(""); setErreur(""); }

  async function supprimer() {
    setEnvoi(true); setErreur("");
    try {
      await api(`/projets/${projet.id}/supprimer`, { method: "POST", body: JSON.stringify({ motif }) });
      fermer();
      onSupprime();
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Suppression impossible.");
    } finally {
      setEnvoi(false);
    }
  }

  // Les clics dans la fenêtre remontent l'arbre React jusqu'à la ligne cliquable de la liste : on les arrête ici.
  return (
    <span className="contents" onClick={(e) => e.stopPropagation()}>
      <Button size="icon" variant="ghost" className="text-rouge-texte" aria-label={`Supprimer le projet ${projet.code}`} title="Supprimer le projet"
        onClick={() => setOuvert(true)}>
        <Trash2 size={15} aria-hidden />
      </Button>
      <Modal open={ouvert} onOpenChange={(o) => { if (!o) fermer(); }} title={`Supprimer le projet ${projet.code} ?`}
        description={direction
          ? `« ${projet.libelle} » passe en lecture seule. Il reste restaurable par le directeur ou le chef de projet.`
          : `« ${projet.libelle} » passe en lecture seule, restaurable par le directeur ou le chef de projet. Possible seulement s'il n'a pas encore avancé : aucun devis envoyé, aucune étape du chantier faite, ni contrat, livraison, facture ou paiement.`}
        footer={
          <>
            <Button variant="outline" onClick={fermer}>Annuler</Button>
            <Button variant="danger" disabled={envoi || !motif.trim()} onClick={supprimer}>Supprimer</Button>
          </>
        }>
        <label className="block">
          <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Motif<span className="text-rouge-vif"> *</span></span>
          <textarea rows={3} autoFocus value={motif} onChange={(e) => setMotif(e.target.value)}
            className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
        </label>
        {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    </span>
  );
}
