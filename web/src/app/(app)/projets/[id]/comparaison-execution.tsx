"use client";

import { useCallback, useEffect, useState } from "react";
import { CircleAlert, MessageSquarePlus } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDateHeure, formatDH, formatNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";

type Mesure = { surface: number; torons: number; montantHT: number };
type Motif = { le: string; par: string; texte: string; valeurDevis: number; valeurExecution: number };
type Ecart = {
  id: string; dalleId: string | null; nature: "prix" | "torons" | "surface"; natureLabel: string; source: string;
  valeurDevis: number; valeurExecution: number; ecart: number; hausse: boolean; justifie: boolean; aSignaler: boolean; detecteLe: string; motifs: Motif[];
};
type Ligne = {
  dalleId: string; reference: string; emplacement: string; source: string | null; devis: Mesure | null; execution: Mesure | null;
  ecartPrix: number | null; ecartTorons: number | null; ecartSurface: number | null; hausse: boolean; ecarts: Ecart[];
};
type Comparaison =
  | { disponible: false }
  | {
    disponible: true; devis: { id: string; numero: string; version: number }; preExecution: { etat: string } | null; peutMotiver: boolean; hausses: number;
    dalles: Ligne[]; total: { devis: Mesure; execution: Mesure; hausse: boolean; ecarts: Ecart[] } | null; historique: Ecart[];
  };

const SOURCES: Record<string, string> = { commande_usine: "Commande usine", pre_execution: "Pré-exécution", mixte: "Commande usine et pré-exécution" };
const signe = (n: number, f: (v: number) => string) => (n > 0 ? "+ " : n < 0 ? "− " : "") + f(Math.abs(n));
const valeur = (nature: Ecart["nature"], v: number) => (nature === "prix" ? formatDH(v) : nature === "surface" ? `${formatNombre(v)} m²` : String(v));

/**
 * Comparaison du devis validé à l'exécution (décidée le 2026-12-17) : torons, surface et prix par dalle et pour le projet.
 * L'exécution d'une dalle est sa commande usine (commandes non annulées) quand des tendons y sont saisis, sinon sa pré-exécution. Une hausse de prix est signalée
 * jusqu'à ce qu'un motif l'explique ; chaque motif est tracé (qui, quand, écart concerné).
 */
export function ComparaisonExecution({ projetId, lectureSeule, cle }: { projetId: string; lectureSeule?: boolean; cle?: unknown }) {
  const [c, setC] = useState<Comparaison | null>(null);
  const [erreur, setErreur] = useState("");
  const [motif, setMotif] = useState<{ ecart: Ecart; libelle: string; texte: string } | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const base = `/devis/projet/${projetId}/comparaison`;

  const charger = useCallback(() => { api<Comparaison>(base).then(setC).catch(() => setErreur("Comparaison avec le devis indisponible.")); }, [base]);
  useEffect(() => { charger(); }, [charger, cle]);

  if (erreur) return <div role="alert" className="rounded-xl border border-bordure bg-white px-5 py-4 text-[13px] text-secondaire">{erreur}</div>;
  if (!c || !c.disponible) return null;
  const lignes = c.dalles.filter((d) => d.execution);
  if (lignes.length === 0) return null;

  async function enregistrer() {
    if (!motif) return;
    setEnvoi(true);
    try {
      setC(await api<Comparaison>(`${base}/motifs`, { method: "POST", body: JSON.stringify({ dalleId: motif.ecart.dalleId, nature: motif.ecart.nature, motif: motif.texte }) }));
      setMotif(null);
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Enregistrement du motif impossible.");
    } finally { setEnvoi(false); }
  }

  const motiver = c.peutMotiver && !lectureSeule;
  const Ecarts = ({ ecarts, libelle }: { ecarts: Ecart[]; libelle: string }) => (
    <div className="flex flex-wrap gap-1.5">
      {ecarts.map((e) => (
        <div key={e.id} className="text-[12px]">
          <button type="button" disabled={!motiver} onClick={() => setMotif({ ecart: e, libelle, texte: "" })}
            title={e.motifs[0] ? `Motif de ${e.motifs[0].par} le ${formatDateHeure(e.motifs[0].le)} : ${e.motifs[0].texte}` : motiver ? "Ajouter un motif" : undefined}
            className={cn("inline-flex items-center gap-1 rounded-full px-2 py-0.5 font-semibold disabled:cursor-default", motiver && "cursor-pointer hover:underline",
              e.aSignaler ? "bg-rouge-fond text-rouge-texte" : e.justifie ? "bg-vert-fond text-vert-texte" : "bg-orange-fond text-orange-texte")}>
            {e.natureLabel} {signe(e.ecart, (v) => valeur(e.nature, v))}
            {e.justifie ? " · motivé" : motiver ? <MessageSquarePlus size={12} aria-hidden /> : null}
          </button>
        </div>
      ))}
    </div>
  );

  return (
    <div className={cn("rounded-xl border bg-white", c.hausses > 0 ? "border-rouge-texte/50" : "border-bordure")}>
      <div className="px-6 py-4">
        <h3 className="text-[15px] font-bold">Devis et exécution</h3>
        <p className="text-[13px] text-secondaire">
          Devis validé {c.devis.numero} v{c.devis.version} face à l&apos;exécution : la commande usine des dalles où des tendons sont saisis, sinon la pré-exécution. Écart = exécution moins devis.
        </p>
        {c.hausses > 0 && (
          <div role="alert" className="mt-3 flex items-start gap-2 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">
            <CircleAlert size={16} className="mt-0.5 shrink-0" aria-hidden />
            <span><span className="font-bold">{c.hausses} hausse{c.hausses > 1 ? "s" : ""} de prix sans motif.</span> L&apos;exécution coûte plus que le devis validé : le chef de projet en est avisé. Cliquez sur un écart pour en donner le motif.</span>
          </div>
        )}
      </div>
      <div className="overflow-x-auto border-t border-bordure">
        <table className="w-full text-left text-[13px]">
          <thead className="bg-fond text-[11px] text-secondaire">
            <tr>
              <th className="px-4 py-2 font-semibold">Dalle</th>
              <th className="px-2 py-2 font-semibold">Exécution</th>
              <th className="px-2 py-2 text-right font-semibold">Torons devis / exéc.</th>
              <th className="px-2 py-2 text-right font-semibold">Surface devis / exéc. (m²)</th>
              <th className="px-2 py-2 text-right font-semibold">Devis HT</th>
              <th className="px-2 py-2 text-right font-semibold">Exécution HT</th>
              <th className="px-2 py-2 text-right font-semibold">Écart HT</th>
              <th className="px-4 py-2 font-semibold">Écarts et motifs</th>
            </tr>
          </thead>
          <tbody>
            {lignes.map((d) => (
              <tr key={d.dalleId} className={cn("border-t border-bordure", d.hausse && "bg-rouge-fond/30")}>
                <td className="whitespace-nowrap px-4 py-2"><div className="font-display font-bold text-marine">{d.reference}</div><div className="text-[12px] text-secondaire">{d.emplacement}</div></td>
                <td className="whitespace-nowrap px-2 py-2">{SOURCES[d.source ?? ""] ?? ""}</td>
                <td className="whitespace-nowrap px-2 py-2 text-right font-display">{d.devis ? d.devis.torons : "Hors devis"} / {d.execution!.torons}</td>
                <td className="whitespace-nowrap px-2 py-2 text-right font-display">{d.devis ? formatNombre(d.devis.surface) : "Hors devis"} / {formatNombre(d.execution!.surface)}</td>
                <td className="whitespace-nowrap px-2 py-2 text-right font-display text-secondaire">{d.devis ? formatDH(d.devis.montantHT) : ""}</td>
                <td className="whitespace-nowrap px-2 py-2 text-right font-display font-bold">{formatDH(d.execution!.montantHT)}</td>
                <td className={cn("whitespace-nowrap px-2 py-2 text-right font-display font-semibold", d.hausse ? "text-rouge-texte" : (d.ecartPrix ?? 0) < 0 ? "text-vert-texte" : "text-secondaire")}>
                  {d.ecartPrix === null ? "" : signe(d.ecartPrix, formatDH)}
                </td>
                <td className="px-4 py-2">{d.ecarts.length > 0 ? <Ecarts ecarts={d.ecarts} libelle={d.reference} /> : d.devis ? <span className="text-[12px] text-attenue">Conforme au devis</span> : null}</td>
              </tr>
            ))}
          </tbody>
          {c.total && (
            <tfoot>
              <tr className={cn("border-t-2 border-bordure-forte bg-fond font-display font-bold", c.total.hausse && "text-rouge-texte")}>
                <td className="px-4 py-2.5 font-sans" colSpan={2}>Total des dalles comparées</td>
                <td className="whitespace-nowrap px-2 py-2.5 text-right">{c.total.devis.torons} / {c.total.execution.torons}</td>
                <td className="whitespace-nowrap px-2 py-2.5 text-right">{formatNombre(c.total.devis.surface)} / {formatNombre(c.total.execution.surface)}</td>
                <td className="whitespace-nowrap px-2 py-2.5 text-right">{formatDH(c.total.devis.montantHT)}</td>
                <td className="whitespace-nowrap px-2 py-2.5 text-right">{formatDH(c.total.execution.montantHT)}</td>
                <td className="whitespace-nowrap px-2 py-2.5 text-right">{signe(c.total.execution.montantHT - c.total.devis.montantHT, formatDH)}</td>
                <td className="px-4 py-2.5 font-sans font-normal">{c.total.ecarts.length > 0 && <Ecarts ecarts={c.total.ecarts} libelle="Total du projet" />}</td>
              </tr>
            </tfoot>
          )}
        </table>
      </div>
      <p className="border-t border-bordure px-6 py-3 text-[12px] text-attenue">
        Torons : tendons × torons du type d&apos;ancrage (au devis et en pré-exécution, un tendon par ancrage, deux ancrages par tendon sur une dalle dont les ancrages sont doublés).
        Prix de la commande usine : formule du devis avec les ancrages et la gaine commandés, la surface de la commande (à défaut celle de la pré-exécution, puis de la dalle), le ratio actif de la pré-exécution (à défaut du devis) et le forfait du devis validé.
        <Badge ton="rouge" className="ml-2">hausse sans motif</Badge><Badge ton="vert" className="ml-1">motivé</Badge>
      </p>

      {motif && (
        <Modal open onOpenChange={(o) => !o && setMotif(null)} title={`Motif de l'écart · ${motif.libelle}`}
          description={`${motif.ecart.natureLabel} : devis ${valeur(motif.ecart.nature, motif.ecart.valeurDevis)}, exécution ${valeur(motif.ecart.nature, motif.ecart.valeurExecution)}. Le motif est tracé avec votre nom, la date et ces valeurs.`}
          footer={<><Button variant="outline" onClick={() => setMotif(null)}>Annuler</Button><Button disabled={envoi || !motif.texte.trim()} onClick={enregistrer}>Enregistrer le motif</Button></>}>
          {motif.ecart.motifs.length > 0 && (
            <ul className="mb-3 space-y-1 text-[12px] text-secondaire">
              {motif.ecart.motifs.map((m, i) => (
                <li key={i}>{formatDateHeure(m.le)} · {m.par} · {valeur(motif.ecart.nature, m.valeurDevis)} → {valeur(motif.ecart.nature, m.valeurExecution)} : {m.texte}</li>
              ))}
            </ul>
          )}
          <textarea rows={3} autoFocus maxLength={1000} aria-label="Motif" value={motif.texte} onChange={(e) => setMotif({ ...motif, texte: e.target.value })}
            placeholder="Exemple : plans d'exécution modifiés par le BET, surface augmentée à la demande du client"
            className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none" />
        </Modal>
      )}
    </div>
  );
}
