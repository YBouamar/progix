"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { useParams } from "next/navigation";
import { ArrowLeft, Pencil } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutLire, useAuth } from "@/lib/auth";
import { cn, formatDate, formatDH, formatSurface } from "@/lib/utils";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { AffichageCoordonnee } from "../../commun/coordonnee";
import { SOCIETES, STATUTS_AFFAIRE } from "../../commun/libelles";
import { Carte, texteErreur } from "../../parametres/utilitaires";
import { EditionAffaire } from "../edition";
import { LivraisonsPrevues, Pieces } from "../pieces";
import { libelleListe, STATUTS_PROJET, type DetailAffaire, type OptionsAffaires, type ReferentielsAffaires } from "../types";
import { Cloture } from "./cloture";
import { DemandeEtude, Etude } from "./etude";
import { Chronologie, ProchaineAction } from "./suivi";

const ETAPES = ["contact", "en_etude", "devis_remis", "negociation", "accrochee", "concretisee"] as const;

function Info({ k, v, large }: { k: string; v: React.ReactNode; large?: boolean }) {
  return (
    <div className={large ? "sm:col-span-2" : undefined}>
      <dt className="text-[12px] font-semibold text-attenue">{k}</dt>
      <dd className="mt-0.5 text-sm font-semibold">{v || <span className="font-normal text-attenue">Non renseigné</span>}</dd>
    </div>
  );
}

/**
 * Fiche d'une affaire : étapes du pipeline, projet, prescripteurs et décideur, étude et offre, statut et clôture ratée, pièces liées
 * (projets, devis, commandes, devis signé), livraisons prévues, prochaine action et chronologie. Le serveur recalcule le statut à l'ouverture.
 */
export default function AffairePage() {
  const { id } = useParams<{ id: string }>();
  const { user } = useAuth();
  const [vue, setVue] = useState<DetailAffaire | null>(null);
  const [options, setOptions] = useState<OptionsAffaires | null>(null);
  const [referentiels, setReferentiels] = useState<ReferentielsAffaires | null>(null);
  const [erreur, setErreur] = useState("");
  const [edition, setEdition] = useState(false);

  const recharger = useCallback(async () => {
    try { setVue(await api<DetailAffaire>(`/commercial/affaires/${id}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError && e.status === 404 ? "Cette affaire n'existe pas ou n'est pas accessible." : texteErreur(e, "L'affaire n'a pas pu être chargée.")); }
  }, [id]);
  useEffect(() => { recharger(); }, [recharger]);
  useEffect(() => {
    api<OptionsAffaires>("/commercial/affaires/options").then(setOptions).catch(() => undefined);
    api<ReferentielsAffaires>("/commercial/parametres/referentiels").then(setReferentiels).catch(() => undefined);
  }, []);

  if (!vue) return erreur ? (
    <div className="max-w-3xl">
      <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>
      <Link href="/commercial/affaires" className="mt-4 inline-block text-[13px] font-semibold text-marine hover:underline">Retour aux affaires</Link>
    </div>
  ) : <AttenteFiche />;

  const { affaire: a, fiche, droits, prescripteurs: p, projetLie } = vue;
  const s = STATUTS_AFFAIRE[a.statut] ?? { label: a.statut, ton: "neutre" as const };
  const ratee = a.statut === "ratee";
  const indexEtape = ETAPES.indexOf(a.statut as (typeof ETAPES)[number]);
  const listes = referentiels?.listes;
  const dateEtape = (e: string) =>
    e === "contact" ? a.creeLe : e === "en_etude" ? a.debutEtude : e === "devis_remis" ? a.dateOffre : e === "accrochee" ? a.dateAccroche
      : e === "concretisee" && a.statut === "concretisee" ? a.dateCloture : null;
  const decideurCoord = a.decideurTelephone.valeur || a.decideurTelephone.masquee || a.decideurEmail.valeur || a.decideurEmail.masquee;

  return (
    <div className="max-w-6xl min-[1800px]:max-w-[1280px]">
      <Link href="/commercial/affaires" className="inline-flex items-center gap-1.5 text-[13px] font-semibold text-secondaire hover:text-texte">
        <ArrowLeft className="h-4 w-4" aria-hidden />Affaires
      </Link>
      <div className="mt-3 flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-3">
            <h1 className="font-display text-2xl font-bold">{fiche.raisonSociale} · {a.projet}</h1>
            <Badge ton={s.ton}>{s.label}</Badge>
          </div>
          <p className="mt-1 text-[13px] text-secondaire">
            <span className="font-display font-semibold text-texte">{a.code}</span>
            {` · ${SOCIETES[a.entite] ?? a.entite} · ${a.ville ?? "ville non renseignée"} · commercial : ${a.commercialNom}`}
            {a.source && ` · source : ${libelleListe(listes?.source, a.source)}`}
            {` · créée le ${formatDate(a.creeLe)}`}
          </p>
          <p className="mt-0.5 text-[13px]">
            <Link href={`/commercial/fiches/${fiche.id}`} className="font-semibold text-marine hover:underline">
              Fiche {fiche.statut === "prospect" ? "du prospect" : "du client"}
            </Link>
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          {droits.peutModifier && !ratee && <DemandeEtude affaire={a} recharger={recharger} />}
          {droits.peutModifier && <Button variant="outline" onClick={() => setEdition(true)}><Pencil className="h-4 w-4" aria-hidden />Modifier</Button>}
        </div>
      </div>

      <ol aria-label="Étapes du pipeline" className="mt-5 grid grid-cols-2 gap-1.5 text-[13px] font-semibold sm:grid-cols-3 lg:grid-cols-6">
        {ETAPES.map((e, i) => {
          const fait = !ratee && i < indexEtape;
          const courant = !ratee && i === indexEtape;
          const d = dateEtape(e);
          return (
            <li key={e} aria-current={courant ? "step" : undefined}
              className={cn("rounded-lg px-3 py-2.5", courant ? (e === "accrochee" || e === "concretisee" ? "bg-vert-texte text-white" : "bg-marine text-white")
                : fait ? "bg-marine/10 text-marine" : "bg-neutre-fond text-attenue")}>
              {i + 1} · {STATUTS_AFFAIRE[e]?.label}
              {d && <span className="block text-[12px] font-normal opacity-80">{formatDate(d)}</span>}
            </li>
          );
        })}
      </ol>

      {ratee && (
        <div className="mt-4 rounded-xl border border-dashed border-rouge-vif/50 bg-white px-5 py-4 text-sm">
          <p className="font-semibold text-rouge-texte">
            Affaire ratée{a.dateCloture && ` le ${formatDate(a.dateCloture)}`}
            {a.motifPerte && <span className="font-normal text-texte"> · motif : {libelleListe(listes?.motif_perte, a.motifPerte)}</span>}
            {vue.concurrent && <span className="font-normal text-texte"> · retenue par {vue.concurrent.nom}</span>}
          </p>
          {a.motifPerteDetail && <p className="mt-1 text-secondaire">{a.motifPerteDetail}</p>}
          {a.produitPerdu && <p className="mt-1 text-secondaire">Produit perdu : {a.produitPerdu}</p>}
          {a.justificatifPerte && <p className="mt-1 text-secondaire">Justificatif : {a.justificatifPerte}</p>}
          {a.observationsTC && <p className="mt-1 whitespace-pre-line text-secondaire">Observations : {a.observationsTC}</p>}
        </div>
      )}

      <div className="mt-5 grid items-start gap-5 min-[1800px]:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <div className="flex min-w-0 flex-col gap-5">
          <Carte titre="Projet">
            <dl className="grid gap-x-5 gap-y-3.5 sm:grid-cols-2 xl:grid-cols-4">
              <Info k="Type de projet" v={a.typeProjet} />
              <Info k="Surface" v={a.surface !== null ? formatSurface(a.surface) : null} />
              <Info k="CA estimé HT" v={a.caEstime !== null ? formatDH(a.caEstime) : null} />
              <Info k="Appel d'offres" v={formatDate(a.dateAppelOffre)} />
              <Info k="Adresse du projet" v={a.adresse} large />
              <Info k="Début de livraison souhaité" v={formatDate(a.dateDebutLivraison)} large />
            </dl>
            <div className="mt-4 flex flex-wrap gap-2">
              {a.produits.length ? a.produits.map((x) => <Badge key={x} ton="violet">{libelleListe(listes?.produit, x)}</Badge>)
                : <span className="text-[13px] text-attenue">Aucun produit renseigné</span>}
            </div>
            {a.observationsMarche && <p className="mt-4 whitespace-pre-line text-[13px] text-secondaire">{a.observationsMarche}</p>}
            {projetLie && (
              <div className="mt-5 rounded-xl border border-bordure bg-fond p-4">
                <p className="text-[13px] font-semibold">
                  Projet lié{" "}
                  {peutLire(user, "projets")
                    ? <Link href={`/projets/${projetLie.id}`} className="font-display text-marine hover:underline">{projetLie.code}</Link>
                    : <span className="font-display">{projetLie.code}</span>}
                  {` · ${projetLie.libelle}`}
                </p>
                <p className="mt-1 text-[12px] text-secondaire">Le projet fait foi pour la ville, la surface et les intervenants ; l&apos;affaire garde sa saisie d&apos;avant le lien.</p>
                <dl className="mt-3 grid gap-x-5 gap-y-3 sm:grid-cols-3">
                  <Info k="Ville du projet" v={projetLie.ville} />
                  <Info k="Surface des dalles" v={`${formatSurface(projetLie.surface)} · ${projetLie.dalles} dalle${projetLie.dalles > 1 ? "s" : ""}`} />
                  <Info k="État du projet" v={STATUTS_PROJET[projetLie.statut] ?? projetLie.statut} />
                </dl>
                {projetLie.intervenants.length > 0 && (
                  <ul className="mt-3 flex flex-wrap gap-2 text-[13px]">
                    {projetLie.intervenants.map((i) => (
                      <li key={`${i.role}-${i.partenaireId}`} className="rounded-lg border border-bordure bg-white px-3 py-1.5">
                        <span className="text-attenue">{i.roleLabel} : </span><span className="font-semibold">{i.nom ?? "-"}</span>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            )}
          </Carte>

          <Carte titre="Prescripteurs et décideur">
            <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
              {([["Maître d'ouvrage", p.maitreOuvrage], ["Architecte", p.architecte], ["Bureau d'études", p.bet], ["Bureau de contrôle", p.bct]] as const).map(([l, x]) => (
                <div key={l} className="rounded-lg border border-bordure p-3">
                  <div className="text-[12px] text-attenue">{l}</div>
                  <div className="mt-0.5 font-semibold">{x?.nom ?? <span className="font-normal text-attenue">Non renseigné</span>}</div>
                </div>
              ))}
            </div>
            <div className="mt-3 flex flex-wrap items-center justify-between gap-3 rounded-lg bg-fond px-4 py-3 text-sm">
              <span><span className="font-semibold">Décideur :</span> {a.decideurNom ?? "non renseigné"}{a.decideurFonction && `, ${a.decideurFonction}`}</span>
              {decideurCoord && (
                <span className="flex flex-wrap gap-3 text-[13px] text-secondaire">
                  <AffichageCoordonnee c={a.decideurTelephone} lien="tel" />
                  <AffichageCoordonnee c={a.decideurEmail} lien="mailto" />
                </span>
              )}
            </div>
            {vue.coordonneesMasquees && decideurCoord && (
              <p className="mt-2 text-[12px] text-attenue">Les téléphones et courriels ne sont visibles que par la direction commerciale et le secrétariat.</p>
            )}
          </Carte>

          <Etude key={a.statut} vue={vue} options={options} recharger={recharger} />
          <Pieces vue={vue} recharger={recharger} />
          <LivraisonsPrevues vue={vue} recharger={recharger} />
          <Cloture vue={vue} referentiels={referentiels} recharger={recharger} />
        </div>

        <aside className="flex min-w-0 flex-col gap-5">
          <ProchaineAction vue={vue} recharger={recharger} />
          <Chronologie vue={vue} recharger={recharger} />
        </aside>
      </div>

      {edition && (
        <EditionAffaire detail={vue} options={options} referentiels={referentiels} onFermer={() => setEdition(false)}
          onEnregistre={() => { setEdition(false); recharger(); }} />
      )}
    </div>
  );
}
