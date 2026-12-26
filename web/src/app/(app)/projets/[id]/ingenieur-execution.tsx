"use client";

import { useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { useExecution } from "@/components/ingenieur-projet";

/**
 * Proposition, refusable, d'affecter un ingénieur d'exécution une fois le contrat établi (décidé le 2026-12-22).
 * Se ferme d'elle-même si le projet en a déjà un, ou si la personne ne peut pas l'affecter.
 */
export function PropositionIngenieur({ projetId, onClose }: { projetId: string; onClose: () => void }) {
  const a = useExecution(projetId);
  const [choix, setChoix] = useState("");
  const inutile = !!a && (!a.peut || !!a.actuel);
  useEffect(() => { if (inutile) onClose(); }, [inutile, onClose]);
  if (!a || inutile) return null;
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title="Affecter un ingénieur d'exécution ?"
      description="Le contrat est établi et le projet est en réalisation. Vous pouvez affecter son ingénieur d'exécution maintenant, ou plus tard depuis l'onglet Exécution."
      footer={
        <>
          <Button variant="outline" onClick={onClose}>Plus tard</Button>
          {/* Affecté, la fenêtre se ferme d'elle-même. */}
          <Button disabled={!choix || a.occupe} onClick={() => void a.choisir(choix)}>Affecter</Button>
        </>
      }>
      <Select autoFocus aria-label="Ingénieur d'exécution" value={choix} onChange={(e) => setChoix(e.target.value)}>
        <option value="">Choisir un ingénieur...</option>
        {a.candidats.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
      </Select>
      {a.erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{a.erreur}</div>}
    </Modal>
  );
}
