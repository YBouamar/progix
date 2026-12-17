"use client";

import { use, useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { ArrowLeft, ArrowLeftRight, ChevronDown, Lock, Pencil, RotateCcw, Trash2, Unlock } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { commercialLimite, peut, peutSupprimerEngage, peutSupprimerProjet, peutEcrire, peutGererProjets, peutLire, useAuth, voitMontants } from "@/lib/auth";
import { AvisActualisation, useActualisation } from "@/lib/temps-reel";
import { sectionsProjet, useProjetCourant, useSectionOuverte } from "@/lib/sections-projet";
import { Sheet } from "@/components/ui/sheet";
import { cn, formatDate, formatDateHeure, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { BadgeActivite } from "@/components/badge-activite";
import { BadgeEntite } from "@/components/badge-entite";
import { useThemesEntite } from "@/lib/themes-entite";
import { AttenteFiche } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { ProjetSheet } from "../projet-sheet";
import { DallesProjet } from "./dalles";
import { EquipeProjet } from "./equipe";
import { Documents } from "@/components/documents";
import { DevisProjet } from "./devis";
import { EtudesProjet } from "./etudes";
import { PreExecutionProjet } from "./pre-execution";
import { ComparaisonExecution } from "./comparaison-execution";
import { DepensesProjet } from "./depenses";
import { ContratsProjet } from "./contrats";
import { VentesDirectesProjet } from "./ventes";
import { CourriersProjet } from "./courriers";
import { PartenairesProjet } from "./partenaires";
import { RemarquesProjet } from "./remarques";
import { SituationProjet } from "./situation";
import { PaiementsProjet } from "./paiements";
import { LivraisonsFacturesProjet } from "./livraisons";
import { ParcoursProjet, type PreExecutionResume, type DevisResume } from "./parcours";
import { TON_STATUT, type ProjetDetail, type Referentiel } from "../types";
import { POST_TENSION, estPrestation, libelleActivite, useActivites } from "@/lib/activites";
import { sectionsMasquees } from "@/lib/sections-projet";
import { ZonesActivite } from "./zones";

type Action = "bloquer" | "supprimer";
/** Une dalle est réalisée à la fin de ses 11 étapes. */
const NB_ETAPES = 11;
/** Une dalle est coulée à la fin de l'étape 7 (coulage du béton). */
const ETAPE_COULAGE = 7;
/** Avancement des dalles (post-tension, 11 étapes) ou des zones (autres activités, étapes de l'activité : `total`). */
type Avancement = { nb: number; surface: number; realisees: number; etapes: number; coulees: number; total?: number };

export default function ProjetFiche({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const { user } = useAuth();
  const activites = useActivites();
  const { couleurs } = useThemesEntite();
  // Commercial limité à son portefeuille : la fiche en consultation seulement (décidé le 2026-12-14).
  const consultationSeule = commercialLimite(user);
  const ecriture = peut(user, "equipe_projet", 2) && !consultationSeule;
  const direction = peutSupprimerEngage(user);
  // Sections de la fiche : seules celles que la fonction peut consulter. La section ouverte est gardée dans l'ancre de l'adresse ;
  // le sommaire de la barre blanche (ordinateur) ou le sélecteur (téléphone) la change.
  const [masquees, setMasquees] = useState<string[]>([]);
  const sections = sectionsProjet(user, masquees);
  const [onglet, ouvrir] = useSectionOuverte(sections);
  const [choixSection, setChoixSection] = useState(false);
  const { definir } = useProjetCourant();
  const [p, setP] = useState<ProjetDetail | null>(null);
  const [ref, setRef] = useState<Referentiel | null>(null);
  const [erreur, setErreur] = useState("");
  const [edition, setEdition] = useState(false);
  const [action, setAction] = useState<Action | null>(null);
  const [motif, setMotif] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [reaffectation, setReaffectation] = useState(false);
  const [version, setVersion] = useState(0);
  const [avancement, setAvancement] = useState<Avancement | null>(null);
  // Devis validés dont le devis signé et cacheté par le client n'est pas encore déposé : une alerte reste sur l'onglet tant qu'il en manque.
  const [devisSansPdf, setDevisSansPdf] = useState(0);
  // Devis du projet, toutes versions : ils donnent la phase « Devis » du parcours.
  const [devis, setDevis] = useState<DevisResume[] | null>(null);
  // Pré-exécution du projet : la phase qui suit le devis validé dans le parcours.
  const [preExecution, setPreExecution] = useState<PreExecutionResume | null>(null);
  const voitDevis = voitMontants(user);
  const chargerDevisSansPdf = useCallback(() => {
    if (!voitDevis) return;
    api<{ items: (DevisResume & { pdfSigne: boolean | null })[] }>(`/devis?projetId=${id}&pageSize=100`)
      .then((r) => { setDevis(r.items); setDevisSansPdf(r.items.filter((x) => x.etat === "valide" && x.pdfSigne === false).length); })
      .catch(() => setDevisSansPdf(0));
    api<{ existe: boolean; etat?: string; ecartPct?: number | null }>(`/pre-execution/projet/${id}`)
      .then((r) => setPreExecution(r.existe ? { etat: r.etat!, ecartPct: r.ecartPct ?? null } : null)).catch(() => setPreExecution(null));
  }, [id, voitDevis]);
  useEffect(() => { chargerDevisSansPdf(); }, [chargerDevisSansPdf]);
  // Dalles du projet : leurs modifications (suivi, études, plans, commande...) concernent aussi cette fiche.
  const [dallesIds, setDallesIds] = useState<string[]>([]);

  // Le sommaire de la barre blanche affiche le code du projet (libellé en infobulle), et les repères de ses sections.
  useEffect(() => {
    if (!p) return;
    definir({
      id: p.id, code: p.code, libelle: p.libelle,
      alertes: devisSansPdf > 0 ? { devis: `${devisSansPdf} devis validé${devisSansPdf > 1 ? "s" : ""} sans le devis signé et cacheté par le client` } : {},
      compteurs: avancement && avancement.nb > 0 ? { execution: `${avancement.realisees}/${avancement.nb}` } : {}, masquees,
    });
  }, [p, devisSansPdf, avancement, masquees, definir]);
  useEffect(() => () => definir(null), [definir]);

  const charger = useCallback(() => {
    // Avancement du chantier, relu après chaque action de suivi : 11 étapes par dalle en post-tension, étapes de l'activité par zone sinon.
    api<ProjetDetail>(`/projets/${id}`).then((projet) => {
      setP(projet);
      setMasquees(sectionsMasquees(projet.activite));
      const dalles = api<{ dalles: { id: string; surface: number; etapesFaites: number }[] }>(`/projets/${id}/dalles`)
        .then((r) => (setDallesIds(r.dalles.map((d) => d.id)), r));
      if (projet.activite === POST_TENSION)
        dalles.then((r) => setAvancement({
          nb: r.dalles.length, surface: r.dalles.reduce((s, d) => s + d.surface, 0),
          realisees: r.dalles.filter((d) => d.etapesFaites >= NB_ETAPES).length,
          etapes: r.dalles.reduce((s, d) => s + Math.min(d.etapesFaites, NB_ETAPES), 0),
          coulees: r.dalles.filter((d) => d.etapesFaites >= ETAPE_COULAGE).length,
        })).catch(() => setAvancement(null));
      else
        api<{ zones: { surface: number; faites: number; total: number; courante: string | null }[] }>(`/projets/${id}/suivi-activite`)
          .then((r) => setAvancement({
            nb: r.zones.length, surface: r.zones.reduce((s, z) => s + z.surface, 0),
            realisees: r.zones.filter((z) => !z.courante).length, etapes: r.zones.reduce((s, z) => s + z.faites, 0),
            coulees: r.zones.filter((z) => z.faites > 0).length, total: r.zones.reduce((s, z) => s + z.total, 0),
          })).catch(() => setAvancement(null));
    }).catch((e) => setErreur(e instanceof ApiError ? (e.status === 404 ? "Projet introuvable." : e.message) : "Chargement impossible."));
  }, [id]);

  useEffect(() => { charger(); api<Referentiel>("/projets/referentiel").then(setRef).catch(() => undefined); }, [charger]);

  // Mises à jour en direct : une modification du projet, de ses dalles ou de leurs fichiers recharge la fiche et ses onglets.
  const { enAttente, actualiser } = useActualisation(
    [`projet:${id}`, `cible:${id}`, ...dallesIds.flatMap((d) => [`dalle:${d}`, `cible:${d}`])],
    // Sa propre action : seul l'en-tête se relit (les onglets sont déjà à jour, un panneau ouvert reste ouvert).
    (dIci) => { charger(); chargerDevisSansPdf(); if (!dIci) setVersion((v) => v + 1); });

  async function executer(chemin: string, corps?: object) {
    setEnvoi(true); setErreur("");
    try {
      setP(await api<ProjetDetail>(`/projets/${id}/${chemin}`, { method: "POST", body: JSON.stringify(corps ?? {}) }));
      setAction(null); setMotif("");
    } catch (e) {
      setErreur(e instanceof ApiError ? (e.errors?.motif?.[0] ?? e.message) : "Action impossible.");
    } finally {
      setEnvoi(false);
    }
  }

  if (!p) {
    return (
      <div>
        <Retour />
        {erreur ? <div role="alert" className="rounded-xl border border-bordure bg-white p-12 text-center text-secondaire">{erreur}</div> : <AttenteFiche />}
      </div>
    );
  }

  const infos: [string, string][] = [
    ["Client", p.client],
    ["Propriétaire", p.proprietaire || "Non renseigné"],
    ["Entité émettrice", `${p.entiteLabel} (${p.entite})`],
    ["Activité", libelleActivite(activites, p.activite)],
    ["Type de construction", p.typeLabel],
    ["Commercial", p.commercial ?? "Aucun"],
    ["Adresse du projet", [p.adresse, p.ville].filter(Boolean).join(", ") || "Non renseignée"],
    ["Date de création", `${formatDate(p.dateCreation)} · saisi par ${p.creePar}`],
    ["Description", p.description || "Aucune description"],
  ];

  return (
    <div>
      <Retour />
      <AvisActualisation visible={enAttente} onActualiser={actualiser} sujet="ce projet" />
      <div className="rounded-xl border border-bordure bg-white p-4 md:p-6">
        {/* En-tête aux couleurs de la société (décidé le 2026-12-14) : bandeau foncé en haut, fond clair, code dans la couleur foncée. */}
        <div className="-mx-4 -mt-4 flex flex-wrap items-start justify-between gap-4 rounded-t-xl px-4 pb-4 pt-5 md:-mx-6 md:-mt-6 md:px-6 md:pb-5 md:pt-6"
          style={{ backgroundColor: couleurs(p.entite).clair, boxShadow: `inset 0 4px 0 ${couleurs(p.entite).fonce}` }}>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <span className="font-display text-[15px] font-bold" style={{ color: couleurs(p.entite).fonce }}>{p.code}</span>
              <Badge plein ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>
              <BadgeEntite entite={p.entite} long />
              <BadgeActivite code={p.activite} activites={activites} />
              {p.bloque && <Badge ton="rouge">Projet bloqué</Badge>}
              {p.supprime && <Badge ton="rouge">Supprimé</Badge>}
            </div>
            <h2 className="mt-2 text-xl font-bold break-words md:text-2xl">{p.libelle}</h2>
            <div className="mt-1 text-secondaire">{[p.client, p.typeLabel, p.ville].filter(Boolean).join(" · ")}</div>
          </div>
          {!p.supprime && (
            <div className="flex flex-wrap gap-2 max-md:grid max-md:w-full max-md:grid-cols-2">
              {peutGererProjets(user) && <Button variant="outline" onClick={() => setEdition(true)}><Pencil size={15} />Modifier</Button>}
              {peut(user, "projets_blocage") && !p.bloque && <Button variant="outline" onClick={() => setAction("bloquer")}><Lock size={15} />Bloquer</Button>}
              {peut(user, "projets_entite") && <Button variant="outline" onClick={() => setReaffectation(true)}><ArrowLeftRight size={15} />Changer d&apos;entité</Button>}
              {peutSupprimerProjet(user) && <Button variant="outline" onClick={() => setAction("supprimer")}><Trash2 size={15} />Supprimer</Button>}
            </div>
          )}
        </div>

        <ParcoursProjet devis={devis} preExecution={preExecution} avancement={avancement} voitDevis={voitDevis} activite={p.activite !== POST_TENSION ? libelleActivite(activites, p.activite) : undefined} />

        {erreur && !action && <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

        {avancement && avancement.nb > 0 && (() => {
          const total = avancement.total ?? avancement.nb * NB_ETAPES;
          const part = total > 0 ? avancement.etapes / total * 100 : 0;
          return (
            <div className="mt-5 grid grid-cols-3 items-end gap-x-4 gap-y-4 border-t border-bordure pt-4 md:flex md:flex-wrap md:gap-x-10">
              {(p.activite !== POST_TENSION
                ? [["Zones", String(avancement.nb)], ["Surface", formatSurface(avancement.surface)], ["Zones terminées", `${avancement.realisees} sur ${avancement.nb}`]]
                : [["Dalles", String(avancement.nb)], ["Surface", formatSurface(avancement.surface)], ["Dalles réalisées", `${avancement.realisees} sur ${avancement.nb}`]] as [string, string][]).map(([k, v]) => (
                <div key={k}>
                  <div className="text-[12px] font-semibold text-attenue">{k}</div>
                  <div className="font-display text-[17px] font-bold">{v}</div>
                </div>
              ))}
              {<button type="button" onClick={() => ouvrir("execution")} title="Ouvrir l'exécution" className="cursor-pointer text-left max-md:col-span-3 md:min-w-[220px] md:flex-1">
                <div className="flex items-baseline justify-between gap-3 text-[12px] font-semibold text-attenue">
                  <span>Avancement du chantier</span>
                  <span className="font-display text-[13px] text-texte">{avancement.etapes} étape{avancement.etapes > 1 ? "s" : ""} sur {total}</span>
                </div>
                <div className="mt-2 h-2 overflow-hidden rounded-full bg-neutre-fond" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(part)} aria-label="Avancement du chantier">
                  <div className={cn("h-full rounded-full", part >= 100 ? "bg-vert-texte" : "bg-marine")} style={{ width: `${part}%` }} />
                </div>
              </button>}
            </div>
          );
        })()}

        {p.bloque && !p.supprime && (
          <div className="mt-5 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-rouge-vif/30 bg-rouge-fond px-4 py-3 text-rouge-texte">
            <div>
              <div className="font-semibold">Projet bloqué.</div>
              <div className="text-[13px]">Motif : {p.blocageMotif?.replace(/[.\s]+$/, "")}. Bloqué par {p.blocagePar} le {formatDateHeure(p.blocageLe)}.</div>
            </div>
            {peut(user, "projets_blocage") && <Button variant="outline" size="sm" disabled={envoi} onClick={() => executer("debloquer")}><Unlock size={14} />Débloquer</Button>}
          </div>
        )}

        {p.supprime && (
          <div className="mt-5 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-bordure-forte bg-fond px-4 py-3">
            <div>
              <div className="font-semibold">Projet supprimé, en lecture seule.</div>
              <div className="text-[13px] text-secondaire">Supprimé le {formatDate(p.suppressionLe)} par {p.suppressionPar}. Motif : {p.suppressionMotif}</div>
            </div>
            {direction && <Button variant="outline" size="sm" disabled={envoi} onClick={() => executer("restaurer")}><RotateCcw size={14} />Restaurer</Button>}
          </div>
        )}
      </div>

      {/* Titre de la section ouverte ; sur téléphone, il ouvre la liste des sections (le sommaire de la barre du haut n'y est pas). */}
      <div className="mt-6 flex items-center gap-3">
        <h2 className="text-lg font-bold max-md:hidden">{sections.find((s) => s.code === onglet)?.label}</h2>
        <button type="button" onClick={() => setChoixSection(true)} aria-haspopup="dialog"
          className="flex min-h-12 w-full cursor-pointer items-center justify-between gap-3 rounded-xl border border-bordure-forte bg-white px-4 text-left font-display text-[16px] font-bold md:hidden">
          <span className="flex items-center gap-2">
            {sections.find((s) => s.code === onglet)?.label}
            {onglet === "execution" && avancement && avancement.nb > 0 && <span className="font-display text-[13px] text-attenue">{avancement.realisees}/{avancement.nb}</span>}
          </span>
          <ChevronDown size={18} aria-hidden className="text-secondaire" />
        </button>
      </div>
      <Sheet open={choixSection} onOpenChange={setChoixSection} title="Sections du projet" description={`${p.code} · ${p.libelle}`}>
        <div className="space-y-4">
          {[...new Set(sections.map((s) => s.groupe))].map((g) => (
            <div key={g}>
              <div className="pb-1.5 text-[12px] font-semibold text-attenue">{g}</div>
              <div className="grid grid-cols-2 gap-2">
                {sections.filter((s) => s.groupe === g).map((s) => (
                  <button key={s.code} type="button" onClick={() => { ouvrir(s.code); setChoixSection(false); }}
                    className={cn("flex min-h-[52px] cursor-pointer items-center rounded-xl px-3 text-left text-[14px] leading-snug",
                      onglet === s.code ? "bg-[#eef0f8] font-semibold text-marine ring-2 ring-marine" : "bg-fond text-texte")}>
                    {s.label}
                    {s.code === "devis" && devisSansPdf > 0 && <span role="img" aria-label="Devis signé manquant" className="ml-2 h-2 w-2 shrink-0 rounded-full bg-orange-texte" />}
                  </button>
                ))}
              </div>
            </div>
          ))}
        </div>
      </Sheet>

      {onglet === "informations" && (
        <>
        <div className="mt-5 rounded-xl border border-bordure bg-white p-4 md:p-6">
          <h3 className="mb-4 text-[15px] font-bold">Informations</h3>
          <dl className="grid gap-x-8 gap-y-4 sm:grid-cols-2">
            {infos.map(([k, v]) => (
              <div key={k} className={k === "Description" ? "sm:col-span-2" : undefined}>
                <dt className="text-[12px] font-semibold text-attenue">{k}</dt>
                <dd className="mt-0.5 whitespace-pre-line">{v}</dd>
              </div>
            ))}
          </dl>
        </div>
        </>
      )}
      {onglet === "equipes" && (
        <>
          <EquipeProjet key={`equipe-${version}`} projetId={p.id} lectureSeule={p.supprime || consultationSeule} prestation={estPrestation(activites, p.activite)} />
          <PartenairesProjet key={`partenaires-${version}`} projetId={p.id} ecriture={ecriture && !p.supprime} />
        </>
      )}
      {onglet === "devis" && (
        <>
          <DevisProjet key={`devis-${version}`} projetId={p.id} lectureSeule={p.supprime || consultationSeule} />
          {/* Études des dalles (affectation, clôture), avec les droits de la page Études (décidé le 2026-12-14). */}
          {peut(user, "etudes") && p.activite === POST_TENSION && <EtudesProjet key={`etudes-${version}`} projetId={p.id} />}
        </>
      )}
      {onglet === "preexecution" && <PreExecutionProjet key={`preexec-${version}`} projetId={p.id} lectureSeule={p.supprime || consultationSeule} onChange={chargerDevisSansPdf} />}
      {onglet === "execution" && p.activite !== POST_TENSION && <ZonesActivite key={`zones-${version}`} projetId={p.id} ecriture={peutEcrire(user, "dalles") && !p.supprime && !consultationSeule} lectureSeule={p.supprime || consultationSeule} />}
      {/* Devis face à l'exécution (2026-12-17) : hausses de prix signalées, pour qui voit la pré-exécution. */}
      {onglet === "execution" && p.activite === POST_TENSION && peut(user, "pre_execution") && (
        <div className="mb-5"><ComparaisonExecution key={`comparaison-${version}`} projetId={p.id} lectureSeule={p.supprime || consultationSeule} /></div>
      )}
      {onglet === "execution" && p.activite === POST_TENSION && <DallesProjet key={`dalles-${version}`} projetId={p.id} ecriture={peutEcrire(user, "dalles") && !p.supprime && !consultationSeule} lectureSeule={p.supprime || consultationSeule} onSuivi={charger}
        extraction={ref && !p.supprime ? { projet: { id: p.id, code: p.code, libelle: p.libelle, entite: p.entite }, entites: ref.entites } : undefined} />}
      {onglet === "contrat" && (
        <>
          {peutLire(user, "contrats") && <ContratsProjet key={`contrats-${version}`} projetId={p.id} />}
          {peutLire(user, "courriers") && <CourriersProjet key={`courriers-${version}`} projetId={p.id} />}
        </>
      )}
      {onglet === "livraisons" && <LivraisonsFacturesProjet key={`livraisons-${version}`} projetId={p.id} factures={voitMontants(user) && peutLire(user, "facturation")} livraisons={peutLire(user, "livraisons")} />}
      {onglet === "ventes" && <VentesDirectesProjet key={`ventes-${version}`} projetId={p.id} />}
      {onglet === "paiements" && (
        <>
          {peut(user, "factures") && <SituationProjet key={`situation-${version}`} projetId={p.id} />}
          {voitMontants(user) && <PaiementsProjet key={`paiements-${version}`} projetId={p.id} onChange={() => setVersion((v) => v + 1)} />}
          {(peutEcrire(user, "depenses") || peut(user, "factures")) && <DepensesProjet key={`depenses-${version}`} projetId={p.id} />}
        </>
      )}
      {onglet === "documents" && (
        <Documents key={`documents-${version}`} contexte="projet" cibleId={p.id} lectureSeule={p.supprime || consultationSeule} aide="Plans d'architecte, courriers, photos. Plusieurs fichiers à la fois." />
      )}
      {onglet === "messagerie" && <RemarquesProjet key={`remarques-${version}`} projetId={p.id} lectureSeule={p.supprime || consultationSeule} />}

      {edition && ref && (
        <ProjetSheet projet={p} referentiel={ref} onReferentiel={setRef} onClose={() => setEdition(false)} onSaved={(n) => { setP(n); setEdition(false); }} />
      )}

      <Modal open={reaffectation} onOpenChange={(o) => { if (!o) { setReaffectation(false); setErreur(""); } }}
        title="Changer l'entité du projet"
        description={`Le projet passe de ${p.entite} à ${p.entite === "APT" ? "BBR" : "APT"}. Il reçoit un nouveau code, ses dalles de nouvelles références, et tous ses documents (devis, contrats, bons de livraison, factures, reçus, courriers) de nouveaux numéros dans la numérotation de la nouvelle entité. Leurs PDF portent ensuite l'en-tête et le pied de page de la nouvelle entité.`}
        footer={
          <>
            <Button variant="outline" onClick={() => { setReaffectation(false); setErreur(""); }}>Annuler</Button>
            <Button disabled={envoi} onClick={async () => {
              setEnvoi(true); setErreur("");
              try {
                setP(await api<ProjetDetail>(`/projets/${id}/reaffecter`, { method: "POST", body: JSON.stringify({ entite: p.entite === "APT" ? "BBR" : "APT" }) }));
                setReaffectation(false); setVersion((v) => v + 1);
              } catch (e) { setErreur(e instanceof ApiError ? e.message : "Action impossible."); }
              finally { setEnvoi(false); }
            }}>Réaffecter à {p.entite === "APT" ? "BBR" : "APT"}</Button>
          </>
        }>
        <p className="text-[13px] text-secondaire">Les anciens numéros restent tracés dans l&apos;historique des devis, sur les bons de livraison et dans les remarques du projet.</p>
        {!peut(user, "projets_entite_libre") && (
          <p className="mt-2 text-[13px] text-secondaire">Un ingénieur change l&apos;entité tant que le contrat n&apos;est pas signé par le client et qu&apos;aucune dalle n&apos;a commencé son chantier (réception du coffrage).</p>
        )}
        {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>

      <Modal open={!!action} onOpenChange={(o) => { if (!o) { setAction(null); setMotif(""); setErreur(""); } }}
        title={action === "bloquer" ? "Bloquer le projet" : "Supprimer le projet"}
        description={action === "bloquer"
          ? "Le blocage s'ajoute au statut du projet. Le motif, votre nom et la date seront affichés sur la fiche."
          : direction ? "Le projet passe en lecture seule. Il reste restaurable par le directeur ou le chef de projet." : "Le projet passe en lecture seule, restaurable par le directeur ou le chef de projet. Possible seulement s'il n'a pas encore avancé : aucun devis envoyé, aucune étape du chantier faite, ni contrat, livraison, facture ou paiement."}
        footer={
          <>
            <Button variant="outline" onClick={() => { setAction(null); setMotif(""); setErreur(""); }}>Annuler</Button>
            <Button variant={action === "supprimer" ? "danger" : "default"} disabled={envoi || !motif.trim()}
              onClick={() => executer(action!, { motif })}>{action === "bloquer" ? "Bloquer" : "Supprimer"}</Button>
          </>
        }>
        <label className="block">
          <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Motif<span className="text-rouge-vif"> *</span></span>
          <textarea rows={3} autoFocus value={motif} onChange={(e) => setMotif(e.target.value)}
            className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
        </label>
        {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    </div>
  );
}

function Retour() {
  return (
    <Link href="/projets" className="mb-4 inline-flex items-center gap-1.5 md:hidden text-[13px] font-semibold text-secondaire hover:text-marine">
      <ArrowLeft size={15} />Tous les projets
    </Link>
  );
}
