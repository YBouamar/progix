"use client";

import { useFicheFermee } from "@/lib/fiche";
import { useState } from "react";
import { Check, Undo2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { formatDateHeure } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { Partie } from "@/components/ui/partie";
import { niveauDalle, NomDalle } from "@/components/dalle";

type Avis = { id: string; lettre: string; niveau: "dessin" | "ingenieur"; bons: boolean; motif: string | null; par: string; le: string };
/** Où en sont les plans d'une dalle avant le bureau de contrôle : approbation du dessinateur en chef, puis accord de l'ingénieur d'exécution. */
export type PlansDalle = {
  code: "en_preparation" | "a_approuver" | "a_valider" | "bons" | "renvoyes" | "refuses_bct" | "partis"; label: string; manque: string | null; change: boolean; lettre: string | null; cle: string | null;
  peutApprouver: boolean; peutValider: boolean; peutRenvoyer: boolean; approbation: { par: string; le: string } | null; avis: Avis[];
};
export const TON_PLANS = { en_preparation: "neutre", a_approuver: "orange", a_valider: "orange", bons: "vert", renvoyes: "rouge", refuses_bct: "rouge", partis: "neutre" } as const;

const message = (e: unknown) => e instanceof ApiError ? e.message : "Enregistrement impossible.";
type Geste = "approuver" | "valider";
const donner = (geste: Geste, projetId: string, dalles: { dalleId: string; cle: string | null }[]) => api(`/projets/${projetId}/plans/${geste}`, { method: "POST", body: JSON.stringify({ dalles }) });

/** Ce que l'état des plans veut dire, et ce qui reste à faire. */
function Explication({ p, ingenieur }: { p: PlansDalle; ingenieur: string | null }) {
  const qui = ingenieur ?? "l'ingénieur d'exécution";
  const dernier = p.avis[0];
  if (p.code === "partis") return null;
  if (p.code === "bons") return <p className="mt-1 text-[13px] text-secondaire">Plans {dernier.lettre} déclarés bons pour envoi par {dernier.par} le {formatDateHeure(dernier.le)}. Un fichier changé demanderait une nouvelle validation.</p>;
  if (p.code === "renvoyes") return <p className="mt-1 whitespace-pre-line break-words text-[13px] text-rouge-texte">Renvoyés par {dernier.par} le {formatDateHeure(dernier.le)} : {dernier.motif}</p>;
  if (p.code === "refuses_bct") return <p className="mt-1 text-[13px] text-secondaire">Non validés par le bureau de contrôle : reprenez-les dans une modification, que le dessinateur en chef approuvera et que {qui} validera à leur tour.</p>;
  if (p.code === "en_preparation") return <p className="mt-1 text-[13px] text-secondaire">{p.manque} Une fois les plans prêts, le dessinateur en chef les approuve, puis {qui} les valide avant leur envoi au bureau de contrôle.</p>;
  if (p.code === "a_approuver") return <p className="mt-1 text-[13px] text-secondaire">{p.change ? "Les plans ont changé, ou sont revenus du bureau de contrôle, depuis la dernière approbation. " : ""}Le dessinateur en chef approuve les plans, puis {qui} les déclare bons pour envoi.</p>;
  return <p className="mt-1 text-[13px] text-secondaire">{p.approbation && `Approuvés par ${p.approbation.par} le ${formatDateHeure(p.approbation.le)}. `}{p.change ? "Les plans ont changé, ou sont revenus du bureau de contrôle, depuis la dernière validation. " : ""}L&apos;envoi au bureau de contrôle attend la validation de {qui}.</p>;
}

/** Les deux accords avant le bureau de contrôle : le dessinateur en chef approuve (2026-12-31), puis l'ingénieur d'exécution déclare « bons pour envoi » (2026-12-24). Chacun peut renvoyer les plans avec un motif. */
export function ValidationPlans({ projetId, dalleId, reference, emplacement, plans: p, ingenieur, onChange }: {
  projetId: string; dalleId: string; reference: string; emplacement: string; plans: PlansDalle; ingenieur: string | null; onChange: () => void;
}) {
  const ferme = useFicheFermee();
  const [renvoi, setRenvoi] = useState(false);
  const [motif, setMotif] = useState("");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  if (p.code === "partis" && p.avis.length === 0) return null;
  const agir = async (f: () => Promise<unknown>) => {
    setEnvoi(true); setErreur("");
    try { await f(); setRenvoi(false); setMotif(""); onChange(); } catch (e) { setErreur(message(e)); }
    finally { setEnvoi(false); }
  };
  return (
    <Partie simple code="execution/dalle/validation" titre="Validation des plans" badges={<Badge ton={TON_PLANS[p.code]}>{p.label}</Badge>}>
      <Explication p={p} ingenieur={ingenieur} />
      {!ingenieur && p.code !== "bons" && p.code !== "partis" && <p className="mt-1 text-[13px] font-semibold text-orange-texte">Aucun ingénieur d&apos;exécution n&apos;est affecté au projet : affectez-le en tête de cet onglet.</p>}
      {!ferme && (p.peutApprouver || p.peutValider || p.peutRenvoyer) && (
        <div className="mt-3 flex flex-wrap gap-2 max-md:[&>button]:h-11 max-md:[&>button]:w-full">
          {p.peutApprouver && <Button size="sm" disabled={envoi} onClick={() => agir(() => donner("approuver", projetId, [{ dalleId, cle: p.cle }]))}><Check size={15} />Approuver les plans</Button>}
          {p.peutValider && <Button size="sm" disabled={envoi} onClick={() => agir(() => donner("valider", projetId, [{ dalleId, cle: p.cle }]))}><Check size={15} />Bons pour envoi au bureau de contrôle</Button>}
          {p.peutRenvoyer && <Button size="sm" variant="outline" disabled={envoi} onClick={() => { setErreur(""); setRenvoi(true); }}><Undo2 size={15} />Renvoyer les plans</Button>}
        </div>
      )}
      {erreur && !renvoi && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
      {p.avis.length > 1 && (
        <details className="mt-3 text-[13px]">
          <summary className="cursor-pointer font-semibold text-secondaire">Avis précédents ({p.avis.length - 1})</summary>
          <ul className="mt-1.5 space-y-1 text-secondaire">
            {p.avis.slice(1).map((a) => <li key={a.id} className="break-words">Plans {a.lettre} {!a.bons ? "renvoyés" : a.niveau === "dessin" ? "approuvés" : "bons pour envoi"}, {a.par} le {formatDateHeure(a.le)}{a.motif ? ` : ${a.motif}` : ""}</li>)}
          </ul>
        </details>
      )}
      <Modal open={renvoi} onOpenChange={(o) => { if (!o) { setRenvoi(false); setErreur(""); } }} title={`Renvoyer les plans · ${niveauDalle({ reference, emplacement })}`}
        description="Les dessinateurs de la dalle et le dessinateur en chef sont prévenus. Un dossier terminé se rouvre pour être repris."
        footer={<><Button variant="outline" onClick={() => setRenvoi(false)}>Fermer</Button>
          <Button disabled={envoi || !motif.trim()} onClick={() => agir(() => api(`/projets/${projetId}/plans/renvoyer`, { method: "POST", body: JSON.stringify({ dalleId, motif }) }))}>Renvoyer les plans</Button></>}>
        <label className="block">
          <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Ce qui est à reprendre<span className="text-rouge-vif"> *</span></span>
          <textarea rows={4} autoFocus maxLength={1000} value={motif} onChange={(e) => setMotif(e.target.value)}
            className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm max-md:text-[16px] focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
        </label>
        {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    </Partie>
  );
}

/** Plusieurs dalles prêtes : le dessinateur en chef les approuve, ou l'ingénieur les déclare bonnes, d'un seul geste. */
export function ValiderPlusieurs({ geste, projetId, dalles, onChange }: { geste: Geste; projetId: string; dalles: { dalleId: string; reference: string; emplacement: string; plans: PlansDalle }[]; onChange: () => void }) {
  const approuve = geste === "approuver";
  const ferme = useFicheFermee();
  const prets = (ferme ? [] : dalles).filter((d) => approuve ? d.plans.code === "a_approuver" && d.plans.peutApprouver : d.plans.code === "a_valider" && d.plans.peutValider);
  const [choix, setChoix] = useState<string[] | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  if (prets.length < 2) return null;
  const retenus = prets.filter((d) => choix?.includes(d.dalleId));
  const enregistrer = async () => {
    setEnvoi(true); setErreur("");
    try { await donner(geste, projetId, retenus.map((d) => ({ dalleId: d.dalleId, cle: d.plans.cle }))); setChoix(null); onChange(); }
    catch (e) { setErreur(message(e)); }
    finally { setEnvoi(false); }
  };
  return (
    <>
      <Button size="sm" variant="outline" className="max-md:h-11 max-md:w-full" onClick={() => { setErreur(""); setChoix(prets.map((d) => d.dalleId)); }}><Check size={15} />{approuve ? "Approuver" : "Valider"} les plans de {prets.length} dalles</Button>
      <Modal open={!!choix} onOpenChange={(o) => !o && setChoix(null)} title={approuve ? "Approuver les plans d'exécution" : "Plans bons pour envoi au bureau de contrôle"} description="Les dalles dont les plans sont prêts. Décochez celles que vous n'avez pas encore relues."
        footer={<><Button variant="outline" onClick={() => setChoix(null)}>Fermer</Button><Button disabled={envoi || retenus.length === 0} onClick={enregistrer}>{approuve ? "Approuver" : "Déclarer bons"} ({retenus.length})</Button></>}>
        <ul className="divide-y divide-bordure">
          {prets.map((d) => (
            <li key={d.dalleId}>
              <label className="flex min-h-11 cursor-pointer items-center gap-3 py-2">
                <input type="checkbox" className="h-4 w-4 shrink-0 accent-marine" checked={!!choix?.includes(d.dalleId)} onChange={(e) => setChoix((c) => e.target.checked ? [...(c ?? []), d.dalleId] : (c ?? []).filter((x) => x !== d.dalleId))} />
                <NomDalle reference={d.reference} emplacement={d.emplacement} suite={`plans ${d.plans.lettre}`} />
              </label>
            </li>
          ))}
        </ul>
        {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    </>
  );
}
