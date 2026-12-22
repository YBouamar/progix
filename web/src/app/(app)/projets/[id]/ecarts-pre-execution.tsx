"use client";

import { useCallback, useEffect, useState } from "react";
import { CircleAlert, MessageSquarePlus } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDateHeure, formatDH, formatNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { IconeRemarques, useRemarquesDalles } from "./remarques-dalles";

type Mesure = { surface: number; ratioActif: number; torons: number; prixM2: number; montantHT: number };
type Motif = { le: string; par: string; texte: string; valeurDevis: number; valeurPreExecution: number };
type Ecart = {
  id: string; dalleId: string | null; nature: "prix" | "torons" | "surface"; natureLabel: string; source: string; sourceLabel: string;
  valeurDevis: number; valeurPreExecution: number; ecart: number; hausse: boolean; justifie: boolean; aSignaler: boolean; detecteLe: string; motifs: Motif[];
};
type Ligne = { dalleId: string; reference: string; emplacement: string; devis: Mesure | null; preExecution: Mesure | null; ecart: Mesure | null; hausse: boolean; ecarts: Ecart[] };
type Comparaison =
  | { disponible: false }
  | {
    disponible: true; devis: { id: string; numero: string; version: number }; preExecution: { etat: string } | null; peutMotiver: boolean; hausses: number;
    dalles: Ligne[]; total: { devis: Mesure; preExecution: Mesure; ecart: Mesure; hausse: boolean; ecarts: Ecart[] } | null; historique: Ecart[];
  };

/** Écart signé, dans la seule convention de l'onglet : devis moins pré-exécution (décidé le 2026-12-11). */
export const signeEcart = (n: number, f: (v: number) => string) => (n > 0 ? "+ " : n < 0 ? "− " : "") + f(Math.abs(n));
const valeur = (nature: Ecart["nature"], v: number) => (nature === "prix" ? formatDH(v) : nature === "surface" ? `${formatNombre(v)} m²` : String(v));

const GRANDEURS: { cle: keyof Mesure; titre: string; format: (v: number) => string }[] = [
  { cle: "surface", titre: "Surface", format: (v) => `${formatNombre(v)} m²` },
  { cle: "ratioActif", titre: "Ratio actif", format: (v) => `${formatNombre(v)} kg/m²` },
  { cle: "torons", titre: "Torons", format: (v) => String(v) },
  { cle: "prixM2", titre: "Prix au m²", format: formatDH },
  { cle: "montantHT", titre: "Montant HT", format: formatDH },
];
const nul = (v: number) => Math.abs(v) < 0.005;

/**
 * Écarts entre le devis validé et la pré-exécution : surface, ratio actif, torons, prix au m² et montant, par dalle et au total.
 * Une dalle plus chère que le devis est mise en rouge, et signalée jusqu'à ce qu'un motif l'explique (qui, quand, valeurs de l'écart).
 */
export function EcartsPreExecution({ projetId, lectureSeule, cle }: { projetId: string; lectureSeule?: boolean; cle?: unknown }) {
  const [c, setC] = useState<Comparaison | null>(null);
  const [erreur, setErreur] = useState("");
  const [motif, setMotif] = useState<{ ecart: Ecart; libelle: string; texte: string } | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const base = `/pre-execution/projet/${projetId}/comparaison`;

  const remarques = useRemarquesDalles(projetId, "pre_execution");
  const charger = useCallback(() => { api<Comparaison>(base).then(setC).catch(() => setErreur("Comparaison avec le devis indisponible.")); }, [base]);
  useEffect(() => { charger(); }, [charger, cle]);

  if (erreur && !motif) return <div role="alert" className="rounded-xl border border-bordure bg-white px-5 py-4 text-[13px] text-secondaire">{erreur}</div>;
  if (!c || !c.disponible) return null;
  const lignes = c.dalles.filter((d) => d.preExecution || d.devis);
  if (!c.preExecution || lignes.length === 0) return null;

  async function enregistrer() {
    if (!motif) return;
    setEnvoi(true); setErreur("");
    try {
      setC(await api<Comparaison>(`${base}/motifs`, { method: "POST", body: JSON.stringify({ dalleId: motif.ecart.dalleId, nature: motif.ecart.nature, motif: motif.texte }) }));
      setMotif(null);
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Enregistrement du motif impossible.");
    } finally { setEnvoi(false); }
  }

  const motiver = c.peutMotiver && !lectureSeule;
  const cheres = lignes.filter((d) => d.hausse);
  const partielles = lignes.some((d) => !d.ecart);

  const Ecarts = ({ ecarts, libelle }: { ecarts: Ecart[]; libelle: string }) => (
    <div className="flex flex-wrap gap-1.5">
      {ecarts.map((e) => (
        <button key={e.id} type="button" disabled={!motiver && e.motifs.length === 0} onClick={() => { setErreur(""); setMotif({ ecart: e, libelle, texte: "" }); }}
          title={e.motifs[0] ? `Motif de ${e.motifs[0].par} le ${formatDateHeure(e.motifs[0].le)} : ${e.motifs[0].texte}` : motiver ? "Ajouter un motif" : undefined}
          className={cn("inline-flex cursor-pointer items-center gap-1 rounded-full px-2 py-0.5 text-[12px] font-semibold hover:underline disabled:cursor-default disabled:no-underline",
            e.aSignaler ? "bg-rouge-fond text-rouge-texte" : e.justifie ? "bg-vert-fond text-vert-texte" : "bg-neutre-fond text-neutre-texte")}>
          {e.nature === "prix" ? "Montant" : e.nature === "torons" ? "Torons" : "Surface"}{e.justifie ? " : motivé" : e.aSignaler ? " : sans motif" : ""}
          {!e.justifie && motiver && <MessageSquarePlus size={12} aria-hidden />}
        </button>
      ))}
    </div>
  );

  /** Une grandeur : l'écart en premier, puis les deux valeurs comparées. */
  const Cellule = ({ g, devis, pre, ecart, fort }: { g: (typeof GRANDEURS)[number]; devis: Mesure | null; pre: Mesure | null; ecart: Mesure | null; fort?: boolean }) => {
    const v = ecart?.[g.cle] ?? 0;
    const prix = g.cle === "montantHT" || g.cle === "prixM2";
    return (
      <td className="whitespace-nowrap px-3 py-2.5 text-right align-top">
        <div>
          <div className={cn("font-display font-bold", prix && "text-[14px]", !ecart || nul(v) ? "font-semibold text-attenue" : prix ? (v < 0 ? "text-rouge-texte" : "text-vert-texte") : "text-orange-texte", fort && "text-[14px]")}>
            {!ecart ? "" : nul(v) ? "Aucun écart" : signeEcart(v, g.format)}
          </div>
          <div className="text-[11.5px] text-secondaire">Devis {devis ? g.format(devis[g.cle]) : "absent"}</div>
          <div className="text-[11.5px] text-secondaire">Pré-exéc. {pre ? g.format(pre[g.cle]) : "absente"}</div>
        </div>
      </td>
    );
  };

  return (
    <section className={cn("rounded-xl border bg-white", cheres.length > 0 ? "border-rouge-vif/60" : "border-bordure")} aria-label="Écarts entre le devis et la pré-exécution">
      <div className="px-4 py-4 md:px-6">
        <div className="flex flex-wrap items-center gap-2">
          <h3 className="text-[15px] font-bold">Écarts devis / pré-exécution</h3>
          <Badge ton="violet">Écart = devis moins pré-exécution</Badge>
        </div>
        <p className="mt-1 text-[13px] text-secondaire">
          Devis validé {c.devis.numero} v{c.devis.version} face à la pré-exécution enregistrée. Un montant négatif, en rouge : la pré-exécution coûte plus cher que le devis.
        </p>
        {cheres.length > 0 && (
          <div role="alert" className="mt-3 flex items-start gap-2 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">
            <CircleAlert size={18} className="mt-px shrink-0" aria-hidden />
            <div>
              <span className="font-bold">{cheres.length === 1 ? "Une dalle est plus chère que le devis" : `${cheres.length} dalles sont plus chères que le devis`} : </span>
              {cheres.map((d) => `${d.reference} (${signeEcart(d.ecart!.montantHT, formatDH)})`).join(", ")}.
              {c.hausses > 0 && <div className="mt-0.5">{c.hausses} hausse{c.hausses > 1 ? "s" : ""} de prix sans motif : le chef de projet et le directeur sont avertis tant qu&apos;aucun motif ne l&apos;explique.</div>}
            </div>
          </div>
        )}
        {c.total && cheres.length === 0 && (
          <div role="status" className="mt-3 rounded-lg bg-vert-fond px-4 py-2.5 text-[13px] text-vert-texte">Aucune dalle ne coûte plus cher que le devis.</div>
        )}
      </div>
      <div className="overflow-x-auto border-t border-bordure">
        <table className="tableau-cartes w-full text-left text-[13px]">
          <thead className="bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-4 py-2 font-semibold">Dalle</th>
              {GRANDEURS.map((g) => <th key={g.cle} className="px-3 py-2 text-right font-semibold">{g.titre}</th>)}
              <th className="px-4 py-2 font-semibold">Motifs</th>
            </tr>
          </thead>
          <tbody>
            {lignes.map((d) => (
              <tr key={d.dalleId} data-plus-chere={d.hausse || undefined} className={cn("border-t border-bordure", d.hausse && "bg-rouge-fond/50 shadow-[inset_4px_0_0_var(--color-rouge-vif)]")}>
                <td className="whitespace-nowrap px-4 py-2.5 align-top">
                  <div>
                    <div className="flex items-center gap-2 font-display font-bold text-marine">{d.reference}<IconeRemarques dalleId={d.dalleId} reference={d.reference} emplacement={d.emplacement} niveau={remarques} /></div>
                    <div className="text-[12px] text-secondaire">{d.emplacement}</div>
                    {d.hausse && <Badge ton="rouge" className="mt-1">Plus chère que le devis</Badge>}
                    {!d.devis && <Badge ton="orange" className="mt-1">Hors devis</Badge>}
                  </div>
                </td>
                {GRANDEURS.map((g) => <Cellule key={g.cle} g={g} devis={d.devis} pre={d.preExecution} ecart={d.ecart} />)}
                <td className="px-4 py-2.5 align-top">{d.ecarts.length > 0 ? <Ecarts ecarts={d.ecarts} libelle={d.reference} /> : d.ecart ? <span className="text-[12px] text-attenue">Rien à motiver</span> : null}</td>
              </tr>
            ))}
          </tbody>
          {c.total && (
            <tfoot>
              <tr className={cn("border-t-2 border-bordure-forte", c.total.hausse ? "bg-rouge-fond" : "bg-fond")}>
                <td className="px-4 py-2.5 align-top font-bold">{partielles ? "Total des dalles comparées" : "Total du projet"}</td>
                {GRANDEURS.map((g) => <Cellule key={g.cle} g={g} devis={c.total!.devis} pre={c.total!.preExecution} ecart={c.total!.ecart} fort />)}
                <td className="px-4 py-2.5 align-top">{c.total.ecarts.length > 0 && <Ecarts ecarts={c.total.ecarts} libelle="Total du projet" />}</td>
              </tr>
            </tfoot>
          )}
        </table>
      </div>
      <p className="border-t border-bordure px-4 py-3 text-[12px] text-attenue md:px-6">
        Torons : tendons × torons du type d&apos;ancrage (un tendon par ancrage, deux ancrages par tendon sur une dalle dont les ancrages sont doublés).
        Total : ratio actif pondéré par la surface, prix moyen au m².
        {partielles && " Une dalle absente du devis ou de la pré-exécution n'entre pas dans le total."}
      </p>
      {c.historique.length > 0 && (
        <details className="border-t border-bordure px-4 py-3 text-[12px] md:px-6">
          <summary className="cursor-pointer font-semibold text-secondaire">Anciens motifs ({c.historique.length})</summary>
          <ul className="mt-2 space-y-1 text-secondaire">
            {c.historique.flatMap((e) => e.motifs.map((m, i) => (
              <li key={`${e.id}-${i}`}>
                {formatDateHeure(m.le)} · {m.par} · {e.dalleId ? c.dalles.find((d) => d.dalleId === e.dalleId)?.reference ?? "Dalle retirée" : "Total du projet"} · {e.natureLabel} ({e.sourceLabel.toLowerCase()}) : {m.texte}
              </li>
            )))}
          </ul>
        </details>
      )}

      {motif && (
        <Modal open onOpenChange={(o) => !o && setMotif(null)} title={`Motif de l'écart · ${motif.libelle}`}
          description={`${motif.ecart.natureLabel} : devis ${valeur(motif.ecart.nature, motif.ecart.valeurDevis)}, pré-exécution ${valeur(motif.ecart.nature, motif.ecart.valeurPreExecution)}, soit ${signeEcart(motif.ecart.ecart, (v) => valeur(motif.ecart.nature, v))}. Le motif est tracé avec votre nom, la date et ces valeurs.`}
          footer={motiver
            ? <><Button variant="outline" onClick={() => setMotif(null)}>Annuler</Button><Button disabled={envoi || !motif.texte.trim()} onClick={enregistrer}>Enregistrer le motif</Button></>
            : <Button variant="outline" onClick={() => setMotif(null)}>Fermer</Button>}>
          {motif.ecart.motifs.length > 0 && (
            <ul className="mb-3 space-y-1 text-[12px] text-secondaire">
              {motif.ecart.motifs.map((m, i) => (
                <li key={i}>{formatDateHeure(m.le)} · {m.par} · devis {valeur(motif.ecart.nature, m.valeurDevis)}, comparé à {valeur(motif.ecart.nature, m.valeurPreExecution)} : {m.texte}</li>
              ))}
            </ul>
          )}
          {motiver && (
            <textarea rows={3} autoFocus maxLength={1000} aria-label="Motif" value={motif.texte} onChange={(e) => setMotif({ ...motif, texte: e.target.value })}
              placeholder="Exemple : plans d'étude modifiés par le BET, surface augmentée à la demande du client"
              className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none" />
          )}
          {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
        </Modal>
      )}
    </section>
  );
}
