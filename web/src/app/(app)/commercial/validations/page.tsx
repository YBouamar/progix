"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { formatDate, formatDH } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { ETAPES_OUVERTURE, STATUTS_PLAFOND } from "../commun/libelles";
import { AvisPlafond, DecisionPlafond, TraiterOuverture } from "../fiches/[id]/credit";
import { BandeauMessage, Carte, texteErreur } from "../parametres/utilitaires";

type LigneOuverture = {
  type: "ouverture"; id: string; ficheId: string; client: string; entite: string; entiteLibelle: string; etape: string; etapeLibelle: string;
  demandeParNom: string | null; demandeLe: string; commentaire: string | null; peutTraiter: boolean;
};
type LignePlafond = {
  type: "plafond"; id: string; ficheId: string; client: string; entite: string; entiteLibelle: string; statut: string; action: "avis" | "decision";
  demandeurNom: string | null; demandeLe: string; plafondActuel: number | null; montantDemande: number; modaliteDemandee: string | null; garantieLibelle: string; motif: string | null;
  avisDC: string | null; avisDCFavorable: boolean | null; peutTraiter: boolean;
};
type Validations = {
  total: number;
  aTraiter: { ouvertures: LigneOuverture[]; plafonds: LignePlafond[] };
  mesDemandes: { ouvertures: LigneOuverture[]; plafonds: LignePlafond[] };
};

type Action = { genre: "ouverture"; ligne: LigneOuverture } | { genre: "avis" | "decision"; ligne: LignePlafond };

/** Ancienneté d'une demande, en jours entiers. */
const anciennete = (iso: string) => {
  const j = Math.floor((Date.now() - new Date(iso).getTime()) / 86_400_000);
  return j <= 0 ? "aujourd'hui" : `depuis ${j} j`;
};

/**
 * Validations : ce qui attend la fonction de la personne (étape d'une ouverture de compte, avis ou décision sur un plafond) et ses propres
 * demandes en cours. L'étape se traite ici même ou depuis la fiche du client. Les avis eux-mêmes sont dans la cloche de l'en-tête.
 */
export default function ValidationsPage() {
  const [vue, setVue] = useState<Validations | null>(null);
  const [erreur, setErreur] = useState("");
  const [action, setAction] = useState<Action | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);

  const charger = useCallback(async () => {
    try { setVue(await api<Validations>("/commercial/validations")); setErreur(""); }
    catch (e) { setErreur(texteErreur(e, "Les validations n'ont pas pu être chargées.")); }
  }, []);
  useEffect(() => { charger(); }, [charger]);

  const apres = async (texte: string) => { setMessage({ ok: true, texte }); await charger(); };

  const nb = vue?.total ?? 0;
  return (
    <div className="max-w-5xl">
      <h1 className="font-display text-2xl font-bold">Validations</h1>
      <p className="mt-1 text-[13px] text-secondaire">
        {vue ? (nb === 0 ? "Rien n'attend votre validation pour le moment." : `${nb} demande${nb > 1 ? "s" : ""} attend${nb > 1 ? "ent" : ""} votre fonction.`) : "Chargement..."}
      </p>

      {erreur && <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {!vue && !erreur && <div className="mt-5 rounded-xl border border-bordure bg-white"><AttenteLignes lignes={4} /></div>}

      {vue && (
        <div className="mt-5 flex flex-col gap-5">
          <Carte titre="À traiter par vous">
            <BandeauMessage message={message} />
            {nb === 0 ? <p className="text-[13px] text-secondaire">Rien à valider pour le moment.</p> : (
              <ul className="flex flex-col gap-2.5">
                {vue.aTraiter.plafonds.map((d) => (
                  <li key={d.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-bordure px-4 py-3">
                    <span className="min-w-0">
                      <Link href={`/commercial/fiches/${d.ficheId}`} className="block font-bold text-marine hover:underline">Plafond de crédit · {d.client}</Link>
                      <span className="text-[13px] text-secondaire">
                        {d.entiteLibelle} · {formatDH(d.montantDemande)} demandés par {d.demandeurNom ?? "?"}, {anciennete(d.demandeLe)}
                        {d.plafondActuel != null && ` · plafond actuel ${formatDH(d.plafondActuel)}`} · garantie : {d.garantieLibelle}
                      </span>
                      {d.motif && <span className="mt-0.5 block text-[13px]">Motif : {d.motif}</span>}
                      {d.avisDC && <span className="mt-0.5 block text-[13px]">Avis du directeur commercial ({d.avisDCFavorable ? "favorable" : "défavorable"}) : {d.avisDC}</span>}
                    </span>
                    <span className="flex flex-wrap items-center gap-2">
                      <Badge ton={STATUTS_PLAFOND[d.statut]?.ton ?? "orange"}>{STATUTS_PLAFOND[d.statut]?.label ?? d.statut}</Badge>
                      {d.peutTraiter && <Button size="sm" onClick={() => setAction({ genre: d.action, ligne: d })}>{d.action === "avis" ? "Donner mon avis" : "Décider"}</Button>}
                    </span>
                  </li>
                ))}
                {vue.aTraiter.ouvertures.map((o) => (
                  <li key={o.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-bordure px-4 py-3">
                    <span className="min-w-0">
                      <Link href={`/commercial/fiches/${o.ficheId}`} className="block font-bold text-marine hover:underline">Ouverture de compte · {o.client}</Link>
                      <span className="text-[13px] text-secondaire">{o.entiteLibelle} · demandée par {o.demandeParNom ?? "?"} le {formatDate(o.demandeLe)}, {anciennete(o.demandeLe)}</span>
                      {o.commentaire && <span className="mt-0.5 block text-[13px]">{o.commentaire}</span>}
                    </span>
                    <span className="flex flex-wrap items-center gap-2">
                      <Badge ton="orange">{ETAPES_OUVERTURE[o.etape] ?? o.etapeLibelle}</Badge>
                      {o.peutTraiter && <Button size="sm" onClick={() => setAction({ genre: "ouverture", ligne: o })}>Traiter l&apos;étape</Button>}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </Carte>

          {vue.mesDemandes.plafonds.length + vue.mesDemandes.ouvertures.length > 0 && (
            <Carte titre="Mes demandes en cours">
              <ul className="flex flex-col text-[13px]">
                {vue.mesDemandes.plafonds.map((d) => (
                  <li key={d.id} className="flex flex-wrap items-center justify-between gap-2 border-b border-bordure py-2 last:border-0">
                    <Link href={`/commercial/fiches/${d.ficheId}`} className="font-semibold text-marine hover:underline">Plafond · {d.client} · {d.entiteLibelle} · {formatDH(d.montantDemande)}</Link>
                    <Badge ton={STATUTS_PLAFOND[d.statut]?.ton ?? "orange"}>{STATUTS_PLAFOND[d.statut]?.label ?? d.statut}</Badge>
                  </li>
                ))}
                {vue.mesDemandes.ouvertures.map((o) => (
                  <li key={o.id} className="flex flex-wrap items-center justify-between gap-2 border-b border-bordure py-2 last:border-0">
                    <Link href={`/commercial/fiches/${o.ficheId}`} className="font-semibold text-marine hover:underline">Ouverture de compte · {o.client} · {o.entiteLibelle}</Link>
                    <Badge ton="orange">{ETAPES_OUVERTURE[o.etape] ?? o.etapeLibelle}</Badge>
                  </li>
                ))}
              </ul>
            </Carte>
          )}
        </div>
      )}

      {action?.genre === "ouverture" && <TraiterOuverture ouvertureId={action.ligne.id} etape={action.ligne.etape} contexte={`${action.ligne.entiteLibelle} (${action.ligne.client})`} onFermer={() => setAction(null)} apres={apres} />}
      {action?.genre === "avis" && <AvisPlafond demandeId={action.ligne.id} montant={action.ligne.montantDemande} contexte={`${action.ligne.entiteLibelle} (${action.ligne.client})`} onFermer={() => setAction(null)} apres={apres} />}
      {action?.genre === "decision" && <DecisionPlafond demandeId={action.ligne.id} montant={action.ligne.montantDemande} modalite={action.ligne.modaliteDemandee} contexte={`${action.ligne.entiteLibelle} (${action.ligne.client})`} onFermer={() => setAction(null)} apres={apres} />}
    </div>
  );
}
