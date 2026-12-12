"use client";

import { useCallback, useEffect, useState } from "react";
import { Check, Plus, Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, filtrerDecimal, formatDate, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { Documents } from "@/components/documents";

type EtapeDef = { id: string; libelle: string; nature: string; documentExige: string | null; fonctions: string[] };
type EtapeZone = {
  etapeZoneId: string; etapeId: string; fait: boolean; faitPar: string | null; faitLe: string | null; remarque: string | null;
  documents: number; courante: boolean; peutRealiser: boolean;
};
type Zone = { dalleId: string; reference: string; emplacement: string; surface: number; faites: number; total: number; courante: string | null; etapes: EtapeZone[] };
type Suivi = { activite: { code: string; libelle: string }; etapes: EtapeDef[]; zones: Zone[]; peutDefaire: boolean };
type Niveau = { valeur: number; label: string; actif: boolean };

const message = (e: unknown, defaut = "L'opération a échoué.") => (e instanceof ApiError ? e.message : defaut);
const NATURE: Record<string, string> = {
  fabrication: "Se fait en rattachant des lots de production (bientôt).",
  livraison: "Se fait par le bon de livraison (bientôt).",
  pose: "Se fait par le procès-verbal de fin de pose du chef de chantier (bientôt).",
};

/** Zones d'un projet hors post-tension et leur avancement dans les étapes de l'activité (lot 4 BECOMAR). */
export function ZonesActivite({ projetId, ecriture, lectureSeule }: { projetId: string; ecriture: boolean; lectureSeule: boolean }) {
  const [suivi, setSuivi] = useState<Suivi | null>(null);
  const [niveaux, setNiveaux] = useState<Niveau[]>([]);
  const [erreur, setErreur] = useState("");
  const [ouverte, setOuverte] = useState<string | null>(null);
  const [ajout, setAjout] = useState(false);
  const charger = useCallback(() => {
    api<Suivi>(`/projets/${projetId}/suivi-activite`).then((r) => { setSuivi(r); setErreur(""); }).catch((e) => setErreur(message(e, "Chargement impossible.")));
    api<{ niveaux: Niveau[] }>(`/projets/${projetId}/dalles`).then((r) => setNiveaux(r.niveaux)).catch(() => undefined);
  }, [projetId]);
  useEffect(() => { charger(); }, [charger]);
  const supprimer = async (z: Zone) => {
    setErreur("");
    try { await api(`/projets/${projetId}/dalles/${z.dalleId}`, { method: "DELETE" }); charger(); } catch (e) { setErreur(message(e)); }
  };
  if (!suivi) return erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div> : null;
  const zone = suivi.zones.find((z) => z.dalleId === ouverte) ?? null;
  const total = suivi.zones.reduce((s, z) => s + z.surface, 0);
  return (
    <section className="rounded-xl border border-bordure bg-white">
      <div className="flex flex-wrap items-center gap-3 border-b border-bordure px-5 py-4">
        <div className="mr-auto">
          <h2 className="font-display text-[16px] font-bold">Zones et suivi</h2>
          <p className="text-[13px] text-secondaire">{suivi.activite.libelle} : {suivi.etapes.map((e) => e.libelle).join(", ")}.</p>
        </div>
        {ecriture && <Button variant="outline" onClick={() => setAjout(true)}><Plus size={15} />Ajouter une zone</Button>}
      </div>
      {erreur && <div role="alert" className="mx-5 mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {suivi.zones.length === 0 ? (
        <p className="px-5 py-10 text-center text-secondaire">Aucune zone. Ajoutez les zones ou niveaux du projet : chacune avancera dans les étapes de l&apos;activité.</p>
      ) : (
        <ul className="divide-y divide-bordure">
          {suivi.zones.map((z) => (
            <li key={z.dalleId} className="flex flex-wrap items-center gap-4 px-5 py-3">
              <button type="button" onClick={() => setOuverte(z.dalleId)} className="min-w-0 flex-1 cursor-pointer text-left">
                <div className="font-display font-bold text-marine">{z.reference}</div>
                <div className="text-[13px] text-secondaire">{[z.emplacement, `${z.surface.toLocaleString("fr-FR")} m²`].filter(Boolean).join(" · ")}</div>
              </button>
              <button type="button" onClick={() => setOuverte(z.dalleId)} className="w-64 cursor-pointer text-left" aria-label={`Suivi de la zone ${z.reference}`}>
                <span className="flex items-center gap-0.5">
                  {z.etapes.map((e) => <span key={e.etapeId} className={cn("h-2 flex-1 rounded-sm", e.fait ? "bg-[#1e9e58]" : e.courante && z.faites > 0 ? "bg-marine" : "bg-bordure")} />)}
                  <span className="ml-1.5 font-display text-[12px] font-bold text-secondaire">{z.faites}/{z.total}</span>
                </span>
                <span className={cn("mt-1 block text-[13px] font-semibold", z.courante ? "" : "text-vert-texte")}>{z.courante ?? "Toutes les étapes sont faites"}</span>
              </button>
              <span className="flex gap-1">
                <Button variant="outline" size="sm" onClick={() => setOuverte(z.dalleId)}>Suivi</Button>
                {ecriture && z.faites === 0 && <Button variant="ghost" size="icon" aria-label={`Supprimer la zone ${z.reference}`} onClick={() => supprimer(z)}><Trash2 size={15} /></Button>}
              </span>
            </li>
          ))}
          <li className="px-5 py-2.5 text-[13px] text-secondaire">
            {suivi.zones.length} zone{suivi.zones.length > 1 ? "s" : ""} · {total.toLocaleString("fr-FR")} m² · {suivi.zones.filter((z) => !z.courante).length} terminée(s)
          </li>
        </ul>
      )}
      {zone && <SuiviZone projetId={projetId} suivi={suivi} zone={zone} lectureSeule={lectureSeule} onFermer={() => setOuverte(null)} onChange={charger} />}
      {ajout && <NouvelleZone projetId={projetId} niveaux={niveaux.filter((n) => n.actif)} onFermer={() => setAjout(false)} onFait={() => { setAjout(false); charger(); }} />}
    </section>
  );
}

function NouvelleZone({ projetId, niveaux, onFermer, onFait }: { projetId: string; niveaux: Niveau[]; onFermer: () => void; onFait: () => void }) {
  const [f, setF] = useState({ niveau: String(niveaux[0]?.valeur ?? 0), surface: "", bloc: "", immeuble: "", detail: "" });
  const [erreur, setErreur] = useState("");
  const maj = (p: Partial<typeof f>) => setF((x) => ({ ...x, ...p }));
  const valider = async () => {
    setErreur("");
    try {
      await api(`/projets/${projetId}/dalles`, { method: "POST", body: JSON.stringify({ niveau: Number(f.niveau), surface: lireNombre(f.surface), bloc: f.bloc, immeuble: f.immeuble, detail: f.detail }) });
      onFait();
    } catch (e) { setErreur(e instanceof ApiError && e.errors ? Object.values(e.errors).flat().join(" ") : message(e)); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onFermer()} title="Ajouter une zone" description="Une zone (niveau, bloc) avance dans les étapes de l'activité du projet."
      footer={<><Button variant="outline" onClick={onFermer}>Annuler</Button><Button disabled={!f.surface} onClick={valider}>Ajouter la zone</Button></>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Niveau" required><Select value={f.niveau} onChange={(e) => maj({ niveau: e.target.value })}>{niveaux.map((n) => <option key={n.valeur} value={n.valeur}>{n.label}</option>)}</Select></Field>
        <Field label="Surface (m²)" required><Input inputMode="decimal" value={f.surface} onChange={(e) => maj({ surface: filtrerDecimal(e.target.value) })} /></Field>
        <Field label="Bloc"><Input value={f.bloc} onChange={(e) => maj({ bloc: e.target.value })} /></Field>
        <Field label="Immeuble"><Input value={f.immeuble} onChange={(e) => maj({ immeuble: e.target.value })} /></Field>
        <Field label="Détail" className="sm:col-span-2"><Input value={f.detail} onChange={(e) => maj({ detail: e.target.value })} /></Field>
      </div>
    </Modal>
  );
}

/** Suivi d'une zone : ses étapes dans l'ordre, le document exigé de chacune, et les boutons pour la faire ou la défaire. */
function SuiviZone({ projetId, suivi, zone, lectureSeule, onFermer, onChange }: {
  projetId: string; suivi: Suivi; zone: Zone; lectureSeule: boolean; onFermer: () => void; onChange: () => void;
}) {
  const [erreur, setErreur] = useState("");
  const [remarque, setRemarque] = useState("");
  const [defaire, setDefaire] = useState<{ ez: EtapeZone; libelle: string } | null>(null);
  const derniere = [...zone.etapes].reverse().find((e) => e.fait);
  const faire = async (ez: EtapeZone) => {
    setErreur("");
    try { await api(`/projets/${projetId}/suivi-activite/${ez.etapeZoneId}/faire`, { method: "POST", body: JSON.stringify({ remarque }) }); setRemarque(""); onChange(); }
    catch (e) { setErreur(message(e)); }
  };
  return (
    <Sheet open onOpenChange={(o) => !o && onFermer()} large title={`Zone ${zone.reference}`}
      description={`${suivi.activite.libelle} · ${[zone.emplacement, `${zone.surface.toLocaleString("fr-FR")} m²`].filter(Boolean).join(" · ")} · ${zone.faites}/${zone.total} étapes`}
      footer={<Button variant="outline" onClick={onFermer}>Fermer</Button>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <ol className="space-y-3">
        {suivi.etapes.map((def, i) => {
          const ez = zone.etapes.find((x) => x.etapeId === def.id)!;
          return (
            <li key={def.id} className={cn("rounded-lg border p-4", ez.courante ? "border-marine" : "border-bordure", !ez.fait && !ez.courante && "opacity-70")}>
              <div className="flex flex-wrap items-start gap-3">
                <span className={cn("flex h-7 w-7 shrink-0 items-center justify-center rounded-full font-display text-[13px] font-bold",
                  ez.fait ? "bg-[#1e9e58] text-white" : ez.courante ? "bg-marine text-white" : "bg-fond text-secondaire")}>
                  {ez.fait ? <Check size={15} /> : i + 1}
                </span>
                <div className="min-w-0 flex-1">
                  <div className="font-semibold">{def.libelle}</div>
                  <div className="text-[13px] text-secondaire">
                    {ez.fait ? `Faite le ${formatDate(ez.faitLe!)} par ${ez.faitPar}${ez.remarque ? ` · ${ez.remarque}` : ""}`
                      : `Réalisée par : ${def.fonctions.length ? def.fonctions.join(", ") : "chef de projet"}${def.fonctions.length ? ", ou le chef de projet" : ""}`}
                  </div>
                  {!ez.fait && NATURE[def.nature] && <div className="mt-1 text-[13px] text-attenue">{NATURE[def.nature]}</div>}
                </div>
                {ez.fait ? <Badge ton="vert">Faite</Badge> : ez.courante ? <Badge ton="violet">À faire</Badge> : null}
              </div>
              {def.documentExige && (
                <div className="mt-3 pl-10">
                  <Documents contexte="etape_zone" cibleId={ez.etapeZoneId} titre={`Document exigé : ${def.documentExige}`} compact
                    lectureSeule={lectureSeule || ez.fait} onChange={onChange} aide={ez.fait ? undefined : "À déposer avant de marquer l'étape faite."} />
                </div>
              )}
              {ez.courante && ez.peutRealiser && def.nature === "simple" && (
                <div className="mt-3 flex flex-wrap gap-2 pl-10">
                  <Input className="max-w-sm" placeholder="Remarque (facultative)" value={remarque} onChange={(e) => setRemarque(e.target.value)} aria-label="Remarque" />
                  <Button disabled={!!def.documentExige && ez.documents === 0} onClick={() => faire(ez)}>Marquer « {def.libelle} » faite</Button>
                </div>
              )}
              {ez.fait && suivi.peutDefaire && derniere?.etapeId === def.id && def.nature === "simple" && (
                <div className="mt-2 pl-10">
                  <Button variant="ghost" size="sm" className="text-rouge-texte" onClick={() => setDefaire({ ez, libelle: def.libelle })}>Défaire cette étape</Button>
                </div>
              )}
            </li>
          );
        })}
      </ol>
      {defaire && <Defaire projetId={projetId} ez={defaire.ez} libelle={defaire.libelle} onFermer={() => setDefaire(null)} onFait={() => { setDefaire(null); onChange(); }} />}
    </Sheet>
  );
}

function Defaire({ projetId, ez, libelle, onFermer, onFait }: { projetId: string; ez: EtapeZone; libelle: string; onFermer: () => void; onFait: () => void }) {
  const [motif, setMotif] = useState("");
  const [erreur, setErreur] = useState("");
  const valider = async () => {
    try { await api(`/projets/${projetId}/suivi-activite/${ez.etapeZoneId}/defaire`, { method: "POST", body: JSON.stringify({ motif }) }); onFait(); }
    catch (e) { setErreur(message(e)); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onFermer()} title={`Défaire « ${libelle} »`} description="L'étape redevient à faire. Le motif est noté dans la messagerie du projet."
      footer={<><Button variant="outline" onClick={onFermer}>Retour</Button><Button variant="danger" disabled={!motif.trim()} onClick={valider}>Défaire l&apos;étape</Button></>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <Field label="Motif" required><Input value={motif} onChange={(e) => setMotif(e.target.value)} autoFocus /></Field>
    </Modal>
  );
}
