"use client";

import { useRef, useState } from "react";
import { FileDown, Upload } from "lucide-react";
import { cn, formatNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { SOCIETES } from "../commun/libelles";
import { TH, THEAD } from "./commun";
import type { ResultatImportCa, StatutImportCa } from "./types";

const STATUTS: Record<StatutImportCa, [string, "vert" | "orange" | "rouge" | "neutre"]> = {
  a_importer: ["À importer", "vert"], a_remplacer: ["À remplacer", "orange"], deja_importe: ["Déjà importé, ignoré", "neutre"], inconnu: ["Client inconnu", "rouge"], erreur: ["Erreur", "rouge"],
};

/**
 * Import du CA historique d'avant PROGIX (décision D9) : aperçu ligne par ligne sans rien écrire, puis enregistrement sur confirmation.
 * Un client et une année déjà importés sont ignorés, sauf avec « remplacer ». Changer la société ou « remplacer » relance l'aperçu.
 */
export function ImportHistorique({ entiteInitiale, limiteA, onClose, onImporte }: { entiteInitiale: string; limiteA?: string | null; onClose: () => void; onImporte: () => void }) {
  const [fichier, setFichier] = useState<File | null>(null);
  const [entite, setEntite] = useState(limiteA ?? entiteInitiale);
  const [remplacer, setRemplacer] = useState(false);
  const [r, setR] = useState<ResultatImportCa | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const champ = useRef<HTMLInputElement>(null);

  const envoyer = async (f: File, confirmer: boolean, ent = entite, rem = remplacer) => {
    setEnvoi(true); setErreur("");
    if (!confirmer) setR(null);
    const corps = new FormData();
    corps.append("fichier", f); corps.append("entite", ent);
    if (rem) corps.append("remplacer", "true");
    if (confirmer) corps.append("confirmer", "true");
    try {
      const res = await fetch("/api/commercial/chiffre-affaires/historique", { method: "POST", body: corps, credentials: "include" });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(res.status === 403 ? (data.message ?? "Vous ne pouvez pas importer de CA historique.") : data.message ?? "Lecture du fichier impossible.");
      setR(data as ResultatImportCa);
      if (confirmer) onImporte();
    } catch (e) { setErreur(e instanceof Error ? e.message : "Lecture du fichier impossible."); }
    finally { setEnvoi(false); }
  };

  const regler = (cle: "entite" | "remplacer", valeur: string | boolean) => {
    const ent = cle === "entite" ? String(valeur) : entite, rem = cle === "remplacer" ? Boolean(valeur) : remplacer;
    if (cle === "entite") setEntite(ent); else setRemplacer(rem);
    if (fichier && !r?.confirme) envoyer(fichier, false, ent, rem);
  };

  const aEcrire = r ? r.aImporter + r.aRemplacer : 0;
  return (
    <Sheet open onOpenChange={(o) => { if (!o && !envoi) onClose(); }} title="Importer le CA historique" large
      description="CA commercial HT d'avant PROGIX, par client et par année. Rien n'est enregistré avant votre confirmation.">
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        <Field label="Société">
          <Select value={entite} disabled={!!limiteA || r?.confirme} onChange={(e) => regler("entite", e.target.value)}>
            {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
          </Select>
        </Field>
        <label className="flex items-end gap-2 pb-2.5 text-[13px]">
          <input type="checkbox" className="size-4" checked={remplacer} disabled={r?.confirme} onChange={(e) => regler("remplacer", e.target.checked)} />
          Remplacer les montants déjà importés
        </label>
      </div>

      <div className="mt-4 flex flex-wrap items-center gap-2">
        <a href="/api/commercial/chiffre-affaires/historique/trame.xlsx" className="inline-flex h-10 items-center gap-2 rounded-lg border border-bordure-forte bg-white px-3.5 text-[13px] font-semibold hover:bg-fond">
          <FileDown size={15} aria-hidden />Télécharger la trame Excel
        </a>
        <input ref={champ} type="file" accept=".xlsx,.csv,.txt" className="hidden"
          onChange={(e) => { const f = e.target.files?.[0]; if (f) { setFichier(f); envoyer(f, false); } e.target.value = ""; }} />
        <Button variant="outline" disabled={envoi || r?.confirme} onClick={() => champ.current?.click()}><Upload size={15} aria-hidden />{fichier ? "Changer de fichier" : "Choisir un fichier"}</Button>
      </div>
      <p className="mt-2 text-[12px] text-attenue">
        5 Mo et 5000 montants au plus. Une colonne par année (« CA 2023 », « 2024 ») ou des colonnes « Année » et « Montant ». Le client se reconnaît par son code client de la société, sinon par son nom exact.
        Un montant vide ou nul est ignoré ; plusieurs lignes du même client et de la même année s&apos;additionnent.
      </p>

      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
      {envoi && !r && <p role="status" className="mt-3 text-[13px] text-secondaire">Lecture du fichier...</p>}
      {r && (
        <>
          <div role="status" className={cn("mt-4 rounded-lg px-4 py-3 text-[13px]", r.confirme ? "bg-vert-fond text-vert-texte" : "bg-fond")}>
            {r.confirme
              ? <strong>{r.importes} ligne(s) de CA historique enregistrée(s).</strong>
              : <><span className="font-semibold">{fichier?.name}</span> · <strong>{r.aImporter} à importer</strong>{r.aRemplacer > 0 && ` · ${r.aRemplacer} à remplacer`}</>}
            {r.dejaImportes > 0 && ` · ${r.dejaImportes} déjà importé(s)`}
            {r.inconnus > 0 && ` · ${r.inconnus} client(s) inconnu(s)`}
            {r.erreurs > 0 && ` · ${r.erreurs} en erreur`}
          </div>
          <div className="mt-3 overflow-auto rounded-lg border border-bordure">
            <table className="tableau-cartes w-full min-w-[760px] text-left text-[13px]">
              <thead className={THEAD}>
                <tr><th className={TH}>Ligne</th><th className={TH}>Client</th><th className={TH}>Année</th><th className={`${TH} text-right`}>Montant HT</th><th className={TH}>Contrôle</th></tr>
              </thead>
              <tbody>
                {r.lignes.map((l) => (
                  <tr key={l.numeros.join("-")} className={cn("border-b border-bordure last:border-0", (l.statut === "erreur" || l.statut === "inconnu") && "bg-rouge-fond/40")}>
                    <td className="px-3 py-2 font-display">{l.numeros.join(", ")}</td>
                    <td className="px-3 py-2"><div className="font-semibold">{l.client || l.libelle || "?"}</div>{l.client && l.libelle && l.libelle !== l.client && <div className="text-[12px] text-secondaire">{l.libelle}</div>}</td>
                    <td className="px-3 py-2 font-display">{l.annee ?? ""}</td>
                    <td className="px-3 py-2 text-right font-display">{l.montant === null ? "" : formatNombre(l.montant)}</td>
                    <td className="px-3 py-2">
                      <Badge ton={STATUTS[l.statut][1]}>{STATUTS[l.statut][0]}</Badge>
                      {l.message && <div className={cn("mt-1 text-[12px]", l.statut === "erreur" || l.statut === "inconnu" ? "text-rouge-texte" : "text-secondaire")}>{l.message}</div>}
                      {l.avertissement && <div className="mt-1 text-[12px] text-orange-texte">{l.avertissement}</div>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {!r.confirme && <p className="mt-2 text-[12px] text-attenue">Les lignes en erreur, les clients inconnus et les montants déjà importés ne sont pas enregistrés : corrigez le fichier puis rechargez-le.</p>}
        </>
      )}

      <div className="mt-4 flex flex-wrap justify-end gap-2">
        <Button variant="outline" onClick={onClose} disabled={envoi}>{r?.confirme ? "Fermer" : "Annuler"}</Button>
        {!r?.confirme && (
          <Button disabled={envoi || !fichier || !r || aEcrire === 0} onClick={() => fichier && envoyer(fichier, true)}>
            {envoi && r ? "Import en cours..." : `Importer ${aEcrire} ligne(s)`}
          </Button>
        )}
      </div>
    </Sheet>
  );
}
