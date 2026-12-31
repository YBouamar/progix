"use client";

import { useFicheFermee } from "@/lib/fiche";
import { useCallback, useEffect, useState } from "react";
import { RotateCcw } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDate, formatDateHeure } from "@/lib/utils";
import { Button } from "@/components/ui/button";

/** Fichiers d'une dalle dans la pré-exécution : leur nombre, et s'ils sont validés pour les plans d'exécution. */
type FichiersDUneDalle = {
  dalleId: string; fichiers: number; valides: boolean; repris: boolean; /** Pas encore validés, et les plans en ont encore besoin. */ attendue: boolean; fige: boolean; /** Raison qui retient la dalle avant l'exécution : plus chère que le devis, sans accord. */ retenue: string | null; valideLe: string | null; validePar: string | null; peutValider: boolean; peutReprendre: boolean;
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

/**
 * Fichiers d'une dalle sur sa ligne : leur état, « Valider les fichiers » (prêts pour les plans d'exécution) ou « Reprendre »,
 * et qui a validé. Sans fichier, ni bouton ni explication.
 */
export function ValidationDalle({ dalleId, reference, validation, lectureSeule, className }: { dalleId: string; reference: string; validation: ValidationFichiers; lectureSeule?: boolean; className?: string }) {
  const ferme = useFicheFermee();
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const f = validation.de(dalleId);
  if (!f) return null;
  const agir = async (geste: "valider" | "reprendre") => {
    setEnvoi(true); setErreur("");
    try { await validation.agir(dalleId, geste); } catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); validation.relire(); }
    finally { setEnvoi(false); }
  };
  const etat = f.valides ? (f.repris ? "Validés (repris)" : "Validés") : !f.attendue ? null : f.fichiers > 0 ? "À valider" : "Aucun fichier à valider";
  const valider = !lectureSeule && !ferme && f.peutValider && f.fichiers > 0;
  const reprendre = !lectureSeule && !ferme && f.peutReprendre;
  const par = f.valideLe ? `Validés par ${f.validePar} le ${formatDateHeure(f.valideLe)}` : undefined;
  return (
    <div className={cn("flex flex-wrap items-center gap-x-1.5 gap-y-1 text-left text-[11.5px]", className)}>
      {etat && <span data-etat-fichiers title={par} className={f.valides ? "font-semibold text-vert-texte" : f.fichiers > 0 ? "font-semibold text-orange-texte" : "text-attenue"}>{etat}</span>}
      {valider && <Button size="sm" className="h-7 px-1.5 text-[11.5px] max-md:h-11 max-md:flex-1 max-md:text-[13px]" disabled={envoi} onClick={() => agir("valider")} aria-label={`Valider les fichiers de la dalle ${reference}`}>Valider les fichiers</Button>}
      {reprendre && <Button size="sm" variant="outline" className="h-7 gap-1.5 px-1.5 text-[11.5px] max-md:h-11 max-md:flex-1 max-md:text-[13px]" disabled={envoi} onClick={() => agir("reprendre")} aria-label={`Reprendre les fichiers de la dalle ${reference}`}><RotateCcw size={13} />Reprendre</Button>}
      {par && <span title={par} className="text-[11px] leading-tight text-secondaire">{f.validePar}, {formatDate(f.valideLe!)}</span>}
      {f.retenue && f.attendue && f.fichiers > 0 && <span title={f.retenue} className="w-full leading-tight text-secondaire">Après l&apos;accord sur le dépassement</span>}
      {erreur && <span role="alert" className="w-full text-rouge-texte">{erreur}</span>}
    </div>
  );
}
