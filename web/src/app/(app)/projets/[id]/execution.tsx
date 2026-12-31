"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { ChevronDown } from "lucide-react";
import { api } from "@/lib/api";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatSurface } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Documents } from "@/components/documents";
import { ContenuExecution, type Etat, TON, TON_BCT } from "../../execution/fiche";
import { BureauControle, type Bordereaux, type CircuitBct } from "./bureau-controle";
import { IngenieurExecution } from "@/components/ingenieur-projet";
import { IconeRemarques, RemarquesCompactes, type RemarquesDuNiveau, useRemarquesDalles } from "./remarques-dalles";
import { SuiviDalle } from "./suivi";
import { type PlansDalle, TON_PLANS, ValidationPlans, ValiderPlusieurs } from "./validation-plans";
import { VersionsPlans } from "./versions";
import { Partie } from "@/components/ui/partie";
import { NomDalle } from "@/components/dalle";

export type DalleSuivie = { id: string; reference: string; bloc: string | null; immeuble: string | null; niveauLabel: string; surface: number; dessinateur: string | null; etapesFaites: number; etape: string };
export const emplacement = (d: Pick<DalleSuivie, "bloc" | "immeuble" | "niveauLabel">) => [d.bloc, d.immeuble, d.niveauLabel].filter(Boolean).join(" · ");

type Plans = { fichiersAValider: boolean; /** Raison qui retient la dalle avant l'exécution, sans montant. */ retenue: string | null; dalleId: string; etat: Etat; etatLabel: string; dossier: string | null; bct: CircuitBct; plans: PlansDalle };
type Resume = { dossiers: boolean; /** Ingénieur d'exécution du projet. */ ingenieur: string | null; dalles: Plans[] };

/**
 * Onglet Exécution (décidé le 2026-12-22) : l'ingénieur d'exécution du projet puis, dalle par dalle, ses fichiers, ses plans d'exécution (étape 1),
 * puis le circuit du bureau de contrôle : bordereau, envoi, réponse avec son rapport, qui fait l'étape 2.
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
  // Un fichier de plans déposé ou retiré change ce que l'ingénieur doit valider ; un accord sur un dépassement libère la dalle.
  useActualisation(["type:Fichier", "type:ControlePlans", "type:AccordDepassement", "type:PreExecution"], charger, { forcer: true });

  const nbPlans = (code: PlansDalle["code"]) => resume?.dalles.filter((d) => d.plans.code === code).length ?? 0;

  const nbRetenues = resume?.dalles.filter((d) => d.retenue).length ?? 0;

  return (
    <>
      <IngenieurExecution projetId={projetId} lectureSeule={lectureSeule} />
      <Partie code="execution/dalles" titre="Plans d'exécution par dalle" nb={dalles?.length} aide="Fichiers de la dalle, plans d'exécution, approbation du dessinateur en chef, validation de l'ingénieur, envoi au bureau de contrôle et sa réponse. Ouvrez une dalle pour y travailler."
        badges={<>
          {nbRetenues > 0 && <Badge ton="rouge">{nbRetenues} en attente d&apos;accord</Badge>}
          {nbPlans("a_approuver") > 0 && <Badge ton="orange">{nbPlans("a_approuver")} à approuver</Badge>}
          {nbPlans("a_valider") > 0 && <Badge ton="orange">{nbPlans("a_valider")} à valider</Badge>}
          {nbPlans("renvoyes") + nbPlans("refuses_bct") > 0 && <Badge ton="rouge">{nbPlans("renvoyes") + nbPlans("refuses_bct")} à reprendre</Badge>}
          {nbPlans("bons") > 0 && <Badge ton="vert">{nbPlans("bons")} à envoyer</Badge>}
        </>}>
        <div className="flex flex-wrap gap-2 px-4 pb-4 empty:hidden md:px-6">
          {dalles && resume && (["approuver", "valider"] as const).map((geste) => <ValiderPlusieurs key={geste} geste={geste} projetId={projetId} onChange={() => { charger(); onChange(); }}
            dalles={dalles.flatMap((d) => { const p = resume.dalles.find((x) => x.dalleId === d.id)?.plans; return p ? [{ dalleId: d.id, reference: d.reference, emplacement: emplacement(d), plans: p }] : []; })} />)}
        </div>
        {!dalles || !resume ? <AttenteLignes /> : dalles.length === 0 ? (
          <div className="border-t border-bordure px-6 py-10 text-center text-secondaire">Aucune dalle pour ce projet.</div>
        ) : (
          <ul className="divide-y divide-bordure border-t border-bordure">
            {dalles.map((d) => (
              <LigneExecution key={d.id} projetId={projetId} dalle={d} plans={resume.dalles.find((x) => x.dalleId === d.id)} dossiers={resume.dossiers} ingenieur={resume.ingenieur} bordereaux={bordereaux} remarques={remarques}
                ouverte={ouverte === d.id} onBascule={() => onOuvrir(ouverte === d.id ? null : d.id)} lectureSeule={lectureSeule} onChange={() => { charger(); onChange(); }} />
            ))}
          </ul>
        )}
      </Partie>
    </>
  );
}

function LigneExecution({ projetId, dalle: d, plans, dossiers, ingenieur, bordereaux, remarques, ouverte, onBascule, lectureSeule, onChange }: {
  projetId: string; dalle: DalleSuivie; plans?: Plans; dossiers: boolean; ingenieur: string | null; bordereaux: Bordereaux | null; remarques: RemarquesDuNiveau | null;
  ouverte: boolean; onBascule: () => void; lectureSeule: boolean; onChange: () => void;
}) {
  // L'icône des remarques est à côté du titre dépliable, pas dedans : la cliquer ne plie ni ne déplie la dalle.
  const icone = !!remarques && (remarques.peutAjouter || remarques.remarques.some((r) => r.dalleId === d.id));
  // Chaque bloc relit la dalle quand l'autre vient de la modifier : terminer un dossier, valider une étape.
  const [versionPlans, setVersionPlans] = useState(0);
  const [versionEtapes, setVersionEtapes] = useState(0);
  const [fichiers, setFichiers] = useState<number>();
  const ligne = useRef<HTMLLIElement>(null);
  // Dalle ouverte par un lien (menu Exécution, cloche) : elle vient à l'écran.
  useEffect(() => {
    const haut = ouverte ? ligne.current?.getBoundingClientRect().top : undefined;
    if (haut !== undefined && (haut < 110 || haut > window.innerHeight * 0.7)) ligne.current?.scrollIntoView({ block: "start" });
  }, [ouverte]);

  return (
    <li ref={ligne} data-dalle={d.id} className="scroll-mt-32">
      <div className={cn("flex items-start hover:bg-fond", ouverte && "bg-fond")}>
      <button type="button" aria-expanded={ouverte} onClick={onBascule} className={cn("flex min-w-0 flex-1 cursor-pointer flex-wrap items-center gap-x-3 gap-y-1.5 py-3.5 pl-4 text-left md:pl-6", icone ? "pr-2" : "pr-4 md:pr-6")}>
        <ChevronDown size={17} aria-hidden className={cn("shrink-0 text-secondaire transition-transform", !ouverte && "-rotate-90")} />
        <NomDalle enLigne className="max-w-[calc(100%-2rem)]" reference={d.reference} emplacement={emplacement(d)} suite={d.surface > 0 && formatSurface(d.surface)} />
        <span className="flex flex-wrap items-center gap-1.5 md:ml-auto">
          {plans?.retenue && <Badge ton="rouge">En attente d&apos;accord</Badge>}
          {plans?.fichiersAValider && <Badge ton="orange">Fichiers pas encore validés</Badge>}
          {plans && <Badge ton={TON[plans.etat]}>{plans.dossier ? `${plans.dossier} : ${plans.etatLabel.toLowerCase()}` : plans.etatLabel}</Badge>}
          {plans && plans.plans.code !== "partis" && plans.plans.code !== "en_preparation" && <Badge ton={TON_PLANS[plans.plans.code]}>{plans.plans.label}</Badge>}
          {plans && <Badge ton={TON_BCT[plans.bct.code]}>{plans.bct.label}</Badge>}
        </span>
        <span className="w-full pl-7 text-[12px] text-secondaire">Dessinateur : {d.dessinateur ?? "non assigné"}</span>
      </button>
      {icone && <span className="shrink-0 py-3 pr-4 md:pr-6"><IconeRemarques dalleId={d.id} reference={d.reference} emplacement={emplacement(d)} niveau={remarques} /></span>}
      </div>

      {ouverte && (
        <div className="space-y-7 border-t border-bordure px-4 py-5 md:px-6">
          <RemarquesCompactes dalleId={d.id} reference={d.reference} emplacement={emplacement(d)} niveau={remarques} />
          <Partie simple code="execution/dalle/fichiers" titre="Fichiers de la dalle" nb={fichiers} badges={plans?.fichiersAValider && <Badge ton="orange">Pas encore validés</Badge>}>
            {plans?.fichiersAValider && <p className="mt-1 text-[13px] text-orange-texte">L&apos;ingénieur n&apos;a pas encore validé ces fichiers dans la pré-exécution : ils peuvent changer.</p>}
            <div className="mt-2"><Documents compact sansCadre onNombre={setFichiers} contexte="dalle" cibleId={d.id} lectureSeule={lectureSeule} /></div>
          </Partie>

          {dossiers
            ? <ContenuExecution key={plans?.retenue ? "retenue" : "libre"} dalleId={d.id} dansProjet cle={versionPlans} onChange={() => { setVersionEtapes((v) => v + 1); onChange(); }} />
            : <VersionsPlans key={`${versionPlans}-${!!plans?.retenue}`} projetId={projetId} dalleId={d.id} onChange={() => { setVersionEtapes((v) => v + 1); onChange(); }} />}

          {plans && <ValidationPlans projetId={projetId} dalleId={d.id} reference={d.reference} emplacement={emplacement(d)} plans={plans.plans} ingenieur={ingenieur} onChange={() => { setVersionPlans((v) => v + 1); setVersionEtapes((v) => v + 1); onChange(); }} />}

          {plans && <BureauControle bons={plans.plans.code === "bons"} projetId={projetId} dalleId={d.id} reference={d.reference} emplacement={emplacement(d)} circuit={plans.bct} donnees={bordereaux} modification={!!plans.dossier?.startsWith("MODIF")}
            onChange={() => { setVersionPlans((v) => v + 1); setVersionEtapes((v) => v + 1); onChange(); }} />}

          <Partie simple code="execution/dalle/etapes" titre="Étapes 1 et 2" nb={`${Math.min(d.etapesFaites, 2)}/2`} corps="mt-2">
            <SuiviDalle enLigne sansVersions etapes={[1, 2]} cle={`${versionEtapes}-${!!plans?.retenue}`} projetId={projetId} dalleId={d.id} onChange={() => { setVersionPlans((v) => v + 1); onChange(); }} />
          </Partie>
        </div>
      )}
    </li>
  );
}
