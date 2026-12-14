"use client";

import { use, useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { ArrowLeft, ExternalLink } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peut, useAuth } from "@/lib/auth";
import { POST_TENSION, useActivites } from "@/lib/activites";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { AttenteFiche } from "@/components/ui/attente";
import { BadgeActivite } from "@/components/badge-activite";
import { TON_STATUT } from "../../projets/types";
import { EquipeProjet } from "../../projets/[id]/equipe";
import { DevisProjet } from "../../projets/[id]/devis";
import { PreExecutionProjet } from "../../projets/[id]/pre-execution";
import { useCharge } from "@/lib/charge";
import { EtudeDalleBloc, Pieces, type Etude, type Personne, type Piece } from "../etude-dalle";

type Dossier = {
  projet: {
    id: string; code: string; libelle: string; client: string; ville: string | null; entite: string; activite: string;
    statut: string; statutLabel: string; bloque: boolean; supprime: boolean;
  };
  etudes: Etude[]; pieces: Piece[]; ingenieurs: Personne[];
};

/**
 * Dossier d'étude d'un projet, pour l'ingénieur (décidé le 2026-12-14) : ses deux ingénieurs (devis, pré-exécution et exécution),
 * l'étude de chaque dalle avec ses pièces et la génération du fond de plan, puis le devis et la pré-exécution de la fiche projet.
 * Ouvert depuis « Études de devis », avec les droits de cette page ; devis et pré-exécution suivent leurs propres droits.
 */
export default function DossierEtude({ params }: { params: Promise<{ projetId: string }> }) {
  const { projetId } = use(params);
  const { user } = useAuth();
  const activites = useActivites();
  const [d, setD] = useState<Dossier | null>(null);
  const [erreur, setErreur] = useState("");

  const charger = useCallback(() => {
    api<Dossier>(`/etudes/projet/${projetId}`).then(setD)
      .catch((e) => setErreur(e instanceof ApiError ? (e.status === 404 ? "Projet introuvable." : e.message) : "Chargement impossible."));
  }, [projetId]);
  useEffect(() => { charger(); }, [charger]);
  // Charge des ingénieurs proposés aux études (décidé le 2026-12-14), lue une fois pour toutes les dalles quand on peut affecter.
  const [charges, rechargerCharges] = useCharge(d?.etudes.some((e) => e.peutModifierIngenieurs) ? "etude" : null);

  // Arrivée depuis la liste sur une dalle précise (#dalle-...) : la page défile jusqu'à elle une fois chargée.
  const charge = !!d;
  useEffect(() => {
    if (!charge || !window.location.hash) return;
    document.getElementById(window.location.hash.slice(1))?.scrollIntoView({ block: "start" });
  }, [charge]);

  if (!d) {
    return (
      <div>
        <Retour />
        {erreur ? <div role="alert" className="rounded-xl border border-bordure bg-white p-12 text-center text-secondaire">{erreur}</div> : <AttenteFiche />}
      </div>
    );
  }

  const p = d.projet;
  const voitDevis = peut(user, "devis");
  const voitPreExecution = peut(user, "pre_execution") && p.activite === POST_TENSION;
  const terminees = d.etudes.filter((e) => e.etat === "terminee").length;
  const sommaire = [
    ["ingenieurs", "Ingénieurs"],
    ["etudes", "Études des dalles"],
    ...(voitDevis ? [["devis", "Devis"]] : []),
    ...(voitPreExecution ? [["preexecution", "Pré-exécution"]] : []),
  ];

  return (
    <div>
      <Retour />
      <div className="rounded-xl border border-bordure bg-white p-4 md:p-6">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2">
              <span className="font-display text-[15px] font-bold text-marine">{p.code}</span>
              <Badge plein ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>
              <BadgeActivite code={p.activite} activites={activites} />
              {p.bloque && <Badge ton="rouge">Projet bloqué</Badge>}
              {p.supprime && <Badge ton="rouge">Supprimé</Badge>}
            </div>
            <h2 className="mt-2 text-xl font-bold break-words md:text-2xl">Dossier d&apos;étude · {p.libelle}</h2>
            <div className="mt-1 text-secondaire">{[p.client, p.ville].filter(Boolean).join(" · ")}</div>
          </div>
          <Button asChild variant="outline"><Link href={`/projets/${p.id}`}><ExternalLink size={15} />Fiche complète du projet</Link></Button>
        </div>
        <div className="mt-4 flex flex-wrap items-center gap-x-8 gap-y-2 border-t border-bordure pt-4 text-[13px]">
          <span><span className="font-semibold text-attenue">Dalles</span> <span className="font-display font-bold">{d.etudes.length}</span></span>
          <span><span className="font-semibold text-attenue">Études terminées</span> <span className="font-display font-bold">{terminees} sur {d.etudes.length}</span></span>
          <nav aria-label="Sections du dossier" className="flex flex-wrap gap-2 md:ml-auto">
            {sommaire.map(([code, label]) => (
              <a key={code} href={`#${code}`} className="rounded-full border border-bordure-forte px-3 py-1 font-semibold hover:bg-fond">{label}</a>
            ))}
          </nav>
        </div>
      </div>

      <div id="ingenieurs" className="mt-6 scroll-mt-24">
        <EquipeProjet projetId={p.id} lectureSeule={p.supprime} ingenieursSeulement />
      </div>

      <section id="etudes" className="mt-8 scroll-mt-24">
        <h2 className="mb-3 text-lg font-bold">Études des dalles</h2>
        {d.etudes.length === 0 ? (
          <div className="rounded-xl border border-bordure bg-white px-6 py-10 text-center text-secondaire">
            Ce projet n&apos;a pas encore de dalle : chaque dalle créée dans la fiche du projet a son étude.
          </div>
        ) : (
          <>
            <ul className="mb-4 flex flex-wrap gap-2">
              {d.etudes.map((e) => (
                <li key={e.dalleId}>
                  <a href={`#dalle-${e.dalleId}`} className="flex items-center gap-2 rounded-lg border border-bordure bg-white px-3 py-1.5 text-[13px] hover:bg-fond">
                    <span className="font-display font-bold text-marine">{e.reference}</span>
                    <Pieces pieces={d.pieces} deposees={e.pieces} />
                  </a>
                </li>
              ))}
            </ul>
            <div className="space-y-4">
              {d.etudes.map((e) => <EtudeDalleBloc key={e.dalleId} initiale={e} pieces={d.pieces} ingenieurs={d.ingenieurs} charges={charges} onChange={rechargerCharges} />)}
            </div>
          </>
        )}
      </section>

      {voitDevis && (
        <section id="devis" className="mt-8 scroll-mt-24">
          <h2 className="text-lg font-bold">Devis</h2>
          <DevisProjet projetId={p.id} lectureSeule={p.supprime} />
        </section>
      )}

      {voitPreExecution && (
        <section id="preexecution" className="mt-8 scroll-mt-24">
          <h2 className="text-lg font-bold">Pré-exécution</h2>
          <PreExecutionProjet projetId={p.id} lectureSeule={p.supprime} />
        </section>
      )}
    </div>
  );
}

function Retour() {
  return (
    <Link href="/etudes" className="mb-4 inline-flex items-center gap-1.5 text-[13px] font-semibold text-secondaire hover:text-marine">
      <ArrowLeft size={15} />Études de devis
    </Link>
  );
}
