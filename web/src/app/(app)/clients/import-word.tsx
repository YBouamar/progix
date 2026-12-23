"use client";

import { useEffect, useRef, useState } from "react";
import { FileText, TriangleAlert } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { CHAMPS_COORDONNEES, CHAMPS_MORALE, CHAMPS_PHYSIQUE, type Champ } from "@/lib/informations";
import { FENETRE } from "@/lib/saisie";
import { cn } from "@/lib/utils";
import { PartenaireCombo } from "@/components/partenaire-combo";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { FORM_VIDE, type Compteur, type PartenaireForm } from "./types";

type Lu = {
  document: "fiche" | "contrat"; projet: string | null; client: Record<string, string | null>; signalements: string[];
  partenaires: { type: string; typeLabel: string; nom: string | null; adresse: string | null; telephone: string | null; email: string | null; signalements: string[] }[];
};
type Action = "creer" | "existante" | "ignorer";
type Bloc = { titre: string; action: Action; fiche: PartenaireForm; existante: { id: string | null; nom: string }; notes: string[] };
type Connu = { id: string; nom: string; motif: string; bloquant?: boolean };

const CHAMPS_PARTENAIRE: Champ[] = [{ cle: "raisonSociale", label: "Nom", large: true, requis: true, max: 200 }, ...CHAMPS_COORDONNEES];
const ACTIONS: [Action, string][] = [["creer", "Créer"], ["existante", "Utiliser la fiche existante"], ["ignorer", "Ignorer"]];

/** Fiches déjà connues sous le même identifiant (bloquant), le même nom ou le même téléphone (avertissement). */
function useConnus(f: PartenaireForm) {
  const [connus, setConnus] = useState<Connu[]>([]);
  const nom = (f.nature === "physique" ? `${f.prenom} ${f.nomFamille}` : f.raisonSociale).trim();
  const ice = f.nature === "morale" ? f.ice.replace(/\s/g, "") : "", cin = f.nature === "physique" ? f.cin.replace(/\s/g, "").toUpperCase() : "";
  useEffect(() => {
    let actuel = true;
    const t = setTimeout(async () => {
      const [d, p] = await Promise.all([
        ice || cin ? api<{ doublon: boolean; id: string; nom: string }>(`/partenaires/doublon?${new URLSearchParams(ice ? { ice } : { cin })}`).catch(() => null) : null,
        api<Connu[]>(`/partenaires/doublons-probables?${new URLSearchParams({ nom, telephone: f.telephone })}`).catch(() => [] as Connu[]),
      ]);
      if (actuel) setConnus([...(d?.doublon ? [{ id: d.id, nom: d.nom, motif: ice ? "même ICE" : "même CIN", bloquant: true }] : []), ...p.filter((x) => x.id !== d?.id)]);
    }, 350);
    return () => { actuel = false; clearTimeout(t); };
  }, [nom, ice, cin, f.telephone]);
  return connus;
}

/** Import d'un client depuis sa fiche de renseignement ou son contrat Word : lecture, contrôle à l'écran, puis enregistrement en une fois. */
export function ImportWord({ types, onClose, onImporte }: { types: Compteur[]; onClose: () => void; onImporte: () => void }) {
  const [nomFichier, setNomFichier] = useState("");
  const [lu, setLu] = useState<Lu | null>(null);
  const [blocs, setBlocs] = useState<Bloc[]>([]);
  const [erreurs, setErreurs] = useState<Record<string, string[]>>({});
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const champ = useRef<HTMLInputElement>(null);

  async function lire(f: File) {
    setEnvoi(true); setMessage(""); setErreurs({}); setLu(null); setNomFichier(f.name);
    const corps = new FormData(); corps.append("fichier", f);
    try {
      const res = await fetch("/api/partenaires/import-word", { method: "POST", body: corps, credentials: "include", headers: { "X-Progix-Fenetre": FENETRE } });
      const d = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(d.message ?? (res.status === 413 ? "Le fichier dépasse 5 Mo." : "Lecture du document impossible."));
      const r = d as Lu;
      const recus = Object.fromEntries(Object.entries(r.client).map(([k, v]) => [k, v ?? ""]));
      const vide = { ...FORM_VIDE, nationalite: "" };
      setLu(r);
      setBlocs([
        { titre: "Client", action: "creer", fiche: { ...vide, ...recus, civilite: recus.civilite || "" } as PartenaireForm, existante: { id: null, nom: "" }, notes: r.signalements },
        ...r.partenaires.map((p): Bloc => ({
          titre: p.typeLabel, action: p.nom ? "creer" : "ignorer", existante: { id: null, nom: "" }, notes: p.signalements,
          fiche: { ...vide, type: p.type, nature: "autre", raisonSociale: p.nom ?? "", adresse: p.adresse ?? "", telephone: p.telephone ?? "", email: p.email ?? "" },
        })),
      ]);
    } catch (e) { setMessage(e instanceof Error ? e.message : "Lecture du document impossible."); }
    finally { setEnvoi(false); }
  }

  async function enregistrer() {
    setEnvoi(true); setMessage(""); setErreurs({});
    const versApi = (b: Bloc) => ({
      action: b.action, partenaireId: b.action === "existante" ? b.existante.id : null,
      fiche: b.action === "creer" ? { ...b.fiche, ice: b.fiche.ice.replace(/\s/g, ""), cin: b.fiche.cin.replace(/\s/g, ""), dateNaissance: b.fiche.dateNaissance || null, attestationExpiration: null } : null,
    });
    try {
      await api("/partenaires/import-word/enregistrer", { method: "POST", body: JSON.stringify({ client: versApi(blocs[0]), partenaires: blocs.slice(1).map(versApi) }) });
      onImporte();
    } catch (e) {
      if (e instanceof ApiError) { setErreurs(e.errors ?? {}); setMessage(e.errors ? "Corrigez les champs signalés." : e.message); }
      else setMessage("Enregistrement impossible.");
    } finally { setEnvoi(false); }
  }

  const aCreer = blocs.filter((b) => b.action === "creer").length;
  const maj = (i: number, b: Partial<Bloc>) => setBlocs((x) => x.map((y, j) => (j === i ? { ...y, ...b } : y)));

  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title="Importer une fiche Word"
      description="Fiche de renseignement client ou contrat de personne physique. Rien n'est enregistré avant votre contrôle."
      footer={<>
        <Button variant="outline" onClick={onClose}>Annuler</Button>
        {lu && <Button disabled={envoi || aCreer === 0} onClick={enregistrer}>{envoi ? "Enregistrement..." : aCreer === 0 ? "Rien à créer" : `Créer ${aCreer} fiche${aCreer > 1 ? "s" : ""}`}</Button>}
      </>}>
      <input ref={champ} type="file" accept=".docx" className="hidden" aria-label="Document Word"
        onChange={(e) => { const f = e.target.files?.[0]; if (f) void lire(f); e.target.value = ""; }} />
      <div className="flex flex-wrap items-center gap-3">
        <Button variant="outline" disabled={envoi} onClick={() => champ.current?.click()}><FileText size={15} />{lu ? "Changer de document" : "Choisir un document"}</Button>
        <span className="min-w-0 break-words text-[13px] text-secondaire">{envoi && !lu ? "Lecture en cours..." : nomFichier || "Document .docx, 5 Mo au plus."}</span>
      </div>
      {message && <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{message}</div>}
      {lu && (
        <div className="mt-4 space-y-4">
          <p className="rounded-lg bg-fond px-4 py-3 text-[13px]">
            <strong>{lu.document === "fiche" ? "Fiche de renseignement client" : "Contrat de personne physique"}</strong>
            {lu.projet && <> · Projet cité, non créé : {lu.projet}</>}
          </p>
          {blocs.map((b, i) => (
            <BlocFiche key={i} bloc={b} client={i === 0} types={types} onChange={(x) => maj(i, x)}
              erreur={(k) => erreurs[`${i === 0 ? "client" : `partenaires.${i - 1}`}.${k}`]?.[0]} />
          ))}
        </div>
      )}
    </Sheet>
  );
}

function BlocFiche({ bloc, client, types, onChange, erreur }: {
  bloc: Bloc; client: boolean; types: Compteur[]; onChange: (b: Partial<Bloc>) => void; erreur: (champ: string) => string | undefined;
}) {
  const f = bloc.fiche;
  const connus = useConnus(f);
  const champs = client ? [...(f.nature === "physique" ? CHAMPS_PHYSIQUE : CHAMPS_MORALE), ...CHAMPS_COORDONNEES] : CHAMPS_PARTENAIRE;
  const set = (k: string, v: string) => onChange({ fiche: { ...f, [k]: v } });
  return (
    <section aria-label={bloc.titre} className={cn("rounded-xl border border-bordure p-4", bloc.action === "ignorer" && "bg-fond")}>
      <h3 className="text-[15px] font-bold">{bloc.titre}</h3>
      <div role="radiogroup" aria-label={`Que faire : ${bloc.titre}`} className="mt-2 flex flex-wrap gap-1 rounded-lg border border-bordure-forte bg-white p-0.5">
        {ACTIONS.map(([a, label]) => (
          <button key={a} type="button" role="radio" aria-checked={bloc.action === a} onClick={() => onChange({ action: a })}
            className={cn("min-h-9 flex-auto cursor-pointer rounded-md px-2.5 py-1 text-[13px] font-semibold", bloc.action === a ? "bg-marine text-white" : "text-secondaire")}>{label}</button>
        ))}
      </div>
      {erreur("action") && <p role="alert" className="mt-2 text-[12px] text-rouge-texte">{erreur("action")}</p>}
      {bloc.action !== "ignorer" && connus.length > 0 && (
        <div role="status" className={cn("mt-3 rounded-lg px-3 py-2 text-[13px]", connus[0].bloquant ? "bg-rouge-fond text-rouge-texte" : "bg-orange-fond text-orange-texte")}>
          {connus[0].bloquant ? "Déjà connu, création impossible :" : "Doublon possible :"}
          <ul className="mt-1 space-y-1">
            {connus.map((c) => (
              <li key={c.id} className="flex flex-wrap items-center justify-between gap-2">
                <span className="min-w-0 break-words"><strong>{c.nom}</strong>, {c.motif}</span>
                {bloc.existante.id === c.id && bloc.action === "existante" ? <span className="font-semibold">Fiche choisie</span>
                  : <Button size="sm" variant="outline" onClick={() => onChange({ action: "existante", existante: { id: c.id, nom: c.nom } })}>Utiliser cette fiche</Button>}
              </li>
            ))}
          </ul>
        </div>
      )}
      {bloc.action === "existante" && (
        <div className="mt-3">
          <Field label="Fiche existante" required>
            <PartenaireCombo id={bloc.existante.id} texte={bloc.existante.nom} placeholder="Rechercher un client ou partenaire" onChange={(id, nom) => onChange({ existante: { id, nom } })} />
          </Field>
          <p className="mt-1 text-[12px] text-secondaire">Cette fiche est gardée telle quelle : rien n&apos;y est modifié.</p>
        </div>
      )}
      {bloc.action !== "existante" && bloc.notes.length > 0 && (
        <ul className="mt-3 space-y-1 text-[13px] text-orange-texte">
          {bloc.notes.map((n) => <li key={n} className="flex gap-2"><TriangleAlert size={15} className="mt-0.5 shrink-0" aria-hidden /><span className="min-w-0 break-words">{n}</span></li>)}
        </ul>
      )}
      {bloc.action === "creer" && (
        <div className="mt-3 grid grid-cols-2 gap-3 max-sm:grid-cols-1">
          {client && (
            <Field label="Type" required className="col-span-2 max-sm:col-span-1">
              <Select value={f.type} onChange={(e) => set("type", e.target.value)}>{types.map((t) => <option key={t.type} value={t.type}>{t.label}</option>)}</Select>
            </Field>
          )}
          {champs.map((c) => (
            <Field key={c.cle} label={c.label} required={c.requis} error={erreur(c.cle)} className={c.large ? "col-span-2 max-sm:col-span-1" : undefined}>
              {c.choix ? <Select value={f[c.cle as "civilite"]} onChange={(e) => set(c.cle, e.target.value)}>{!f[c.cle as "civilite"] && <option value="">À préciser</option>}{c.choix.map((x) => <option key={x}>{x}</option>)}</Select>
                : <Input type={c.type} inputMode={c.inputMode} maxLength={c.max} value={f[c.cle as "adresse"]} aria-invalid={!!erreur(c.cle)} onChange={(e) => set(c.cle, e.target.value)} />}
            </Field>
          ))}
        </div>
      )}
    </section>
  );
}
