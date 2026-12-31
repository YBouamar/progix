"use client";

import { useFicheFermee } from "@/lib/fiche";
import { useState } from "react";
import { api, ApiError } from "@/lib/api";

/**
 * Case « Doubler les ancrages » d'une dalle (décidé le 2026-12-17) : décochée, 1 ancrage par tendon ; cochée, 2 par tendon.
 * Elle s'applique aux ancrages proposés ensuite (lecture ADAPT du devis et de la pré-exécution, plans de câblage, import de tendons),
 * jamais à un devis émis ni à une commande déjà enregistrée.
 */
export function CaseDoublerAncrages({ projetId, dalleId, valeur, modifiable, onChange }: {
  projetId: string; dalleId: string; valeur: boolean; modifiable: boolean; onChange?: (v: boolean) => void;
}) {
  const ferme = useFicheFermee();
  const [coche, setCoche] = useState(valeur);
  const [envoi, setEnvoi] = useState(false);
  const [erreur, setErreur] = useState("");
  async function changer(v: boolean) {
    setEnvoi(true); setErreur("");
    try {
      await api(`/projets/${projetId}/dalles/${dalleId}/doubler-ancrages`, { method: "PUT", body: JSON.stringify({ doubler: v }) });
      setCoche(v); onChange?.(v);
    } catch (e) {
      setErreur(e instanceof ApiError ? (e.status === 403 ? "Votre fonction ne permet pas ce réglage." : e.message) : "Réglage impossible.");
    } finally {
      setEnvoi(false);
    }
  }
  return (
    <div className="text-[13px]">
      <label className="inline-flex cursor-pointer items-center gap-2 font-semibold">
        <input type="checkbox" className="h-4 w-4 accent-marine" checked={coche} disabled={!modifiable || ferme || envoi} onChange={(e) => changer(e.target.checked)} />
        Doubler les ancrages
      </label>
      <p className="mt-0.5 text-[12px] text-secondaire">
        {coche ? "2 ancrages par tendon" : "1 ancrage par tendon"} dans les ancrages proposés pour cette dalle (fichiers ADAPT, plans de câblage, import de tendons). Un devis émis et une commande enregistrée ne changent pas.
      </p>
      {erreur && <p role="alert" className="mt-1 text-[12px] text-rouge-texte">{erreur}</p>}
    </div>
  );
}
