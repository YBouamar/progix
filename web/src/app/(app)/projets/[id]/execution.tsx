"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { ChevronDown, FileText, MessageSquareText } from "lucide-react";
import { api } from "@/lib/api";
import { cn, formatDate, formatSurface } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Documents } from "@/components/documents";
import { SignatureDoc } from "@/components/signature-doc";
import { ContenuExecution, type Etat, TON } from "../../execution/fiche";
import { CreationBordereauBct, type PreparationCourrier } from "./courriers";
import { IngenieurProjet } from "./ingenieur-execution";
import { RemarquesDalle, type RemarquesDuNiveau, useRemarquesDalles } from "./remarques-dalles";
import { SuiviDalle } from "./suivi";
import { VersionsPlans } from "./versions";

export type DalleSuivie = { id: string; reference: string; bloc: string | null; immeuble: string | null; niveauLabel: string; surface: number; dessinateur: string | null; etapesFaites: number; etape: string };
export const emplacement = (d: Pick<DalleSuivie, "bloc" | "immeuble" | "niveauLabel">) => [d.bloc, d.immeuble, d.niveauLabel].filter(Boolean).join(" · ");

type Plans = { dalleId: string; etat: Etat; etatLabel: string; dossier: string | null; envoyeLe: string | null };
type Resume = { dossiers: boolean; dalles: Plans[] };
type Bordereau = { courrier: { id: string; numero: string; dateCourrier: string; modification: boolean; emisPar: string; signePar: string | null; signeLe: string | null; annule: boolean }; dalles: string[] };
export type Bordereaux = { peutCreer: boolean; preparation: PreparationCourrier; bordereaux: Bordereau[] };

/**
 * Onglet Exécution (décidé le 2026-12-22) : l'ingénieur d'exécution du projet puis, dalle par dalle, ses fichiers, ses plans d'exécution (étape 1),
 * leur envoi au bureau de contrôle avec le bordereau, et la validation du BCT (étape 2). Les droits de chaque action sont ceux d'avant.
 */
export function ExecutionProjet({ projetId, dalles, ouverte, onOuvrir, lectureSeule, onChange }: {
  projetId: string; dalles: DalleSuivie[] | null; ouverte: string | null; onOuvrir: (dalleId: string | null) => void; lectureSeule: boolean; onChange: () => void;
}) {
  const [resume, setResume] = useState<Resume | null>(null);
  const [bordereaux, setBordereaux] = useState<Bordereaux | null>(null);
  const remarques = useRemarquesDalles(projetId, "execution");
  const charger = useCallback(() => {
    api<Resume>(`/projets/${projetId}/execution`).then(setResume).catch(() => undefined);
    // Refusé aux fonctions qui n'établissent ni ne lisent les courriers : la section ne s'affiche pas.
    api<Bordereaux>(`/projets/${projetId}/bordereau-bct`).then(setBordereaux).catch(() => setBordereaux(null));
  }, [projetId]);
  useEffect(() => { charger(); }, [charger]);

  return (
    <>
      <IngenieurProjet projetId={projetId} role="ingenieur" lectureSeule={lectureSeule} />
      <section className="mt-5 rounded-xl border border-bordure bg-white">
        <div className="px-4 py-4 md:px-6">
          <h3 className="text-[15px] font-bold">Plans d&apos;exécution par dalle</h3>
          <p className="text-[13px] text-secondaire">Fichiers de la dalle, plans d&apos;exécution, envoi au bureau de contrôle et sa validation. Ouvrez une dalle pour y travailler.</p>
        </div>
        {!dalles || !resume ? <AttenteLignes /> : dalles.length === 0 ? (
          <div className="border-t border-bordure px-6 py-10 text-center text-secondaire">Aucune dalle pour ce projet.</div>
        ) : (
          <ul className="divide-y divide-bordure border-t border-bordure">
            {dalles.map((d) => (
              <LigneExecution key={d.id} projetId={projetId} dalle={d} plans={resume.dalles.find((x) => x.dalleId === d.id)} dossiers={resume.dossiers} bordereaux={bordereaux} remarques={remarques}
                ouverte={ouverte === d.id} onBascule={() => onOuvrir(ouverte === d.id ? null : d.id)} lectureSeule={lectureSeule} onChange={() => { charger(); onChange(); }} />
            ))}
          </ul>
        )}
      </section>
    </>
  );
}

function LigneExecution({ projetId, dalle: d, plans, dossiers, bordereaux, remarques, ouverte, onBascule, lectureSeule, onChange }: {
  projetId: string; dalle: DalleSuivie; plans?: Plans; dossiers: boolean; bordereaux: Bordereaux | null; remarques: RemarquesDuNiveau | null;
  ouverte: boolean; onBascule: () => void; lectureSeule: boolean; onChange: () => void;
}) {
  const nb = remarques?.remarques.filter((r) => r.dalleId === d.id).length ?? 0;
  const valide = d.etapesFaites >= 2;
  // Chaque bloc relit la dalle quand l'autre vient de la modifier : terminer un dossier, valider une étape.
  const [versionPlans, setVersionPlans] = useState(0);
  const [versionEtapes, setVersionEtapes] = useState(0);
  const ligne = useRef<HTMLLIElement>(null);
  // Dalle ouverte par un lien (menu Exécution, cloche) : elle vient à l'écran.
  useEffect(() => {
    const haut = ouverte ? ligne.current?.getBoundingClientRect().top : undefined;
    if (haut !== undefined && (haut < 110 || haut > window.innerHeight * 0.7)) ligne.current?.scrollIntoView({ block: "start" });
  }, [ouverte]);

  return (
    <li ref={ligne} data-dalle={d.id} className="scroll-mt-32">
      <button type="button" aria-expanded={ouverte} onClick={onBascule} className={cn("flex w-full cursor-pointer flex-wrap items-center gap-x-3 gap-y-1.5 px-4 py-3.5 text-left hover:bg-fond md:px-6", ouverte && "bg-fond")}>
        <ChevronDown size={17} aria-hidden className={cn("shrink-0 text-secondaire transition-transform", !ouverte && "-rotate-90")} />
        <span className="font-display font-bold text-marine">{d.reference}</span>
        <span className="text-[13px] text-secondaire">{emplacement(d)}{d.surface > 0 ? ` · ${formatSurface(d.surface)}` : ""}</span>
        <span className="flex flex-wrap items-center gap-1.5 md:ml-auto">
          {nb > 0 && <Badge ton="orange"><MessageSquareText size={12} className="mr-1" aria-hidden />{nb} remarque{nb > 1 ? "s" : ""}</Badge>}
          {plans && <Badge ton={TON[plans.etat]}>{plans.dossier ? `${plans.dossier} : ${plans.etatLabel.toLowerCase()}` : plans.etatLabel}</Badge>}
          {valide ? <Badge ton="vert">Validée par le BCT</Badge>
            : plans?.envoyeLe ? <Badge ton="violet">Envoyée au BCT le {formatDate(plans.envoyeLe)}</Badge>
            : <Badge>Pas envoyée au BCT</Badge>}
        </span>
        <span className="w-full pl-7 text-[12px] text-secondaire">Dessinateur : {d.dessinateur ?? "non assigné"}</span>
      </button>

      {ouverte && (
        <div className="space-y-7 border-t border-bordure px-4 py-5 md:px-6">
          <section>
            <h4 className="text-[15px] font-bold">Fichiers de la dalle</h4>
            <Documents compact contexte="dalle" cibleId={d.id} titre="Fichiers" lectureSeule={lectureSeule} />
          </section>

          {dossiers
            ? <ContenuExecution dalleId={d.id} dansProjet cle={versionPlans} onChange={() => { setVersionEtapes((v) => v + 1); onChange(); }} />
            : <VersionsPlans key={versionPlans} projetId={projetId} dalleId={d.id} onChange={() => { setVersionEtapes((v) => v + 1); onChange(); }} />}

          {bordereaux && <BordereauBct projetId={projetId} dalleId={d.id} donnees={bordereaux} modification={!!plans?.dossier?.startsWith("MODIF")} onChange={onChange} />}

          <section>
            <h4 className="mb-3 text-[15px] font-bold">Validation des étapes 1 et 2</h4>
            <SuiviDalle enLigne sansVersions etapes={[1, 2]} cle={versionEtapes} projetId={projetId} dalleId={d.id} onChange={() => { setVersionPlans((v) => v + 1); onChange(); }} />
          </section>

          {remarques && (remarques.peutAjouter || nb > 0) && (
            <section>
              <h4 className="mb-2 text-[15px] font-bold">Remarques sur l&apos;exécution</h4>
              <RemarquesDalle dalleId={d.id} reference={d.reference} niveau={remarques} />
            </section>
          )}
        </div>
      )}
    </li>
  );
}

/** Bordereau d'envoi des plans de la dalle au bureau de contrôle : établi, signé puis imprimé ici ; il figure aussi parmi les courriers du projet. */
export function BordereauBct({ projetId, dalleId, donnees, modification, onChange }: { projetId: string; dalleId: string; donnees: Bordereaux; modification: boolean; onChange: () => void }) {
  const [creation, setCreation] = useState(false);
  const siens = donnees.bordereaux.filter((b) => b.dalles.includes(dalleId));
  if (!donnees.peutCreer && siens.length === 0) return null;
  return (
    <section>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h4 className="text-[15px] font-bold">Bordereau d&apos;envoi au bureau de contrôle</h4>
        {donnees.peutCreer && <Button size="sm" variant="outline" onClick={() => setCreation(true)}><FileText size={15} />Générer le bordereau</Button>}
      </div>
      <p className="mt-1 text-[13px] text-secondaire">Bureau de contrôle du projet : {donnees.preparation.bct ?? <span className="font-semibold text-orange-texte">non renseigné, à ajouter dans l&apos;onglet Équipe et partenaires</span>}</p>
      {siens.map(({ courrier: c }) => (
        <div key={c.id} className="mt-3 rounded-lg border border-bordure px-4 py-3 text-[13px]">
          <div className="flex flex-wrap items-center gap-2">
            <span className={cn("font-display font-bold text-marine", c.annule && "text-attenue line-through")}>Bordereau {c.numero}</span>
            <span className="text-secondaire">{formatDate(c.dateCourrier)} · établi par {c.emisPar}</span>
            {c.modification && <Badge ton="orange">Modification</Badge>}
            {c.annule && <Badge ton="rouge">Annulé</Badge>}
          </div>
          {(!c.annule || c.signePar) && <SignatureDoc signePar={c.signePar} signeLe={c.signeLe} quoi="le bordereau" url={`/projets/${projetId}/bordereau-bct/${c.id}`} peutSigner={donnees.peutCreer} onSigne={onChange} />}
        </div>
      ))}
      {creation && <CreationBordereauBct projetId={projetId} preparation={donnees.preparation} dalleId={dalleId} modification={modification} onClose={() => setCreation(false)} onFait={() => { setCreation(false); onChange(); }} />}
    </section>
  );
}
