"use client";

import { use, useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { ArrowLeft, ArrowLeftRight, Lock, Pencil, RotateCcw, Trash2, Unlock } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutDiriger, peutSupprimerProjet, peutEcrire, peutGererCommercial, peutGererProjets, peutLire, useAuth, voitMontants } from "@/lib/auth";
import { FicheFermee, RAISON_FERMEE } from "@/lib/fiche";
import { AvisActualisation, messagerieSeule, useActualisation } from "@/lib/temps-reel";
import { cn, formatDate, formatDateHeure, formatSurface } from "@/lib/utils";
import { BadgeEntite } from "@/components/badge-entite";
import { Badge } from "@/components/ui/badge";
import { AttenteFiche } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { ProjetSheet } from "../projet-sheet";
import { DallesProjet } from "./dalles";
import { EquipeProjet } from "./equipe";
import { Documents } from "@/components/documents";
import { IngenieurEtude } from "@/components/ingenieur-projet";
import { DemandeOrigine, useDemandeOrigine } from "./demande-origine";
import { DevisProjet } from "./devis";
import { PreExecutionProjet } from "./pre-execution";
import { DepensesProjet } from "./depenses";
import { ContratsProjet } from "./contrats";
import { CourriersProjet } from "./courriers";
import { PartenairesProjet } from "./partenaires";
import { MessagerieProjet } from "./messagerie";
import { ChantierProjet } from "./chantier";
import { type DalleSuivie, emplacement, ExecutionProjet } from "./execution";
import { OngletsProjet } from "./onglets";
import { LivraisonsFactures } from "./livraisons-factures";
import { DallesDuNiveau } from "./remarques-dalles";
import { useFichiersDalles } from "./fichiers-dalles";
import { SituationProjet } from "./situation";
import { PaiementsProjet } from "./paiements";
import { POUTRE, TON_STATUT, libelleOuvrage, type ProjetDetail, type Referentiel } from "../types";
import { Partie, PlierTout } from "@/components/ui/partie";
import { viserParties } from "@/lib/parties";

type Action = "bloquer" | "supprimer";
/** Une dalle est réalisée à la fin de ses 11 étapes. */
const NB_ETAPES = 11;
/** Anciennes ancres (avant le regroupement des onglets du 2026-12-22), encore présentes dans des courriels et des favoris. */
/** Parties d'un onglet qu'une ancienne ancre visait : elles s'ouvrent, même pliées sur cet appareil. */
const PARTIES_VISEES: Record<string, string> = { depenses: "paiements/depenses", factures: "livraisons/factures", equipe: "intervenants/equipe", devis: "commercial/devis", contrats: "commercial/contrats" };
const ANCIENNES_ANCRES: Record<string, string> = { depenses: "paiements", factures: "livraisons", remarques: "documents", equipe: "intervenants", devis: "commercial", contrats: "commercial" };
type Avancement = { nb: number; surface: number; realisees: number; etapes: number };

export default function ProjetFiche({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const { user } = useAuth();
  const ecriture = peutGererCommercial(user);
  const direction = peutDiriger(user);
  // Onglets de la fiche : seuls ceux que le rôle peut consulter sont proposés. L'onglet ouvert est gardé dans l'adresse.
  const role = user?.role ?? "";
  const voitDepenses = peutEcrire(user, "depenses") || ["chef_chantier", "chef_region", "responsable_chantier"].includes(role);
  const onglets = ([
    ["informations", "Informations", true],
    ["dalles", "Dalles", true],
    ["commercial", voitMontants(user) && peutLire(user, "contrats") ? "Devis et contrats" : "Devis", voitMontants(user) || peutLire(user, "contrats")],
    // Pré-exécution (portée en production le 2026-12-17) : chiffrage refait après le devis validé, réservé aux rôles qui voient les devis.
    ["preexecution", "Pré-exécution", voitMontants(user) && peutLire(user, "devis")],
    // Étapes 1 et 2, puis 3 à 11 : visibles par tous, comme le suivi d'une dalle ; chaque action garde ses fonctions.
    ["execution", "Exécution", true],
    ["chantier", "Chantier", true],
    ["livraisons", "Livraisons et factures", peutLire(user, "livraisons") || peutLire(user, "facturation")],
    ["paiements", voitMontants(user) ? voitDepenses ? "Paiements et dépenses" : "Paiements" : "Dépenses", voitMontants(user) || voitDepenses],
    ["courriers", "Courriers", peutLire(user, "courriers")],
    ["intervenants", "Équipe et partenaires", true],
    ["documents", "Documents", true],
  ] as [string, string, boolean][]).filter((o) => o[2]);
  const visible = (code: string) => onglets.some((o) => o[0] === code);
  const [choix, setChoix] = useState("");
  // Dalle ouverte dans l'onglet Exécution ou Chantier, et dalle dont les fichiers s'ouvrent dans la pré-exécution : gardées ici, les onglets se rechargent.
  const [dalleOuverte, setDalleOuverte] = useState<string | null>(null);
  const [fichiersDe, setFichiersDe] = useState<string | null>(null);
  // Ancien lien vers le suivi d'une dalle, sans onglet précis : il s'ouvre selon l'étape de la dalle, une fois les dalles lues.
  const [suiviDe, setSuiviDe] = useState<string | null>(null);
  const [ancienneRemarque, setAncienneRemarque] = useState(false);
  const lireAdresse = useCallback(() => {
    const ancre = window.location.hash.slice(1), q = new URLSearchParams(window.location.search);
    const suivi = q.get("suivi"), fichiers = q.get("fichiers"), libre = !ancre || ancre === "dalles";
    setAncienneRemarque(ancre === "messages" || ancre === "remarques");
    setSuiviDe(suivi && libre ? suivi : null);
    // Un lien vers une dalle montre tout ce qui la concerne, quel que soit le pli de l'appareil.
    viserParties([...(suivi ? ["execution", "chantier", ...(ancre === "preexecution" ? ["preexecution/ecarts"] : [])] : []), ...(fichiers ? ["execution", "preexecution/ecarts"] : []), ...(PARTIES_VISEES[ancre] ? [PARTIES_VISEES[ancre]] : [])]);
    setDalleOuverte(suivi);
    setFichiersDe(fichiers);
    setChoix(suivi && libre ? "execution" : fichiers && libre ? "preexecution" : ANCIENNES_ANCRES[ancre] ?? ancre);
  }, []);
  useEffect(() => {
    lireAdresse();
    window.addEventListener("hashchange", lireAdresse);
    window.addEventListener("popstate", lireAdresse);
    return () => { window.removeEventListener("hashchange", lireAdresse); window.removeEventListener("popstate", lireAdresse); };
  }, [lireAdresse, id]);
  // Sans onglet demandé, un dessinateur arrive directement sur l'exécution. Les fichiers d'une dalle se lisent aussi dans l'exécution pour qui n'a pas la pré-exécution.
  const onglet = visible(choix) ? choix
    : choix === "preexecution" && fichiersDe ? "execution"
    : !choix && ["dessinateur", "dessinateur_chef"].includes(role) ? "execution" : "informations";
  const dalleExecution = dalleOuverte ?? (visible("preexecution") ? null : fichiersDe);
  const ouvrir = (code: string) => {
    viserParties([]);
    setChoix(code); setDalleOuverte(null); setFichiersDe(null); setSuiviDe(null);
    window.history.replaceState(null, "", `${window.location.pathname}#${code}`);
  };
  const [p, setP] = useState<ProjetDetail | null>(null);
  const [ref, setRef] = useState<Referentiel | null>(null);
  const [erreur, setErreur] = useState("");
  const [edition, setEdition] = useState(false);
  const [action, setAction] = useState<Action | null>(null);
  const [motif, setMotif] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [reaffectation, setReaffectation] = useState(false);
  const [version, setVersion] = useState(0);
  const demande = useDemandeOrigine(id, version);
  const [avancement, setAvancement] = useState<Avancement | null>(null);
  // Devis validés dont le devis signé et cacheté par le client n'est pas encore déposé : une alerte reste sur l'onglet tant qu'il en manque.
  const [devisSansPdf, setDevisSansPdf] = useState(0);
  const voitDevis = voitMontants(user);
  const chargerDevisSansPdf = useCallback(() => {
    if (!voitDevis) return;
    api<{ items: { pdfSigne: boolean | null }[] }>(`/devis?projetId=${id}&etat=valide&pageSize=100`)
      .then((r) => setDevisSansPdf(r.items.filter((x) => x.pdfSigne === false).length)).catch(() => setDevisSansPdf(0));
  }, [id, voitDevis]);
  useEffect(() => { chargerDevisSansPdf(); }, [chargerDevisSansPdf]);
  // Dalles du projet : leurs modifications (suivi, études, plans, commande...) concernent aussi cette fiche.
  const [dalles, setDalles] = useState<DalleSuivie[] | null>(null);
  const dallesIds = (dalles ?? []).map((d) => d.id);
  useEffect(() => {
    if (!suiviDe || !dalles) return;
    if ((dalles.find((d) => d.id === suiviDe)?.etapesFaites ?? 0) >= 2) setChoix("chantier");
    setSuiviDe(null);
  }, [suiviDe, dalles]);

  // Lien vers une dalle de la pré-exécution (page Étude, remarque) : sa ligne vient à l'écran dès que le panneau, chargé à part, la montre.
  const refVisee = onglet === "preexecution" ? dalles?.find((d) => d.id === dalleOuverte)?.reference : undefined;
  useEffect(() => {
    if (!refVisee) return;
    let essais = 0;
    const t = setInterval(() => {
      const ligne = [...document.querySelectorAll<HTMLElement>(`[data-partie="preexecution/ecarts"] [data-nom-dalle="${refVisee}"]`)].find((x) => x.offsetParent);
      if (ligne) ligne.scrollIntoView({ block: "center" });
      if (ligne || ++essais > 40) clearInterval(t);
    }, 150);
    return () => clearInterval(t);
  }, [refVisee]);

  const charger = useCallback(() => {
    api<ProjetDetail>(`/projets/${id}`).then(setP)
      .catch((e) => setErreur(e instanceof ApiError && e.status === 404 ? "Projet introuvable." : "Chargement impossible."));
    // Avancement du chantier, relu après chaque action de suivi.
    api<{ dalles: DalleSuivie[] }>(`/projets/${id}/dalles`)
      .then((r) => (setDalles(r.dalles), r))
      .then((r) => setAvancement({
        nb: r.dalles.length, surface: r.dalles.reduce((s, d) => s + d.surface, 0),
        realisees: r.dalles.filter((d) => d.etapesFaites >= NB_ETAPES).length,
        etapes: r.dalles.reduce((s, d) => s + Math.min(d.etapesFaites, NB_ETAPES), 0),
      }))
      .catch(() => setAvancement(null));
  }, [id]);

  useEffect(() => { charger(); api<Referentiel>("/projets/referentiel").then(setRef).catch(() => undefined); }, [charger]);

  // Mises à jour en direct : une modification du projet, de ses dalles ou de leurs fichiers recharge la fiche et ses onglets.
  // Les messages et les remarques de dalle se tiennent à jour eux-mêmes : ils ne rechargent rien ici.
  const sujets = [`projet:${id}`, `cible:${id}`, ...dallesIds.flatMap((d) => [`dalle:${d}`, `cible:${d}`])];
  const { enAttente, actualiser } = useActualisation((s) => !messagerieSeule(s) && s.some((x) => sujets.includes(x)),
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

  // Projet d'un autre ingénieur (2026-12-31) : la fiche se consulte, comme un projet supprimé se lit.
  const ferme = p.peutModifier === false, lecture = p.supprime || ferme;
  const infos: [string, string][] = [
    ["Client", p.client],
    ["Propriétaire", p.proprietaire || "Non renseigné"],
    ["Entité émettrice", `${p.entiteLabel} (${p.entite})`],
    ["Type d'ouvrage", libelleOuvrage(p.typeOuvrage)],
    ["Type de construction", p.typeLabel],
    ["Commercial", p.commercial ?? "Aucun"],
    ["Adresse du projet", [p.adresse, p.ville].filter(Boolean).join(", ") || "Non renseignée"],
    ["Date de création", `${formatDate(p.dateCreation)} · saisi par ${p.creePar}`],
    ...(demande ? [["Date prévue au planning", demande.dateLimite ? formatDate(demande.dateLimite) : "Sans date"] as [string, string]] : []),
    ["Description", p.description || "Aucune description"],
  ];

  return (
    <FicheFermee.Provider value={ferme}>
    {/* Place en bas de page : la bulle des messages ne couvre jamais la fin d'un formulaire. */}
    <div className="pb-24">
      <Retour />
      <AvisActualisation visible={enAttente} onActualiser={actualiser} sujet="ce projet" />
      <div className="rounded-xl border border-bordure bg-white p-4 md:p-6">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <span className="font-display text-[15px] font-bold text-marine">{p.code}</span>
              <Badge ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>
              <BadgeEntite entite={p.entite} long />
              {p.typeOuvrage === POUTRE && <Badge ton="violet">Poutre</Badge>}
              {p.bloque && <Badge ton="rouge">Projet bloqué</Badge>}
              {p.supprime && <Badge ton="rouge">Supprimé</Badge>}
            </div>
            <h2 className="mt-2 text-xl font-bold break-words md:text-2xl">{p.libelle}</h2>
            <div className="mt-1 text-secondaire">{[p.client, p.typeLabel, p.ville].filter(Boolean).join(" · ")}</div>
          </div>
          {!lecture && (
            <div className="flex flex-wrap gap-2 max-md:grid max-md:w-full max-md:grid-cols-2">
              {peutGererProjets(user) && <Button variant="outline" onClick={() => setEdition(true)}><Pencil size={15} />Modifier</Button>}
              {user?.role === "directeur" && !p.bloque && <Button variant="outline" onClick={() => setAction("bloquer")}><Lock size={15} />Bloquer</Button>}
              {user && ["directeur", "chef_projet", "responsable_administratif", "ingenieur_chef", "ingenieur"].includes(user.role) && <Button variant="outline" onClick={() => setReaffectation(true)}><ArrowLeftRight size={15} />Changer d&apos;entité</Button>}
              {peutSupprimerProjet(user) && <Button variant="outline" onClick={() => setAction("supprimer")}><Trash2 size={15} />Supprimer</Button>}
            </div>
          )}
        </div>

        {erreur && !action && <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

        {avancement && avancement.nb > 0 && (() => {
          const part = avancement.etapes / (avancement.nb * NB_ETAPES) * 100;
          return (
            <div className="mt-5 grid grid-cols-3 items-end gap-x-4 gap-y-4 border-t border-bordure pt-4 md:flex md:flex-wrap md:gap-x-10">
              {([["Dalles", String(avancement.nb)], ["Surface", formatSurface(avancement.surface)], ["Dalles réalisées", `${avancement.realisees} sur ${avancement.nb}`]] as [string, string][]).map(([k, v]) => (
                <div key={k}>
                  <div className="text-[12px] font-semibold text-attenue">{k}</div>
                  <div className="font-display text-[17px] font-bold">{v}</div>
                </div>
              ))}
              <button type="button" onClick={() => ouvrir("chantier")} title="Ouvrir le suivi du chantier" className="cursor-pointer text-left max-md:col-span-3 md:min-w-[220px] md:flex-1">
                <div className="flex items-baseline justify-between gap-3 text-[12px] font-semibold text-attenue">
                  <span>Avancement du chantier</span>
                  <span className="font-display text-[13px] text-texte">{avancement.etapes} étape{avancement.etapes > 1 ? "s" : ""} sur {avancement.nb * NB_ETAPES}</span>
                </div>
                <div className="mt-2 h-2 overflow-hidden rounded-full bg-neutre-fond" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.round(part)} aria-label="Avancement du chantier">
                  <div className={cn("h-full rounded-full", part >= 100 ? "bg-vert-texte" : "bg-marine")} style={{ width: `${part}%` }} />
                </div>
              </button>
            </div>
          );
        })()}

        {p.bloque && !p.supprime && (
          <div className="mt-5 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-rouge-vif/30 bg-rouge-fond px-4 py-3 text-rouge-texte">
            <div>
              <div className="font-semibold">Projet bloqué.</div>
              <div className="text-[13px]">Motif : {p.blocageMotif?.replace(/[.\s]+$/, "")}. Bloqué par {p.blocagePar} le {formatDateHeure(p.blocageLe)}.</div>
            </div>
            {user?.role === "directeur" && <Button variant="outline" size="sm" disabled={envoi} onClick={() => executer("debloquer")}><Unlock size={14} />Débloquer</Button>}
          </div>
        )}

        {ferme && <div role="status" className="mt-5 rounded-lg border border-bordure-forte bg-fond px-4 py-3 font-semibold">{RAISON_FERMEE}</div>}

        {p.supprime && (
          <div className="mt-5 flex flex-wrap items-center justify-between gap-3 rounded-lg border border-bordure-forte bg-fond px-4 py-3">
            <div>
              <div className="font-semibold">Projet supprimé, en lecture seule.</div>
              <div className="text-[13px] text-secondaire">Supprimé le {formatDate(p.suppressionLe)} par {p.suppressionPar}. Motif : {p.suppressionMotif}</div>
            </div>
            {direction && !ferme && <Button variant="outline" size="sm" disabled={envoi} onClick={() => executer("restaurer")}><RotateCcw size={14} />Restaurer</Button>}
          </div>
        )}
      </div>

      <OngletsProjet onglets={onglets.map(([code, label]) => ({ code, label }))} ouvert={onglet} onOuvrir={ouvrir} description={`${p.code} · ${p.libelle}`}
        alerte={devisSansPdf > 0 ? { code: "commercial", texte: `${devisSansPdf} devis validé${devisSansPdf > 1 ? "s" : ""} sans le devis signé et cacheté par le client` } : null} />

      <PlierTout key={onglet} />

      {onglet === "informations" && (
        <>
        <Partie code="informations/informations" titre="Informations" corps="px-4 pb-4 md:px-6 md:pb-6">
          <dl className="grid gap-x-8 gap-y-4 sm:grid-cols-2">
            {infos.map(([k, v]) => (
              <div key={k} className={k === "Description" ? "sm:col-span-2" : undefined}>
                <dt className="text-[12px] font-semibold text-attenue">{k}</dt>
                <dd className="mt-0.5 whitespace-pre-line">{v}</dd>
              </div>
            ))}
          </dl>
        </Partie>
        <IngenieurEtude projetId={p.id} code="informations/ingenieur" lectureSeule={lecture} />
        <DemandeOrigine d={demande} />
        </>
      )}
      {onglet === "dalles" && <DallesProjet key={`dalles-${version}`} projetId={p.id} ecriture={peutEcrire(user, "dalles") && !lecture} lectureSeule={lecture} onChange={charger}
        extraction={ref && !lecture ? { projet: { id: p.id, code: p.code, libelle: p.libelle, entite: p.entite }, entites: ref.entites } : undefined} />}
      {onglet === "commercial" && (
        <>
          {voitMontants(user) && <DevisProjet key={`devis-${version}`} projetId={p.id} dalles={dalles} lectureSeule={lecture} />}
          {peutLire(user, "contrats") && <ContratsProjet key={`contrats-${version}`} projetId={p.id} />}
        </>
      )}
      {onglet === "preexecution" && (
        <>
          <IngenieurEtude projetId={p.id} code="preexecution/ingenieur" lectureSeule={lecture} />
          <div className="mt-5">
            <PreExecutionProjet key={`preexecution-${version}`} projetId={p.id} lectureSeule={lecture}
              dalles={dalles && dalles.map((d) => ({ id: d.id, reference: d.reference, emplacement: emplacement(d), surface: d.surface }))}
              fichiersOuverts={fichiersDe} onFermer={() => setFichiersDe(null)}
              sansPanneau={<FichiersEtRemarques code="preexecution/ecarts" key={`fichiers-${version}`} projetId={p.id} niveau="pre_execution" fichiersOuverts={fichiersDe} onFermer={() => setFichiersDe(null)} lectureSeule={lecture}
                titre="Fichiers par dalle" aide="Plans et pièces propres à chaque dalle. « Valider les fichiers » les déclare prêts pour les plans d'exécution et prévient le dessinateur en chef, dalle par dalle ; c'est distinct de la validation du chiffrage de la pré-exécution."
                dalles={(dalles ?? []).map((d) => ({ id: d.id, reference: d.reference, emplacement: emplacement(d), surface: d.surface }))} />} />
          </div>
        </>
      )}
      {onglet === "execution" && <ExecutionProjet key={`execution-${version}`} projetId={p.id} dalles={dalles} ouverte={dalleExecution} onOuvrir={(d) => { setFichiersDe(null); setDalleOuverte(d); }} lectureSeule={lecture} onChange={charger} />}
      {onglet === "chantier" && <ChantierProjet key={`chantier-${version}`} projetId={p.id} dalles={dalles} ouverte={dalleOuverte} onOuvrir={setDalleOuverte} onChange={charger} />}
      {onglet === "livraisons" && <LivraisonsFactures key={`livraisons-${version}`} projetId={p.id} lectureSeule={lecture} onChange={charger} />}
      {onglet === "paiements" && (
        <>
          {peutGererCommercial(user) && voitMontants(user) && <SituationProjet key={`situation-${version}`} projetId={p.id} />}
          {voitMontants(user) && <PaiementsProjet key={`paiements-${version}`} projetId={p.id} onChange={() => setVersion((v) => v + 1)} />}
          {voitDepenses && <DepensesProjet key={`depenses-${version}`} projetId={p.id} />}
        </>
      )}
      {onglet === "courriers" && <CourriersProjet key={`courriers-${version}`} projetId={p.id} />}
      {onglet === "intervenants" && (
        <>
          <EquipeProjet key={`equipe-${version}`} projetId={p.id} lectureSeule={lecture} />
          <PartenairesProjet key={`partenaires-${version}`} projetId={p.id} ecriture={ecriture && !lecture} />
        </>
      )}
      {onglet === "documents" && (
        <DocumentsProjet key={`documents-${version}`} projetId={p.id} lectureSeule={lecture} />
      )}

      <MessagerieProjet projetId={p.id} titre={`${p.code} · ${p.libelle}`} ecriture={!p.supprime} ouvertAuDepart={ancienneRemarque} />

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
        {user && ["ingenieur_chef", "ingenieur"].includes(user.role) && (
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
    </FicheFermee.Provider>
  );
}

function DocumentsProjet({ projetId, lectureSeule }: { projetId: string; lectureSeule: boolean }) {
  const [nb, setNb] = useState<number>();
  return (
    <Partie code="documents/documents" titre="Documents" nb={nb} corps="px-4 pb-4 md:px-6 md:pb-6">
      <Documents sansCadre onNombre={setNb} contexte="projet" cibleId={projetId} lectureSeule={lectureSeule} aide="Plans d'architecte, courriers, photos. Plusieurs fichiers à la fois." />
    </Partie>
  );
}

/** Fichiers des dalles de la pré-exécution, avec la validation des fichiers de chaque dalle. */
function FichiersEtRemarques(props: React.ComponentProps<typeof DallesDuNiveau>) {
  return <DallesDuNiveau {...props} validation={useFichiersDalles(props.projetId)} />;
}

/** Revient à la liste telle qu'elle était filtrée (adresse gardée par la page « Projets »). */
function Retour() {
  const [liste, setListe] = useState("/projets");
  useEffect(() => { try { setListe(sessionStorage.getItem("progix.projets.liste") ?? "/projets"); } catch { /* stockage refusé */ } }, []);
  return (
    <Link href={liste} className="mb-4 inline-flex items-center gap-1.5 text-[13px] font-semibold text-secondaire hover:text-marine">
      <ArrowLeft size={15} />Tous les projets
    </Link>
  );
}
