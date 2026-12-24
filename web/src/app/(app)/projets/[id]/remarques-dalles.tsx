"use client";

import { useCallback, useEffect, useState } from "react";
import { MessageSquareText, Paperclip } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDateHeure, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Documents } from "@/components/documents";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { EtatFichiers, GestesFichiers, type ValidationFichiers } from "./fichiers-dalles";
import { Partie } from "@/components/ui/partie";

/** Niveau d'une remarque de dalle : l'onglet où elle s'écrit et se lit. */
export type NiveauRemarque = "devis" | "pre_execution" | "execution";
type Remarque = { id: string; dalleId: string; auteur: string; role: string; date: string; texte: string };
/** Textes en cours, par niveau et par dalle : un onglet rechargé par la modification d'un collègue ne les efface pas. */
const brouillons = new Map<string, string>();
export type RemarquesDuNiveau = { code: NiveauRemarque; remarques: Remarque[]; peutAjouter: boolean; ajouter: (dalleId: string, texte: string) => Promise<void> };

/** Remarques d'un niveau pour toutes les dalles du projet, tenues à jour en direct. Null tant qu'elles ne sont pas lues, ou sans accès au niveau. */
export function useRemarquesDalles(projetId: string | undefined, niveau: NiveauRemarque): RemarquesDuNiveau | null {
  const [vue, setVue] = useState<{ peutAjouter: boolean; remarques: Remarque[] } | null>(null);
  const charger = useCallback(() => {
    if (projetId) api<{ peutAjouter: boolean; remarques: Remarque[] }>(`/projets/${projetId}/remarques-dalles?niveau=${niveau}`).then(setVue).catch(() => setVue(null));
  }, [projetId, niveau]);
  useEffect(() => { charger(); }, [charger]);
  useActualisation(["type:RemarqueDalle"], (dIci) => { if (!dIci) charger(); }, { delai: 200, forcer: true });
  const ajouter = useCallback(async (dalleId: string, texte: string) => {
    const r = await api<Remarque>(`/projets/${projetId}/dalles/${dalleId}/remarques`, { method: "POST", body: JSON.stringify({ niveau, texte }) }, { garderSaisie: true });
    setVue((v) => (v && !v.remarques.some((x) => x.id === r.id) ? { ...v, remarques: [...v.remarques, r] } : v));
  }, [projetId, niveau]);
  return vue && { ...vue, code: niveau, ajouter };
}

/** Remarques d'une dalle à un niveau, et leur ajout par le directeur, le chef de projet ou l'ingénieur en chef. Ni modification ni suppression. */
export function RemarquesDalle({ dalleId, reference, niveau }: { dalleId: string; reference: string; niveau: RemarquesDuNiveau }) {
  const cle = `${niveau.code}:${dalleId}`;
  const [texte, ecrire] = useState(() => brouillons.get(cle) ?? "");
  const setTexte = (t: string) => { ecrire(t); if (t) brouillons.set(cle, t); else brouillons.delete(cle); };
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const liste = niveau.remarques.filter((r) => r.dalleId === dalleId);

  async function publier() {
    setEnvoi(true); setErreur("");
    try { await niveau.ajouter(dalleId, texte.trim()); setTexte(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); }
    finally { setEnvoi(false); }
  }

  return (
    <div data-sans-saisie>
      {liste.length === 0 ? <p className="text-[13px] text-attenue">Aucune remarque sur cette dalle.</p> : (
        <ul className="space-y-2">
          {liste.map((r) => (
            <li key={r.id} className="rounded-lg border-l-[3px] border-gaine bg-fond px-3 py-2">
              <div className="text-[12px] text-secondaire"><span className="font-semibold text-texte">{r.auteur}</span> · {r.role} · {formatDateHeure(r.date)}</div>
              <p className="mt-0.5 whitespace-pre-line break-words text-[13.5px]">{r.texte}</p>
            </li>
          ))}
        </ul>
      )}
      {niveau.peutAjouter && (
        <div className="mt-2">
          <textarea rows={2} maxLength={2000} aria-label={`Remarque sur la dalle ${reference}`} placeholder="Ajouter une remarque sur cette dalle" value={texte} onChange={(e) => setTexte(e.target.value)}
            className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm max-md:text-[16px] focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
          {erreur && <div role="alert" className="mt-1 text-[13px] text-rouge-texte">{erreur}</div>}
          <div className="mt-1.5 flex items-center justify-between gap-3">
            <span className="text-[12px] text-attenue">Signée de votre nom et datée. Elle ne se modifie ni ne se supprime.</span>
            <Button size="sm" disabled={envoi || !texte.trim()} onClick={publier}>Ajouter</Button>
          </div>
        </div>
      )}
    </div>
  );
}

/**
 * Icône des remarques d'une dalle avec leur nombre, dans une ligne de tableau (décidé le 2026-12-22) : un clic les ouvre et permet d'en ajouter.
 * Absente pour qui ne peut pas écrire quand la dalle n'en a aucune.
 */
export function IconeRemarques({ dalleId, reference, emplacement, niveau }: { dalleId: string | undefined; reference: string; emplacement?: string; niveau: RemarquesDuNiveau | null }) {
  const [ouvert, setOuvert] = useState(false);
  if (!dalleId || !niveau) return null;
  const nb = niveau.remarques.filter((r) => r.dalleId === dalleId).length;
  if (nb === 0 && !niveau.peutAjouter) return null;
  const titre = nb === 0 ? "Ajouter une remarque" : `${nb} remarque${nb > 1 ? "s" : ""}`;
  return (
    <>
      <button type="button" onClick={() => setOuvert(true)} title={titre} aria-label={`${titre}, dalle ${reference}`} data-remarques={nb}
        className={cn("inline-flex h-7 cursor-pointer items-center gap-1 rounded-full px-2 font-display text-[12px] font-bold leading-none max-md:h-9 max-md:px-3",
          nb > 0 ? "bg-gaine text-marine hover:brightness-95" : "bg-neutre-fond text-secondaire hover:text-marine")}>
        <MessageSquareText size={14} aria-hidden />{nb}
      </button>
      {ouvert && (
        <Modal open onOpenChange={(o) => !o && setOuvert(false)} title={`Remarques · ${reference}`} description={emplacement}
          footer={<Button variant="outline" onClick={() => setOuvert(false)}>Fermer</Button>}>
          <div className="max-h-[60vh] overflow-y-auto whitespace-normal text-left font-sans"><RemarquesDalle dalleId={dalleId} reference={reference} niveau={niveau} /></div>
        </Modal>
      )}
    </>
  );
}

export type DalleSimple = { id: string; reference: string; emplacement: string; surface?: number };

/**
 * Dalles d'un onglet avec leurs remarques et, si demandé, leurs fichiers (contexte « dalle ») : une ligne par dalle, dépliable.
 * `fichiersOuverts` : dalle dont les fichiers s'ouvrent d'office (lien venu du menu Étude).
 */
export function DallesDuNiveau({ code, projetId, niveau, dalles, titre, aide, fichiers, fichiersOuverts, onFermer, lectureSeule, validation }: {
  /** Partie de l'onglet, pour la plier. */
  code: string; projetId: string; niveau: NiveauRemarque; dalles: DalleSimple[]; titre: string; aide?: string;
  fichiers?: boolean; fichiersOuverts?: string | null; onFermer?: () => void; lectureSeule?: boolean;
  /** Validation des fichiers pour les plans d'exécution (pré-exécution). */
  validation?: ValidationFichiers;
}) {
  const remarques = useRemarquesDalles(projetId, niveau);
  const [ouverte, setOuverte] = useState<string | null>(null);
  const [depot, setDepot] = useState<string | null>(fichiersOuverts ?? null);
  useEffect(() => { if (fichiersOuverts) setDepot(fichiersOuverts); }, [fichiersOuverts]);
  const choisie = dalles.find((d) => d.id === depot);
  if (dalles.length === 0 || (!fichiers && !remarques)) return null;
  // Rien à lire ni à écrire : la section ne s'affiche pas pour qui consulte seulement.
  if (!fichiers && remarques && !remarques.peutAjouter && remarques.remarques.length === 0) return null;

  const aValider = validation && !lectureSeule ? dalles.filter((d) => validation.de(d.id)?.attendue).length : 0;

  return (
    <Partie code={code} titre={titre} aide={aide} badges={<>
      {(remarques?.remarques.length ?? 0) > 0 && <Badge ton="orange">{remarques!.remarques.length} remarque{remarques!.remarques.length > 1 ? "s" : ""}</Badge>}
      {aValider > 0 && <Badge ton="orange">{aValider} dalle{aValider > 1 ? "s" : ""} à valider</Badge>}
    </>}>
      <ul className="divide-y divide-bordure border-t border-bordure">
        {dalles.map((d) => {
          const nb = remarques?.remarques.filter((r) => r.dalleId === d.id).length ?? 0;
          const f = validation?.de(d.id);
          return (
            <li key={d.id} className="px-4 py-3 md:px-6">
              <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
                <span className="font-display font-bold text-marine">{d.reference}</span>
                <span className="text-[13px] text-secondaire">{d.emplacement}{d.surface ? ` · ${formatSurface(d.surface)}` : ""}</span>
                <EtatFichiers f={f} />
                <span className="ml-auto flex flex-wrap gap-2 max-md:w-full max-md:[&>button]:h-11 max-md:[&>button]:flex-1">
                  {fichiers && <Button size="sm" variant="outline" onClick={() => setDepot(d.id)} aria-label={`Fichiers de la dalle ${d.reference}`}><Paperclip size={14} />{lectureSeule || f?.fige ? "Voir les fichiers" : "Ajouter des fichiers"}{f && <span className="font-display text-[12px] text-secondaire">{f.fichiers}</span>}</Button>}
                  {remarques && (remarques.peutAjouter || nb > 0) && (
                    <Button size="sm" variant="outline" aria-expanded={ouverte === d.id} onClick={() => setOuverte(ouverte === d.id ? null : d.id)}>
                      <MessageSquareText size={14} />Remarques
                      <span className={cn("rounded-full px-1.5 font-display text-[12px]", nb > 0 ? "bg-gaine text-marine" : "bg-neutre-fond text-secondaire")}>{nb}</span>
                    </Button>
                  )}
                </span>
              </div>
              {validation && !lectureSeule && <GestesFichiers dalleId={d.id} reference={d.reference} validation={validation} />}
              {/* Une dalle commentée montre ses remarques sans qu'on ait à les chercher. */}
              {remarques && (ouverte === d.id || (nb > 0 && ouverte === null)) && <div className="mt-3"><RemarquesDalle dalleId={d.id} reference={d.reference} niveau={remarques} /></div>}
            </li>
          );
        })}
      </ul>
      {choisie && <FichiersDalle dalle={choisie} lectureSeule={lectureSeule || validation?.de(choisie.id)?.fige} onChange={validation?.relire} onClose={() => { setDepot(null); onFermer?.(); }} />}
    </Partie>
  );
}

/** Fichiers propres à une dalle (plans, notes, pièces diverses). */
export function FichiersDalle({ dalle, lectureSeule, onClose, onChange }: { dalle: DalleSimple; lectureSeule?: boolean; onClose: () => void; onChange?: () => void }) {
  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title={`Fichiers de la dalle ${dalle.reference}`}
      description="Plans et autres pièces propres à cette dalle. Tous les rôles peuvent en déposer ; le dépositaire, le chef de projet et le directeur peuvent les supprimer.">
      <Documents compact contexte="dalle" cibleId={dalle.id} titre="Fichiers" lectureSeule={lectureSeule} onChange={onChange} />
    </Sheet>
  );
}
