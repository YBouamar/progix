"use client";

import { useRef, useState } from "react";
import { Paperclip, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { envoyerFichier } from "@/lib/fichiers";
import { formatTaille } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { OptionsCommerciaux } from "@/components/options-commerciaux";
import type { DemandeDetail, ReferentielPlanning } from "./types";

const ZONE = "w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15";

/** Nouvelle demande, ou modification : seul le libellé est obligatoire. Les fichiers se joignent dès la création. */
export function DemandeForm({ demande, referentiel, aujourdhui, onClose, onSaved }: {
  demande: DemandeDetail | null; referentiel: ReferentielPlanning; aujourdhui: string; onClose: () => void;
  /** Avec les noms des fichiers qui n'ont pas pu être déposés. */
  onSaved: (d: DemandeDetail, manques: string[]) => void;
}) {
  const [v, setV] = useState({
    libelle: demande?.libelle ?? "", description: demande?.description ?? "", ville: demande?.ville ?? "", client: demande?.client ?? "",
    commercialId: demande?.commercialId ?? "", entite: demande?.entite ?? "", dateEntree: demande?.dateEntree ?? aujourdhui, remarque: demande?.remarque ?? "",
  });
  const [fichiers, setFichiers] = useState<File[]>([]);
  const [erreurs, setErreurs] = useState<Record<string, string[]>>({});
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState("");
  const champ = useRef<HTMLInputElement>(null);
  const err = (k: string) => erreurs[k]?.[0];
  const poser = (k: keyof typeof v) => (e: { target: { value: string } }) => setV((x) => ({ ...x, [k]: e.target.value }));

  async function enregistrer() {
    setEnvoi("Enregistrement..."); setErreurs({}); setMessage("");
    try {
      const corps = JSON.stringify({ ...v, commercialId: v.commercialId || null, entite: v.entite || null, dateEntree: v.dateEntree || null, version: demande?.version });
      const d = await api<DemandeDetail>(demande ? `/planning/${demande.id}` : "/planning", { method: demande ? "PUT" : "POST", body: corps });
      // La demande existe déjà : un dépôt manqué n'arrête pas les autres, il se refait depuis la demande.
      const manques: string[] = [];
      for (const f of fichiers) {
        setEnvoi(`Envoi de ${f.name}...`);
        await envoyerFichier("demande_planning", d.id, undefined, f).catch(() => manques.push(f.name));
      }
      onSaved(d, manques);
    } catch (e) {
      if (e instanceof ApiError) { setErreurs(e.errors ?? {}); setMessage(e.errors ? "Corrigez les champs signalés." : e.message); }
      setEnvoi("");
    }
  }

  return (
    <Sheet open onOpenChange={(o) => !o && !envoi && onClose()} title={demande ? "Modifier la demande" : "Nouvelle demande"}
      description={demande ? demande.libelle : "Le libellé suffit : le reste se complète quand vous le connaissez."}
      footer={<>
        <Button variant="outline" disabled={!!envoi} onClick={onClose}>Annuler</Button>
        <Button disabled={!!envoi} onClick={enregistrer} className="min-w-0"><span className="truncate">{envoi || (demande ? "Enregistrer" : "Créer la demande")}</span></Button>
      </>}>
      {message && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{message}</div>}
      {demande?.projet && <p className="mb-4 rounded-lg bg-fond px-4 py-3 text-[13px] text-secondaire">Cette demande est devenue le projet {demande.projet.code} : vos changements restent sur la demande, le projet ne change pas.</p>}
      <div className="space-y-5">
        <Field label="Libellé" required error={err("libelle")}>
          <Input autoFocus maxLength={200} value={v.libelle} aria-invalid={!!err("libelle")} onChange={poser("libelle")} />
        </Field>
        <Field label="Description" error={err("description")}>
          <textarea rows={3} maxLength={2000} value={v.description} onChange={poser("description")} className={ZONE} />
        </Field>
        <div className="grid grid-cols-2 gap-4">
          <Field label="Client" error={err("client")}><Input maxLength={200} value={v.client} placeholder="Nom, même provisoire" onChange={poser("client")} /></Field>
          <Field label="Ville" error={err("ville")}><Input maxLength={100} value={v.ville} onChange={poser("ville")} /></Field>
          <Field label="Commercial" error={err("commercialId")}>
            <Select value={v.commercialId} onChange={poser("commercialId")}>
              <option value="">Non renseigné</option>
              <OptionsCommerciaux liste={referentiel.commerciaux} />
              {demande?.commercialId && !referentiel.commerciaux.some((c) => c.id === demande.commercialId) && <option value={demande.commercialId}>{demande.commercial} (inactif)</option>}
            </Select>
          </Field>
          <Field label="Société" error={err("entite")}>
            <Select value={v.entite} onChange={poser("entite")}>
              <option value="">Non renseignée</option>
              {referentiel.entites.map((e) => <option key={e.code} value={e.code}>{e.code} · {e.label}</option>)}
            </Select>
          </Field>
          <Field label="Date d'entrée" error={err("dateEntree")}><Input type="date" value={v.dateEntree} onChange={poser("dateEntree")} /></Field>
        </div>
        <Field label="Remarque" error={err("remarque")}>
          <textarea rows={2} maxLength={2000} value={v.remarque} onChange={poser("remarque")} className={ZONE} />
        </Field>
        {!demande && (
          <div>
            <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Fichiers</div>
            <Button variant="outline" size="sm" onClick={() => champ.current?.click()}><Paperclip size={14} />Joindre des fichiers</Button>
            <input ref={champ} type="file" multiple hidden aria-label="Fichiers de la demande"
              onChange={(e) => { const choisis = Array.from(e.target.files ?? []); setFichiers((l) => [...l, ...choisis]); e.target.value = ""; }} />
            {fichiers.length > 0 && (
              <ul className="mt-2 divide-y divide-bordure rounded-lg border border-bordure px-3">
                {fichiers.map((f, i) => (
                  <li key={`${f.name}-${i}`} className="flex items-center gap-2 py-1.5">
                    <span className="min-w-0 flex-1 truncate">{f.name}</span>
                    <span className="shrink-0 text-[12px] text-secondaire">{formatTaille(f.size)}</span>
                    <Button variant="ghost" size="icon" aria-label={`Retirer ${f.name}`} onClick={() => setFichiers((l) => l.filter((_, n) => n !== i))}><X size={15} /></Button>
                  </li>
                ))}
              </ul>
            )}
          </div>
        )}
      </div>
    </Sheet>
  );
}
