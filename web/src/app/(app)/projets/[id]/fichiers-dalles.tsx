"use client";

import { useCallback, useEffect, useState } from "react";
import { Check, RotateCcw } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useActualisation } from "@/lib/temps-reel";
import { formatDateHeure } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";

/** Fichiers d'une dalle dans la pré-exécution : leur nombre, et s'ils sont validés pour les plans d'exécution. */
type FichiersDUneDalle = {
  dalleId: string; fichiers: number; valides: boolean; repris: boolean; /** Pas encore validés, et les plans en ont encore besoin. */ attendue: boolean; fige: boolean; valideLe: string | null; validePar: string | null; peutValider: boolean; peutReprendre: boolean;
};
export type ValidationFichiers = { de: (dalleId: string) => FichiersDUneDalle | undefined; relire: () => void; agir: (dalleId: string, geste: "valider" | "reprendre") => Promise<void> };

/** Validation des fichiers, dalle par dalle (2026-12-24), tenue à jour en direct. */
export function useFichiersDalles(projetId: string): ValidationFichiers {
  const [dalles, setDalles] = useState<FichiersDUneDalle[]>([]);
  const relire = useCallback(() => { api<{ dalles: FichiersDUneDalle[] }>(`/projets/${projetId}/fichiers-dalles`).then((r) => setDalles(r.dalles)).catch(() => undefined); }, [projetId]);
  useEffect(() => { relire(); }, [relire]);
  useActualisation(["type:Fichier", `projet:${projetId}`], relire, { forcer: true });
  const agir = useCallback(async (dalleId: string, geste: "valider" | "reprendre") => {
    const d = await api<FichiersDUneDalle>(`/projets/${projetId}/dalles/${dalleId}/fichiers/${geste}`, { method: "POST" }, { garderSaisie: true });
    setDalles((l) => l.map((x) => (x.dalleId === dalleId ? d : x)));
  }, [projetId]);
  return { de: (id) => dalles.find((d) => d.dalleId === id), relire, agir };
}

export function EtatFichiers({ f }: { f: FichiersDUneDalle | undefined }) {
  if (!f || (!f.valides && !f.attendue)) return null;
  return f.repris ? <Badge ton="vert">Fichiers validés (repris)</Badge> : f.valides ? <Badge ton="vert">Fichiers validés</Badge> : <Badge ton="orange">Fichiers à valider</Badge>;
}

/** « Valider » : fichiers prêts pour les plans d'exécution. « Reprendre » les rouvre. */
export function GestesFichiers({ dalleId, reference, validation }: { dalleId: string; reference: string; validation: ValidationFichiers }) {
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const f = validation.de(dalleId);
  if (!f) return null;
  const agir = async (geste: "valider" | "reprendre") => {
    setEnvoi(true); setErreur("");
    try { await validation.agir(dalleId, geste); } catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); validation.relire(); }
    finally { setEnvoi(false); }
  };
  const aValider = f.peutValider;
  if (!aValider && !f.peutReprendre && !f.valideLe) return null;
  return (
    <div className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-2 text-[13px]">
      {aValider && (
        <>
          <Button size="sm" className="max-md:h-11 max-md:w-full" disabled={envoi || f.fichiers === 0} onClick={() => agir("valider")} aria-label={`Valider les fichiers de la dalle ${reference}`}><Check size={14} />Valider les fichiers</Button>
          <span className="text-secondaire">{f.fichiers === 0 ? "Ajoutez au moins un fichier pour pouvoir valider." : "Fichiers prêts pour les plans d'exécution : le dessinateur en chef sera prévenu."}</span>
        </>
      )}
      {f.valideLe && <span className="text-secondaire">Validés par {f.validePar} le {formatDateHeure(f.valideLe)}. Ils ne changent plus{f.peutReprendre ? " tant que vous ne les reprenez pas" : ""}.</span>}
      {f.peutReprendre && <Button size="sm" variant="outline" className="max-md:h-11 max-md:w-full" disabled={envoi} onClick={() => agir("reprendre")} aria-label={`Reprendre les fichiers de la dalle ${reference}`}><RotateCcw size={14} />Reprendre</Button>}
      {erreur && <span role="alert" className="w-full text-rouge-texte">{erreur}</span>}
    </div>
  );
}
