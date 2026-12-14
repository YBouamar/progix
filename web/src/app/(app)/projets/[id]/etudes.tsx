"use client";

import { useCallback, useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { useCharge } from "@/lib/charge";
import { EtudeDalleBloc, type Etude, type Personne } from "../../etudes/etude-dalle";

type Dossier = { etudes: Etude[]; ingenieurs: Personne[] };

/**
 * Études des dalles dans la section Devis de la fiche projet (décidé le 2026-12-14, remplace le dossier d'étude) :
 * ingénieurs de l'étude de chaque dalle, clôture et réouverture, avec les droits de la page Études.
 */
export function EtudesProjet({ projetId }: { projetId: string }) {
  const [d, setD] = useState<Dossier | null>(null);
  const [erreur, setErreur] = useState("");

  const charger = useCallback(() => {
    api<Dossier>(`/etudes/projet/${projetId}`).then(setD).catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement des études impossible."));
  }, [projetId]);
  useEffect(() => { charger(); }, [charger]);
  // Charge des ingénieurs proposés, lue une fois pour toutes les dalles quand on peut affecter.
  const [charges, rechargerCharges] = useCharge(d?.etudes.some((e) => e.peutModifierIngenieurs) ? "etude" : null);

  if (!d && !erreur) return null;

  return (
    <div className="mt-5 rounded-xl border border-bordure bg-white p-4 md:p-6">
      <h3 className="mb-3 text-[15px] font-bold">Études des dalles</h3>
      {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}
      {d && (d.etudes.length === 0
        ? <div className="text-[13px] text-attenue">Aucune dalle : chaque dalle créée dans le projet a son étude.</div>
        : (
          <div className="space-y-3">
            {d.etudes.map((e) => <EtudeDalleBloc key={e.dalleId} initiale={e} ingenieurs={d.ingenieurs} charges={charges} onChange={rechargerCharges} />)}
          </div>
        ))}
    </div>
  );
}
