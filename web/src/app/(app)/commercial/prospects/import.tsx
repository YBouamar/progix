"use client";

import { useRef, useState } from "react";
import { FileDown, Upload } from "lucide-react";
import { cn } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { AffichageCoordonnee } from "../commun/coordonnee";
import type { Coordonnee } from "../commun/types";
import { SOCIETES } from "../commun/libelles";
import { libelleDe, type OptionsProspect } from "./types";

type Ligne = {
  numero: number; raisonSociale: string; contact: string | null; ville: string | null; telephone: Coordonnee; email: Coordonnee;
  produits: string[]; commercialNom: string | null; statut: "a_creer" | "cree" | "doublon" | "partenaire" | "erreur"; message: string;
};
type Resultat = {
  enregistre: boolean; colonnes: string[]; lignes: number; aCreer: number; dejaFiches: number; dejaPartenaires: number; erreurs: number; nonAffectes: number; details: Ligne[];
};

const STATUTS: Record<Ligne["statut"], [string, "vert" | "orange" | "rouge" | "neutre"]> = {
  a_creer: ["À créer", "vert"], cree: ["Créé", "vert"], doublon: ["Déjà présent, ignoré", "orange"], partenaire: ["Déjà dans PROGIX, ignoré", "orange"], erreur: ["Erreur", "rouge"],
};

/**
 * Import de prospects depuis un fichier (application salon, Excel, CSV) : aperçu ligne par ligne sans rien écrire, puis création des lignes
 * « à créer » sur confirmation. Changer la source, le commercial ou la société relance l'aperçu.
 */
export function ImportProspects({ options, onClose, onImporte }: { options: OptionsProspect | null; onClose: () => void; onImporte: () => void }) {
  const d = options?.droits;
  const [fichier, setFichier] = useState<File | null>(null);
  const [source, setSource] = useState("salon");
  const [detail, setDetail] = useState("");
  const [commercialId, setCommercialId] = useState("");
  const [entite, setEntite] = useState("");
  const [r, setR] = useState<Resultat | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const champ = useRef<HTMLInputElement>(null);

  const societe = entite || options?.entiteParDefaut || "";

  const envoyer = async (f: File, confirmer: boolean, surcharge: Partial<{ source: string; entite: string; commercialId: string }> = {}) => {
    setEnvoi(true); setErreur("");
    if (!confirmer) setR(null);
    const corps = new FormData();
    corps.append("fichier", f);
    corps.append("source", surcharge.source ?? source);
    if (detail.trim()) corps.append("sourceDetail", detail.trim());
    const cid = surcharge.commercialId ?? commercialId;
    if (cid) corps.append("commercialId", cid);
    const ent = surcharge.entite ?? entite;
    if (ent) corps.append("entite", ent);
    if (confirmer) corps.append("confirmer", "true");
    try {
      const res = await fetch("/api/commercial/prospects/import", { method: "POST", body: corps, credentials: "include" });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(res.status === 403 ? (data.message ?? "Vous ne pouvez pas importer de prospects.") : data.message ?? "Lecture du fichier impossible.");
      setR(data as Resultat);
      if (confirmer) onImporte();
    } catch (e) { setErreur(e instanceof Error ? e.message : "Lecture du fichier impossible."); }
    finally { setEnvoi(false); }
  };

  // Un réglage change ce qui serait créé : l'aperçu est relu avec le nouveau réglage.
  const regler = (cle: "source" | "entite" | "commercialId", valeur: string) => {
    if (cle === "source") setSource(valeur);
    if (cle === "entite") { setEntite(valeur); setCommercialId(""); }
    if (cle === "commercialId") setCommercialId(valeur);
    if (fichier && !r?.enregistre) envoyer(fichier, false, cle === "entite" ? { entite: valeur, commercialId: "" } : { [cle]: valeur });
  };

  return (
    <Sheet open onOpenChange={(o) => { if (!o && !envoi) onClose(); }} title="Importer des prospects" large
      description="Fichier de l'application salon, Excel ou CSV. Rien n'est enregistré avant votre confirmation.">
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Field label="Source">
          <Select value={source} disabled={r?.enregistre} onChange={(e) => regler("source", e.target.value)}>
            {(options?.sources ?? []).map((s) => <option key={s.code} value={s.code}>{s.libelle}</option>)}
          </Select>
        </Field>
        <Field label="Précision (nom du salon...)"><Input value={detail} maxLength={200} disabled={r?.enregistre} onChange={(e) => setDetail(e.target.value)} /></Field>
        {d?.peutAffecter && (
          <>
            <Field label="Société">
              <Select value={societe} disabled={r?.enregistre} onChange={(e) => regler("entite", e.target.value)}>
                {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
              </Select>
            </Field>
            <Field label="Commercial par défaut">
              <Select value={commercialId} disabled={r?.enregistre} onChange={(e) => regler("commercialId", e.target.value)}>
                <option value="">Selon la colonne du fichier, sinon à affecter</option>
                {(options?.commerciaux ?? []).filter((c) => !c.entite || c.entite === societe).map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
              </Select>
            </Field>
          </>
        )}
      </div>

      <div className="mt-4 flex flex-wrap items-center gap-2">
        <a href="/api/commercial/prospects/import/trame.xlsx" className="inline-flex h-10 items-center gap-2 rounded-lg border border-bordure-forte bg-white px-3.5 text-[13px] font-semibold hover:bg-fond">
          <FileDown size={15} aria-hidden />Télécharger la trame Excel
        </a>
        <input ref={champ} type="file" accept=".xlsx,.csv,.txt" className="hidden"
          onChange={(e) => { const f = e.target.files?.[0]; if (f) { setFichier(f); envoyer(f, false); } e.target.value = ""; }} />
        <Button variant="outline" disabled={envoi || r?.enregistre} onClick={() => champ.current?.click()}><Upload size={15} aria-hidden />{fichier ? "Changer de fichier" : "Choisir un fichier"}</Button>
      </div>
      <p className="mt-2 text-[12px] text-attenue">
        5 Mo et 2000 prospects au plus. Les colonnes se reconnaissent par leur titre, dans n&apos;importe quel ordre. Un nom déjà connu (prospect, client ou partenaire) est ignoré.
      </p>

      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
      {envoi && !r && <p role="status" className="mt-3 text-[13px] text-secondaire">Lecture du fichier...</p>}
      {r && (
        <>
          <div role="status" className={cn("mt-4 rounded-lg px-4 py-3 text-[13px]", r.enregistre ? "bg-vert-fond text-vert-texte" : "bg-fond")}>
            {r.enregistre
              ? <strong>{r.aCreer} prospect(s) créé(s).</strong>
              : <><span className="font-semibold">{fichier?.name}</span> · {r.lignes} ligne(s) lue(s) · <strong>{r.aCreer} à créer</strong></>}
            {r.dejaFiches > 0 && ` · ${r.dejaFiches} déjà présent(s)`}
            {r.dejaPartenaires > 0 && ` · ${r.dejaPartenaires} déjà dans PROGIX`}
            {r.erreurs > 0 && ` · ${r.erreurs} en erreur`}
            {r.nonAffectes > 0 && ` · ${r.nonAffectes} sans commercial (à affecter)`}
          </div>
          {r.colonnes.length > 0 && <p className="mt-2 text-[12px] text-attenue">Colonnes reconnues : {r.colonnes.join(", ")}.</p>}
          <div className="mt-3 overflow-auto rounded-lg border border-bordure">
            <table className="tableau-cartes w-full min-w-[760px] text-left text-[13px]">
              <thead className="sticky top-0 border-b border-bordure bg-fond text-[11px] text-secondaire">
                <tr>
                  <th className="px-3 py-2 font-semibold">Ligne</th><th className="px-3 py-2 font-semibold">Prospect</th><th className="px-3 py-2 font-semibold">Contact</th>
                  <th className="px-3 py-2 font-semibold">Produits</th><th className="px-3 py-2 font-semibold">Commercial</th><th className="px-3 py-2 font-semibold">Contrôle</th>
                </tr>
              </thead>
              <tbody>
                {r.details.map((l) => (
                  <tr key={l.numero} className={cn("border-b border-bordure last:border-0", l.statut === "erreur" && "bg-rouge-fond/40")}>
                    <td className="px-3 py-2 font-display">{l.numero}</td>
                    <td className="px-3 py-2"><div className="font-semibold">{l.raisonSociale || "?"}</div><div className="text-[12px] text-secondaire">{l.ville}</div></td>
                    <td className="px-3 py-2">
                      {l.contact}
                      <div className="text-[12px] text-secondaire"><AffichageCoordonnee c={l.telephone} lien="tel" /></div>
                      <div className="text-[12px] text-secondaire"><AffichageCoordonnee c={l.email} lien="mailto" /></div>
                    </td>
                    <td className="px-3 py-2 text-secondaire">{l.produits.map((c) => libelleDe(options?.produits, c)).join(", ")}</td>
                    <td className="px-3 py-2">{l.commercialNom ?? <span className="text-attenue">À affecter</span>}</td>
                    <td className="px-3 py-2">
                      <Badge ton={STATUTS[l.statut][1]}>{STATUTS[l.statut][0]}</Badge>
                      {l.message && <div className={cn("mt-1 text-[12px]", l.statut === "erreur" ? "text-rouge-texte" : "text-orange-texte")}>{l.message}</div>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {!r.enregistre && <p className="mt-2 text-[12px] text-attenue">Les lignes en erreur et les doublons ne sont pas importées : corrigez le fichier puis rechargez-le, ou saisissez-les à la main.</p>}
        </>
      )}

      <div className="mt-4 flex flex-wrap justify-end gap-2">
        <Button variant="outline" onClick={onClose} disabled={envoi}>{r?.enregistre ? "Fermer" : "Annuler"}</Button>
        {!r?.enregistre && (
          <Button disabled={envoi || !fichier || !r || r.aCreer === 0} onClick={() => fichier && envoyer(fichier, true)}>
            {envoi && r ? "Import en cours..." : `Créer les ${r?.aCreer ?? 0} prospect(s)`}
          </Button>
        )}
      </div>
    </Sheet>
  );
}
