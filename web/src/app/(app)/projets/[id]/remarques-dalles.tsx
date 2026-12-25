"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { MessageSquareText, Paperclip } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDateHeure, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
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
  // Les ajouts de cette fenêtre aussi : plusieurs parties d'un onglet lisent le même niveau.
  useActualisation(["type:RemarqueDalle"], charger, { delai: 200, forcer: true });
  const ajouter = useCallback(async (dalleId: string, texte: string) => {
    const r = await api<Remarque>(`/projets/${projetId}/dalles/${dalleId}/remarques`, { method: "POST", body: JSON.stringify({ niveau, texte }) }, { garderSaisie: true });
    setVue((v) => (v && !v.remarques.some((x) => x.id === r.id) ? { ...v, remarques: [...v.remarques, r] } : v));
  }, [projetId, niveau]);
  return vue && { ...vue, code: niveau, ajouter };
}

/** Remarques d'une dalle à un niveau, et leur ajout par le directeur, le chef de projet ou l'ingénieur en chef. Ni modification ni suppression. */
function RemarquesDalle({ dalleId, reference, niveau }: { dalleId: string; reference: string; niveau: RemarquesDuNiveau }) {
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

/** Toutes les remarques d'une dalle, et leur ajout, dans une fenêtre. */
function FenetreRemarques({ dalleId, reference, emplacement, niveau, onClose }: { dalleId: string; reference: string; emplacement?: string; niveau: RemarquesDuNiveau; onClose: () => void }) {
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title={`Remarques · ${reference}`} description={emplacement}
      footer={<Button variant="outline" onClick={onClose}>Fermer</Button>}>
      <div className="max-h-[60vh] overflow-y-auto whitespace-normal text-left font-sans font-normal [overflow-wrap:anywhere]"><RemarquesDalle dalleId={dalleId} reference={reference} niveau={niveau} /></div>
    </Modal>
  );
}

/**
 * Icône des remarques d'une dalle avec leur nombre, sur sa ligne (décidé le 2026-12-22) : un clic les ouvre et permet d'en ajouter.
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
        className={cn("inline-flex h-7 shrink-0 cursor-pointer items-center gap-1 rounded-full px-2 font-display text-[12px] font-bold leading-none max-md:h-9 max-md:px-3",
          nb > 0 ? "bg-gaine text-marine hover:brightness-95" : "bg-neutre-fond text-secondaire hover:text-marine")}>
        <MessageSquareText size={14} aria-hidden />{nb}
      </button>
      {ouvert && <FenetreRemarques dalleId={dalleId} reference={reference} emplacement={emplacement} niveau={niveau} onClose={() => setOuvert(false)} />}
    </>
  );
}

/** Texte coupé à trois lignes, avec « Lire la suite » quand il dépasse. */
function TexteCoupe({ texte }: { texte: string }) {
  const p = useRef<HTMLParagraphElement>(null);
  const [entier, setEntier] = useState(false);
  const [deborde, setDeborde] = useState(false);
  useEffect(() => {
    const e = p.current;
    if (!e || entier) return;
    // Remesuré quand la largeur change ou qu'une partie pliée se déplie.
    const o = new ResizeObserver(() => { if (e.clientHeight > 0) setDeborde(e.scrollHeight > e.clientHeight + 1); });
    o.observe(e);
    return () => o.disconnect();
  }, [texte, entier]);
  return (
    <>
      <p ref={p} className={cn("whitespace-pre-line text-[13px] leading-snug text-texte", !entier && "line-clamp-3")}>{texte}</p>
      {(deborde || entier) && (
        <button type="button" aria-expanded={entier} onClick={() => setEntier(!entier)} className="cursor-pointer py-0.5 text-[12px] font-semibold text-marine hover:underline max-md:py-2">
          {entier ? "Réduire" : "Lire la suite"}
        </button>
      )}
    </>
  );
}

/** Présentation compacte des remarques d'une dalle : les deux dernières, puis toutes dans la fenêtre. Rien sans remarque. */
export function RemarquesCompactes({ dalleId, reference, emplacement, niveau, className }: { dalleId: string | undefined; reference: string; emplacement?: string; niveau: RemarquesDuNiveau | null; className?: string }) {
  const [ouvert, setOuvert] = useState(false);
  const liste = niveau?.remarques.filter((r) => r.dalleId === dalleId) ?? [];
  if (!dalleId || !niveau || (liste.length === 0 && !ouvert)) return null;
  return (
    <div data-remarques-texte={reference} className={cn("min-w-0 whitespace-normal text-left font-sans font-normal [overflow-wrap:anywhere]", className)}>
      <ul className="space-y-1.5">
        {liste.slice(-2).map((r) => (
          <li key={r.id} className="border-l-[3px] border-gaine pl-2.5">
            <div className="text-[11.5px] text-secondaire"><span className="font-semibold text-texte">{r.auteur}</span> · {r.role} · {formatDateHeure(r.date)}</div>
            <TexteCoupe texte={r.texte} />
          </li>
        ))}
      </ul>
      {liste.length > 2 && (
        <button type="button" onClick={() => setOuvert(true)} className="mt-1 cursor-pointer py-0.5 text-[12px] font-semibold text-marine hover:underline max-md:py-2">
          Voir les {liste.length} remarques
        </button>
      )}
      {ouvert && <FenetreRemarques dalleId={dalleId} reference={reference} emplacement={emplacement} niveau={niveau} onClose={() => setOuvert(false)} />}
    </div>
  );
}

export type DalleSimple = { id: string; reference: string; emplacement: string; surface?: number };

/**
 * Remarques du devis, sous la liste des devis (2026-12-25) : les seules dalles commentées, et un bouton d'ajout pour qui peut écrire.
 */
export function RemarquesDuDevis({ dalles, niveau }: { dalles: DalleSimple[]; niveau: RemarquesDuNiveau }) {
  const [ajout, setAjout] = useState(false);
  const commentees = dalles.filter((d) => niveau.remarques.some((r) => r.dalleId === d.id));
  const ecrit = niveau.peutAjouter && dalles.length > 0;
  if (commentees.length === 0 && !ecrit) return null;
  return (
    <div data-remarques-devis className="mt-3 space-y-3 border-t border-bordure pt-3">
      {commentees.map((d) => (
        <div key={d.id}>
          <div className="mb-1 text-[13px]"><span className="font-display font-bold text-marine">{d.reference}</span> <span className="text-secondaire">{d.emplacement}</span></div>
          <RemarquesCompactes dalleId={d.id} reference={d.reference} emplacement={d.emplacement} niveau={niveau} />
        </div>
      ))}
      {ecrit && <Button size="sm" variant="outline" className="max-md:h-11 max-md:w-full" onClick={() => setAjout(true)}><MessageSquareText size={14} />Ajouter une remarque</Button>}
      {ajout && <AjoutRemarque dalles={dalles} niveau={niveau} onClose={() => setAjout(false)} />}
    </div>
  );
}

/** Fenêtre d'ajout : la dalle, puis le texte. Elle reprend la dalle d'un brouillon non envoyé. */
function AjoutRemarque({ dalles, niveau, onClose }: { dalles: DalleSimple[]; niveau: RemarquesDuNiveau; onClose: () => void }) {
  const aUnBrouillon = (id: string) => brouillons.has(`${niveau.code}:${id}`);
  const [dalleId, setDalleId] = useState(() => dalles.find((d) => aUnBrouillon(d.id))?.id ?? (dalles.length === 1 ? dalles[0].id : ""));
  const d = dalles.find((x) => x.id === dalleId);
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title="Ajouter une remarque" description="Choisissez la dalle, puis écrivez."
      footer={<Button variant="outline" onClick={onClose}>Fermer</Button>}>
      <div data-sans-saisie className="max-h-[60vh] space-y-3 overflow-y-auto p-0.5 [overflow-wrap:anywhere]">
        <Select className="w-full max-md:h-11 max-md:text-[16px]" aria-label="Dalle" value={d ? dalleId : ""} onChange={(e) => setDalleId(e.target.value)}>
          <option value="">Choisir une dalle</option>
          {dalles.map((x) => <option key={x.id} value={x.id}>{x.reference} · {x.emplacement}{aUnBrouillon(x.id) && x.id !== dalleId ? " (brouillon)" : ""}</option>)}
        </Select>
        {d && <RemarquesDalle key={d.id} dalleId={d.id} reference={d.reference} niveau={niveau} />}
      </div>
    </Modal>
  );
}

/**
 * Fichiers propres à chaque dalle d'un onglet (contexte « dalle »), une ligne par dalle. Les remarques d'une dalle restent sur sa ligne
 * quand aucune autre partie de l'onglet ne la montre.
 * `fichiersOuverts` : dalle dont les fichiers s'ouvrent d'office (lien venu du menu Étude).
 */
export function DallesDuNiveau({ code, projetId, niveau, dalles, ailleurs, titre, aide, fichiersOuverts, onFermer, lectureSeule, validation }: {
  /** Partie de l'onglet, pour la plier. */
  code: string; projetId: string; niveau: NiveauRemarque; dalles: DalleSimple[]; titre: string; aide?: string;
  /** Dalles dont les remarques se lisent ailleurs dans l'onglet ; null : pas encore connues. */
  ailleurs?: string[] | null;
  fichiersOuverts?: string | null; onFermer?: () => void; lectureSeule?: boolean;
  /** Validation des fichiers pour les plans d'exécution (pré-exécution). */
  validation?: ValidationFichiers;
}) {
  const remarques = useRemarquesDalles(projetId, niveau);
  const [depot, setDepot] = useState<string | null>(fichiersOuverts ?? null);
  useEffect(() => { if (fichiersOuverts) setDepot(fichiersOuverts); }, [fichiersOuverts]);
  const choisie = dalles.find((d) => d.id === depot);
  if (dalles.length === 0) return null;

  const ici = (id: string) => ailleurs !== null && !ailleurs?.includes(id);
  const nbRemarques = remarques?.remarques.filter((r) => ici(r.dalleId)).length ?? 0;
  const aValider = validation && !lectureSeule ? dalles.filter((d) => validation.de(d.id)?.attendue).length : 0;

  return (
    <Partie code={code} titre={titre} aide={aide} badges={<>
      {nbRemarques > 0 && <Badge ton="orange">{nbRemarques} remarque{nbRemarques > 1 ? "s" : ""}</Badge>}
      {aValider > 0 && <Badge ton="orange">{aValider} dalle{aValider > 1 ? "s" : ""} à valider</Badge>}
    </>}>
      <ul className="divide-y divide-bordure border-t border-bordure">
        {dalles.map((d) => {
          const f = validation?.de(d.id);
          return (
            <li key={d.id} className="px-4 py-3 md:px-6">
              <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
                <span className="font-display font-bold text-marine">{d.reference}</span>
                <span className="flex items-center gap-2 text-[13px] text-secondaire">
                  {d.emplacement}{d.surface ? ` · ${formatSurface(d.surface)}` : ""}
                  {ici(d.id) && <IconeRemarques dalleId={d.id} reference={d.reference} emplacement={d.emplacement} niveau={remarques} />}
                </span>
                <EtatFichiers f={f} />
                <span className="ml-auto flex flex-wrap gap-2 max-md:w-full max-md:[&>button]:h-11 max-md:[&>button]:flex-1">
                  <Button size="sm" variant="outline" onClick={() => setDepot(d.id)} aria-label={`Fichiers de la dalle ${d.reference}`}><Paperclip size={14} />{lectureSeule || f?.fige ? "Voir les fichiers" : "Ajouter des fichiers"}{f && <span className="font-display text-[12px] text-secondaire">{f.fichiers}</span>}</Button>
                </span>
              </div>
              {validation && !lectureSeule && <GestesFichiers dalleId={d.id} reference={d.reference} validation={validation} />}
              {ici(d.id) && <RemarquesCompactes className="mt-2" dalleId={d.id} reference={d.reference} emplacement={d.emplacement} niveau={remarques} />}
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
