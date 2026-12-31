"use client";

import { useRef, useState } from "react";
import { FileDown, Upload } from "lucide-react";
import { cn, formatDH } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { NomDalle, optionDalle } from "@/components/dalle";
import { ecartsFichier, fusionnerPoutres, type PoutreForm } from "./poutres";
import type { Poutre } from "../types";

type Ligne = Omit<Poutre, "lue" | "prix"> & { ligne: number; id: string | null; reference: string; niveau: string; prix: number | null; valide: boolean; message: string };
type Resultat = { fichier: string; sansDalle: boolean; colonnesIgnorees: string[]; lignes: Ligne[] };
export type DalleImport = { id: string; reference: string; emplacement: string; poutres: PoutreForm[] };

const ent = (n: number) => n.toLocaleString("fr-FR", { maximumFractionDigits: 2 });

/**
 * Import Excel des poutres d'un chiffrage : chaque dalle présente dans le fichier reçoit ses poutres, les autres gardent les leurs.
 * Une poutre de même nom garde son fichier PTTotal. Une seule ligne en erreur et rien n'est importé.
 */
export function ImportPoutres({ base, dalles, onClose, onImporter }: {
  /** Route de la trame et de l'import. */
  base: string; dalles: DalleImport[]; onClose: () => void;
  onImporter: (poutres: Map<string, PoutreForm[]>, types: number[], nombre: number) => void;
}) {
  const [r, setR] = useState<Resultat | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  // Fichier sans colonne « Dalle » (celui du client) : toutes ses poutres vont sur la dalle choisie.
  const [choix, setChoix] = useState(dalles.length === 1 ? dalles[0].id : "");
  const champ = useRef<HTMLInputElement>(null);

  const lire = async (file: File) => {
    setEnvoi(true); setErreur(""); setR(null);
    const corps = new FormData(); corps.append("fichier", file);
    try {
      const res = await fetch(base, { method: "POST", body: corps, credentials: "include" });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.message ?? "Lecture du fichier impossible.");
      setR(data as Resultat);
    } catch (e) { setErreur(e instanceof Error ? e.message : "Lecture du fichier impossible."); }
    finally { setEnvoi(false); }
  };

  const nbErreurs = r?.lignes.filter((l) => !l.valide).length ?? 0;
  const dalleDe = (l: Ligne) => dalles.find((d) => d.id === (r?.sansDalle ? choix : l.id));
  const types = [...new Set(r?.lignes.flatMap((l) => l.systemes.map((s) => s.torons)) ?? [])];
  // Résultat par dalle touchée : les poutres du fichier, et celles qu'il ne reprend pas.
  const touchees = dalles.flatMap((d) => {
    const lues = r?.lignes.filter((l) => l.valide && dalleDe(l)?.id === d.id) ?? [];
    if (lues.length === 0) return [];
    const poutres = fusionnerPoutres(d.poutres, lues);
    return [{ d, poutres, retirees: d.poutres.filter((p) => !poutres.some((x) => x.cle === p.cle)) }];
  });
  const fusion = (l: Ligne) => touchees.find((t) => t.d.id === dalleDe(l)?.id)?.poutres.find((p) => p.nom.toLowerCase() === l.nom.toLowerCase());
  const ecarts = (l: Ligne) => { const p = l.valide ? fusion(l) : undefined; return p ? ecartsFichier(p, [...new Set([...l.systemes, ...(p.lue?.systemes ?? [])].map((s) => s.torons))]) : 0; };
  const retirees = touchees.filter((t) => t.retirees.length > 0);
  const pret = !!r && r.lignes.length > 0 && nbErreurs === 0 && (!r.sansDalle || !!choix);

  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title="Importer les poutres depuis Excel"
      description="Une ligne par poutre. Les dalles présentes dans le fichier reçoivent ses poutres, les autres gardent les leurs.">
      <div className="flex flex-wrap items-center gap-2">
        <a href={`${base}/modele`} className="inline-flex items-center gap-2 rounded-lg border border-bordure-forte bg-white px-3.5 py-2 text-[13px] font-semibold hover:bg-fond"><FileDown size={15} />Télécharger la trame</a>
        <input ref={champ} type="file" accept=".xlsx" className="hidden" onChange={(e) => { const f = e.target.files?.[0]; if (f) lire(f); e.target.value = ""; }} />
        <Button variant="outline" disabled={envoi} onClick={() => champ.current?.click()}><Upload size={15} />{r ? "Changer de fichier" : "Choisir un fichier"}</Button>
      </div>
      <p className="mt-2 text-[12px] text-attenue">La trame est préremplie avec les poutres enregistrées. Le fichier « ancrage poutre » (colonnes NIVEAU, LONGUEUR, ANC, GAINE, WEIGHT) est aussi lu.</p>
      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
      {r && (
        <>
          <div className="mt-4 text-[13px]"><span className="font-semibold">{r.fichier}</span> · {r.lignes.length} poutre(s) lue(s) · {nbErreurs} en erreur</div>
          {r.colonnesIgnorees.length > 0 && <div className="mt-1 text-[12px] text-orange-texte">Colonnes non reconnues, ignorées : {r.colonnesIgnorees.join(", ")}.</div>}
          {r.sansDalle && r.lignes.length > 0 && (
            <label className="mt-3 block text-[13px] font-semibold">Ce fichier n&apos;a pas de colonne « Dalle ». Dalle de ces poutres
              <Select className="mt-1 max-w-md" value={choix} onChange={(e) => setChoix(e.target.value)}>
                <option value="">Choisir la dalle...</option>
                {dalles.map((d) => <option key={d.id} value={d.id}>{optionDalle(d)}</option>)}
              </Select>
            </label>
          )}
          {r.lignes.length === 0 ? <p className="mt-3 text-[13px] text-secondaire">Aucune poutre saisie dans ce fichier.</p> : (
            <div className="mt-3 overflow-x-auto rounded-lg border border-bordure">
              <table className="tableau-cartes w-full text-left text-[13px]">
                <thead className="border-b border-bordure bg-fond text-[11px] text-secondaire">
                  <tr><th className="px-3 py-2 font-semibold">Ligne</th><th className="px-3 py-2 font-semibold">Dalle</th><th className="px-3 py-2 font-semibold">Poutre</th><th className="px-3 py-2 font-semibold">Ancrages et gaine</th><th className="px-3 py-2 text-right font-semibold">Poids kg</th><th className="px-3 py-2 text-right font-semibold">Prix HT</th><th className="px-3 py-2 font-semibold">Contrôle</th></tr>
                </thead>
                <tbody>
                  {r.lignes.map((l) => {
                    const d = dalleDe(l), n = ecarts(l);
                    return (
                      <tr key={l.ligne} className={cn("border-b border-bordure align-top last:border-0", !l.valide && "bg-rouge-fond/40")}>
                        <td className="px-3 py-2 font-display">{l.ligne}</td>
                        <td className="px-3 py-2">{d ? <NomDalle reference={d.reference} emplacement={d.emplacement} /> : l.reference}</td>
                        <td className="px-3 py-2 font-semibold">{l.nom}</td>
                        <td className="px-3 py-2">{l.systemes.map((s) => `S${s.torons} : ${ent(s.ancrages)} ancr., ${ent(s.gaine)} m`).join(" ; ")}</td>
                        <td className="px-3 py-2 text-right font-display">{ent(l.poids)}</td>
                        <td className="whitespace-nowrap px-3 py-2 text-right font-display">{l.prix === null ? "" : formatDH(l.prix)}</td>
                        <td className="px-3 py-2">
                          <Badge ton={l.valide ? "vert" : "rouge"}>{l.valide ? "Valide" : "Erreur"}</Badge>
                          {l.message && <div className="mt-1 text-[12px] text-rouge-texte">{l.message}</div>}
                          {n > 0 && <div className="mt-1 text-[12px] text-orange-texte">{n} valeur{n > 1 ? "s" : ""} différente{n > 1 ? "s" : ""} du fichier PTTotal</div>}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
          {nbErreurs > 0 && <div role="alert" className="mt-2 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">Rien n&apos;est importé tant qu&apos;une ligne est en erreur : corrigez le fichier puis rechargez-le.</div>}
          {retirees.length > 0 && nbErreurs === 0 && (
            <div className="mt-2 rounded-lg bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
              {retirees.map((t) => <div key={t.d.id}>Absentes du fichier, retirées de {optionDalle(t.d)} : {t.retirees.map((p) => p.nom).join(", ")}.</div>)}
            </div>
          )}
          <p className="mt-2 text-[12px] text-attenue">L&apos;import remplit la grille ; il reste à l&apos;enregistrer.</p>
        </>
      )}
      <div className="mt-4 flex justify-end gap-2">
        <Button variant="outline" onClick={onClose}>Annuler</Button>
        <Button disabled={!pret} onClick={() => onImporter(new Map(touchees.map((t) => [t.d.id, t.poutres])), types, r!.lignes.length)}>Importer les poutres</Button>
      </div>
    </Sheet>
  );
}
