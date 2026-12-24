"use client";

import { useRef, useState } from "react";
import { X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { ProjetCombo } from "./projet-combo";
import { nouvelleCle, type Personne, type Priorite, type ProjetChoix, type ReferentielTaches, type Retiree, type TacheDetail } from "./types";

const ZONE = "w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15";

/** Nouvelle tâche, ou modification : seul le titre est obligatoire. */
export function TacheForm({ tache, jour, referentiel, aujourdhui, onClose, onSaved }: {
  tache: TacheDetail | null; /** Échéance proposée à la création. */ jour?: string; referentiel: ReferentielTaches; aujourdhui: string;
  onClose: () => void; onSaved: (t: TacheDetail | Retiree) => void;
}) {
  const { user } = useAuth();
  const moi = user?.id ?? "";
  const [v, setV] = useState({
    titre: tache?.titre ?? "", description: tache?.description ?? "", echeance: tache ? tache.echeance ?? "" : jour ?? "", heure: tache?.heure ?? "",
    priorite: tache?.priorite ?? "normale" as Priorite, responsableId: tache?.responsable.id ?? moi,
  });
  const [projet, setProjet] = useState<ProjetChoix | null>(tache?.projet ?? null);
  const [acteurs, setActeurs] = useState<Personne[]>(tache?.acteurs ?? []);
  const [erreurs, setErreurs] = useState<Record<string, string[]>>({});
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const cle = useRef(nouvelleCle());
  const enCours = useRef(false);
  // Version lue à l'ouverture : le panneau peut se relire derrière le formulaire, la saisie reste celle de cette version.
  const version = useRef(tache?.version);
  const err = (k: string) => erreurs[k]?.[0];
  const poser = (k: keyof typeof v) => (e: { target: { value: string } }) => setV((x) => ({ ...x, [k]: e.target.value }));

  const { personnes } = referentiel;
  const responsableInactif = tache && !personnes.some((p) => p.id === tache.responsable.id) ? tache.responsable : null;
  const retenus = acteurs.filter((a) => a.id !== v.responsableId);
  const libres = personnes.filter((p) => p.id !== v.responsableId && !acteurs.some((a) => a.id === p.id));
  const meRetire = !!tache && tache.createur.id !== moi && v.responsableId !== moi && !retenus.some((a) => a.id === moi);

  async function enregistrer() {
    if (enCours.current) return;
    enCours.current = true;
    setEnvoi(true); setErreurs({}); setMessage("");
    try {
      const corps = JSON.stringify({ ...v, echeance: v.echeance || null, heure: v.echeance ? v.heure || null : null, projetId: projet?.id ?? null, acteurIds: retenus.map((a) => a.id), cle: cle.current, version: version.current });
      onSaved(await api<TacheDetail | Retiree>(tache ? `/taches/${tache.id}` : "/taches", { method: tache ? "PUT" : "POST", body: corps }));
    } catch (e) {
      if (e instanceof ApiError) { setErreurs(e.errors ?? {}); setMessage(e.errors ? "Corrigez les champs signalés." : e.status === 404 ? "Cette tâche ne vous est plus ouverte." : e.message); }
      else setMessage("Enregistrement impossible.");
      enCours.current = false;
      setEnvoi(false);
    }
  }

  return (
    <Sheet open onOpenChange={(o) => !o && !envoi && onClose()} title={tache ? "Modifier la tâche" : "Nouvelle tâche"}
      description={tache ? tache.titre : "Le titre suffit. Seules les personnes de la tâche la verront."}
      footer={<>
        <Button variant="outline" disabled={envoi} onClick={onClose}>Annuler</Button>
        <Button disabled={envoi} onClick={enregistrer}>{envoi ? "Enregistrement..." : tache ? "Enregistrer" : "Créer la tâche"}</Button>
      </>}>
      {message && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{message}</div>}
      <div className="space-y-5">
        <Field label="Titre" required error={err("titre")}><Input autoFocus maxLength={200} value={v.titre} aria-invalid={!!err("titre")} onChange={poser("titre")} /></Field>
        <Field label="Description" error={err("description")}><textarea rows={3} maxLength={2000} value={v.description} onChange={poser("description")} className={ZONE} /></Field>
        <div>
          <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Projet</div>
          <ProjetCombo valeur={projet} onChange={setProjet} invalid={!!err("projetId")} />
          {err("projetId") && <span className="mt-1 block text-[12px] text-rouge-texte">{err("projetId")}</span>}
        </div>
        <div className="grid grid-cols-2 gap-4 sm:grid-cols-3">
          <Field label="Échéance" error={err("echeance")}><Input type="date" value={v.echeance} onChange={poser("echeance")} /></Field>
          <Field label="Heure" error={err("heure")}><Input type="time" value={v.echeance ? v.heure : ""} disabled={!v.echeance} onChange={poser("heure")} /></Field>
          <Field label="Priorité" error={err("priorite")} className="max-sm:col-span-2">
            <Select value={v.priorite} onChange={poser("priorite")}>{referentiel.priorites.map((p) => <option key={p.code} value={p.code}>{p.label}</option>)}</Select>
          </Field>
        </div>
        {v.echeance && v.echeance < aujourdhui && <p role="status" className="text-[13px] text-orange-texte">Cette échéance est déjà passée. Vous pouvez quand même l&apos;enregistrer.</p>}
        <Field label="Responsable" error={err("responsableId")}>
          <Select value={v.responsableId} onChange={poser("responsableId")}>
            {responsableInactif && <option value={responsableInactif.id}>{responsableInactif.nom} (inactif)</option>}
            {[...personnes.filter((p) => p.id === moi), ...personnes.filter((p) => p.id !== moi)].map((p) => <option key={p.id} value={p.id}>{p.id === moi ? `Moi (${p.nom})` : `${p.nom} · ${p.fonction}`}</option>)}
          </Select>
        </Field>
        <div>
          <Field label="Acteurs secondaires" error={err("acteurIds")}>
            <Select value="" onChange={(e) => { const p = libres.find((x) => x.id === e.target.value); if (p) setActeurs((l) => [...l, { id: p.id, nom: p.nom }]); }}>
              <option value="">Ajouter une personne</option>
              {libres.map((p) => <option key={p.id} value={p.id}>{p.nom} · {p.fonction}</option>)}
            </Select>
          </Field>
          {retenus.length > 0 && (
            <ul className="mt-2 flex flex-wrap gap-2">
              {retenus.map((a) => (
                <li key={a.id} className="inline-flex max-w-full items-center gap-1 rounded-full border border-bordure-forte bg-white py-0.5 pl-3 pr-1 text-[13px] font-semibold">
                  <span className="truncate">{a.nom}{personnes.some((p) => p.id === a.id) ? "" : " (inactif)"}</span>
                  <button type="button" aria-label={`Retirer ${a.nom}`} onClick={() => setActeurs((l) => l.filter((x) => x.id !== a.id))}
                    className="cursor-pointer rounded-full p-1.5 text-secondaire hover:bg-neutre-fond hover:text-texte"><X size={14} /></button>
                </li>
              ))}
            </ul>
          )}
          <p className="mt-2 text-[12px] text-secondaire">Ils voient la tâche, la commentent, la commencent et la réalisent.</p>
        </div>
        {meRetire && <p role="status" className="rounded-lg bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">Vous ne serez plus sur cette tâche : après l&apos;enregistrement, vous ne la verrez plus.</p>}
      </div>
    </Sheet>
  );
}
