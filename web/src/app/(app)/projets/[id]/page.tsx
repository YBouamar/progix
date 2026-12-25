"use client";

import { use, useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { ArrowLeft, ArrowLeftRight, ChevronDown, Lock, Pencil, RotateCcw, Trash2, Unlock } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { commercialLimite, peut, peutSupprimerEngage, peutSupprimerProjet, peutEcrire, peutGererProjets, peutLire, useAuth, voitMontants } from "@/lib/auth";
import { AvisActualisation, messagerieSeule, useActualisation } from "@/lib/temps-reel";
import { estAncreMessagerie, sectionDepuisAncre, sectionParDefaut, sectionsProjet, useProjetCourant, voitDepenses, voitFactures, voitVentesDirectes } from "@/lib/sections-projet";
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
import { DemandeOrigine } from "./demande-origine";
import { DevisProjet } from "./devis";
import { EtudesProjet } from "./etudes";
import { PreExecutionProjet } from "./pre-execution";
import { DepensesProjet } from "./depenses";
import { ContratsProjet } from "./contrats";
import { VentesDirectesProjet } from "./ventes";
import { CourriersProjet } from "./courriers";
import { PartenairesProjet } from "./partenaires";
import { MessagerieProjet } from "./messagerie";
import { ChantierProjet } from "./chantier";
import { type DalleSuivie, emplacement, ExecutionProjet } from "./execution";
import { IngenieurProjet } from "./ingenieur-execution";
import { DallesDuNiveau } from "./remarques-dalles";
import { useFichiersDalles } from "./fichiers-dalles";
import { SituationProjet } from "./situation";
import { PaiementsProjet } from "./paiements";
import { LivraisonsFactures } from "./livraisons-factures";
import { ParcoursProjet, type PreExecutionResume, type DevisResume } from "./parcours";
import { TON_STATUT, type ProjetDetail, type Referentiel } from "../types";
import { POST_TENSION, estPrestation, libelleActivite, useActivites } from "@/lib/activites";
import { ZonesActivite } from "./zones";
import { Partie, PlierTout } from "@/components/ui/partie";
import { viserParties } from "@/lib/parties";

type Action = "bloquer" | "supprimer";
/** Suivi des zones d'une autre activité : `onglet` dit où se suit chaque étape, l'exécution ou le chantier. */
type SuiviZones = {
  etapes: { id: string; onglet: "execution" | "chantier" }[];
  zones: { dalleId: string; surface: number; faites: number; total: number; courante: string | null; etapes: { etapeId: string; courante: boolean }[] }[];
};
/** Une dalle est réalisée à la fin de ses 11 étapes. */
const NB_ETAPES = 11;
/** Une dalle est coulée à la fin de l'étape 7 (coulage du béton). */
const ETAPE_COULAGE = 7;
/** Avancement des dalles (post-tension, 11 étapes) ou des zones (autres activités, étapes de l'activité : `total`). */
type Avancement = { nb: number; surface: number; realisees: number; etapes: number; coulees: number; total?: number };
/** Parties d'un onglet qu'une ancienne ancre visait : elles s'ouvrent, même pliées sur cet appareil. */
const PARTIES_VISEES: Record<string, string> = { depenses: "paiements/depenses", factures: "livraisons/factures", equipe: "intervenants/equipe", devis: "commercial/devis", contrat: "commercial/contrats", contrats: "commercial/contrats", equipes: "intervenants/equipe", ventes: "livraisons/ventes" };

export default function ProjetFiche({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const { user } = useAuth();
  const activites = useActivites();
  const { couleurs } = useThemesEntite();
  // Commercial limité à son portefeuille : la fiche en consultation seulement (décidé le 2026-12-14).
  const consultationSeule = commercialLimite(user);
  const ecriture = peut(user, "equipe_projet", 2) && !consultationSeule;
  const direction = peutSupprimerEngage(user);
  // Onglets de la fiche : seuls ceux que la fonction peut consulter. L'onglet ouvert est gardé dans l'ancre de l'adresse ;
  // la barre blanche (ordinateur) ou le sélecteur (téléphone) le change.
  const [contexte, setContexte] = useState<{ masquees: string[]; zones: boolean }>({ masquees: [], zones: false });
  const sections = sectionsProjet(user, contexte);
  const visible = (code: string) => sections.some((x) => x.code === code);
  const [choix, setChoix] = useState("");
  // Dalle ouverte dans l'onglet Exécution ou Chantier, et dalle dont les fichiers s'ouvrent dans la pré-exécution : gardées ici, les onglets se rechargent.
  const [dalleOuverte, setDalleOuverte] = useState<string | null>(null);
  const [fichiersDe, setFichiersDe] = useState<string | null>(null);
  // Lien vers le suivi d'une dalle sans onglet précis : il s'ouvre selon l'étape de la dalle, une fois les dalles lues.
  const [suiviDe, setSuiviDe] = useState<string | null>(null);
  // Pré-exécution : dalles dont le panneau des écarts montre les remarques ; les autres les gardent dans « Fichiers par dalle ».
  const [dallesEcarts, setDallesEcarts] = useState<string[] | null>(null);
  const [ancienneRemarque, setAncienneRemarque] = useState(false);
  const lireAdresse = useCallback(() => {
    const ancre = window.location.hash.slice(1), q = new URLSearchParams(window.location.search);
    const suivi = q.get("suivi"), fichiers = q.get("fichiers"), libre = !ancre || ancre === "dalles";
    setAncienneRemarque(estAncreMessagerie(ancre));
    setSuiviDe(suivi && libre ? suivi : null);
    // Un lien vers une dalle montre tout ce qui la concerne, quel que soit le pli de l'appareil.
    viserParties([...(suivi ? ["execution", "chantier", ...(ancre === "preexecution" ? ["preexecution/ecarts", "preexecution/fichiers"] : [])] : []), ...(fichiers ? ["execution", "preexecution/ecarts", "preexecution/fichiers"] : []), ...(PARTIES_VISEES[ancre] ? [PARTIES_VISEES[ancre]] : [])]);
    setDalleOuverte(suivi);
    setFichiersDe(fichiers);
    setChoix(suivi && libre ? "execution" : fichiers && libre ? "preexecution" : sectionDepuisAncre(ancre));
  }, []);
  useEffect(() => {
    lireAdresse();
    window.addEventListener("hashchange", lireAdresse);
    window.addEventListener("popstate", lireAdresse);
    return () => { window.removeEventListener("hashchange", lireAdresse); window.removeEventListener("popstate", lireAdresse); };
  }, [lireAdresse, id]);
  // Les fichiers d'une dalle se lisent aussi dans l'exécution pour qui n'a pas la pré-exécution.
  const onglet = visible(choix) ? choix : choix === "preexecution" && fichiersDe ? "execution" : !choix ? sectionParDefaut(user) : "informations";
  const dalleExecution = dalleOuverte ?? (visible("preexecution") ? null : fichiersDe);
  /** Change d'onglet ; le retour du navigateur ramène au précédent. */
  const ouvrir = useCallback((code: string) => {
    viserParties([]);
    setChoix(code); setDalleOuverte(null); setFichiersDe(null); setSuiviDe(null);
    window.history.pushState(null, "", `${window.location.pathname}#${code}`);
  }, []);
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
  const [dalles, setDalles] = useState<DalleSuivie[] | null>(null);
  const dallesIds = (dalles ?? []).map((d) => d.id);
  const [zones, setZones] = useState<SuiviZones | null>(null);
  useEffect(() => {
    if (!suiviDe || !dalles) return;
    if (contexte.zones && !zones) return;
    const enCours = zones?.zones.find((z) => z.dalleId === suiviDe)?.etapes.find((e) => e.courante);
    const auChantier = contexte.zones ? zones?.etapes.find((e) => e.id === enCours?.etapeId)?.onglet === "chantier" : (dalles.find((d) => d.id === suiviDe)?.etapesFaites ?? 0) >= 2;
    if (auChantier) setChoix("chantier");
    setSuiviDe(null);
  }, [suiviDe, dalles, zones, contexte.zones]);

  // Les onglets de la barre blanche : celui qui est ouvert, et leurs repères.
  useEffect(() => {
    if (!p) return;
    definir({
      id: p.id, code: p.code, libelle: p.libelle,
      alertes: devisSansPdf > 0 ? { commercial: `${devisSansPdf} devis validé${devisSansPdf > 1 ? "s" : ""} sans le devis signé et cacheté par le client` } : {},
      compteurs: avancement && avancement.nb > 0 ? { [contexte.masquees.includes("chantier") ? "execution" : "chantier"]: `${avancement.realisees}/${avancement.nb}` } : {},
      ...contexte, courante: onglet, ouvrir,
    });
  }, [p, devisSansPdf, avancement, contexte, onglet, ouvrir, definir]);
  useEffect(() => () => definir(null), [definir]);

  const charger = useCallback(() => {
    // Avancement du chantier, relu après chaque action de suivi : 11 étapes par dalle en post-tension, étapes de l'activité par zone sinon.
    api<ProjetDetail>(`/projets/${id}`).then((projet) => {
      setP(projet);
      const lues = api<{ dalles: DalleSuivie[] }>(`/projets/${id}/dalles`).then((r) => (setDalles(r.dalles), r));
      if (projet.activite === POST_TENSION) {
        setContexte((c) => (c.zones || c.masquees.length ? { masquees: [], zones: false } : c));
        lues.then((r) => setAvancement({
          nb: r.dalles.length, surface: r.dalles.reduce((s, d) => s + d.surface, 0),
          realisees: r.dalles.filter((d) => d.etapesFaites >= NB_ETAPES).length,
          etapes: r.dalles.reduce((s, d) => s + Math.min(d.etapesFaites, NB_ETAPES), 0),
          coulees: r.dalles.filter((d) => d.etapesFaites >= ETAPE_COULAGE).length,
        })).catch(() => setAvancement(null));
      } else {
        // Autre activité : pas de pré-exécution (données ADAPT), et pas d'onglet Chantier quand toutes ses étapes se suivent dans Exécution (services).
        const adapter = (chantier: boolean) => setContexte({ masquees: chantier ? ["preexecution"] : ["preexecution", "chantier"], zones: true });
        lues.catch(() => undefined);
        api<SuiviZones>(`/projets/${id}/suivi-activite`)
          .then((r) => (setZones(r), adapter(r.etapes.some((e) => e.onglet === "chantier")), r))
          .then((r) => setAvancement({
            nb: r.zones.length, surface: r.zones.reduce((s, z) => s + z.surface, 0),
            realisees: r.zones.filter((z) => !z.courante).length, etapes: r.zones.reduce((s, z) => s + z.faites, 0),
            coulees: r.zones.filter((z) => z.faites > 0).length, total: r.zones.reduce((s, z) => s + z.total, 0),
          })).catch(() => { adapter(true); setAvancement(null); });
      }
    }).catch((e) => setErreur(e instanceof ApiError ? (e.status === 404 ? "Projet introuvable." : e.message) : "Chargement impossible."));
  }, [id]);

  useEffect(() => { charger(); api<Referentiel>("/projets/referentiel").then(setRef).catch(() => undefined); }, [charger]);

  // Mises à jour en direct : une modification du projet, de ses dalles ou de leurs fichiers recharge la fiche et ses onglets.
  // Les messages et les remarques de dalle se tiennent à jour eux-mêmes : ils ne rechargent rien ici.
  const sujets = [`projet:${id}`, `cible:${id}`, ...dallesIds.flatMap((d) => [`dalle:${d}`, `cible:${d}`])];
  const { enAttente, actualiser } = useActualisation((x) => !messagerieSeule(x) && x.some((y) => sujets.includes(y)),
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

  const lecture = p.supprime || consultationSeule;
  const zonesActivite = p.activite !== POST_TENSION;
  const simples = (dalles ?? []).map((d) => ({ id: d.id, reference: d.reference, emplacement: emplacement(d), surface: d.surface }));

  return (
    // Place en bas de page : la bulle des messages ne couvre jamais la fin d'un formulaire.
    <div className="pb-24">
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
              <button type="button" onClick={() => ouvrir(visible("chantier") ? "chantier" : "execution")} title="Ouvrir le suivi" className="cursor-pointer text-left max-md:col-span-3 md:min-w-[220px] md:flex-1">
                <div className="flex items-baseline justify-between gap-3 text-[12px] font-semibold text-attenue">
                  <span>Avancement du chantier</span>
                  <span className="font-display text-[13px] text-texte">{avancement.etapes} étape{avancement.etapes > 1 ? "s" : ""} sur {total}</span>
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

      {/* Titre de l'onglet ouvert ; sur téléphone, il ouvre la liste des onglets (la barre du haut n'y est pas). */}
      <div className="mt-6 flex items-center gap-3">
        <h2 className="text-lg font-bold max-md:hidden">{sections.find((s) => s.code === onglet)?.label}</h2>
        <button type="button" onClick={() => setChoixSection(true)} aria-haspopup="dialog"
          className="flex min-h-12 w-full cursor-pointer items-center justify-between gap-3 rounded-xl border border-bordure-forte bg-white px-4 text-left font-display text-[16px] font-bold md:hidden">
          <span className="flex items-center gap-2">
            {sections.find((s) => s.code === onglet)?.label}
            {onglet === (visible("chantier") ? "chantier" : "execution") && avancement && avancement.nb > 0 && <span className="font-display text-[13px] text-attenue">{avancement.realisees}/{avancement.nb}</span>}
          </span>
          <ChevronDown size={18} aria-hidden className="text-secondaire" />
        </button>
      </div>
      <Sheet open={choixSection} onOpenChange={setChoixSection} title="Onglets du projet" description={`${p.code} · ${p.libelle}`}>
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
                    {s.code === "commercial" && devisSansPdf > 0 && <span role="img" aria-label="Devis signé manquant" className="ml-2 h-2 w-2 shrink-0 rounded-full bg-orange-texte" />}
                  </button>
                ))}
              </div>
            </div>
          ))}
        </div>
      </Sheet>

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
        <DemandeOrigine key={`demande-${version}`} projetId={p.id} />
        </>
      )}
      {onglet === "dalles" && (zonesActivite
        ? <ZonesActivite key={`zones-${version}`} vue="zones" projetId={p.id} ecriture={peutEcrire(user, "dalles") && !lecture} lectureSeule={lecture} onChange={charger} />
        : <DallesProjet key={`dalles-${version}`} projetId={p.id} ecriture={peutEcrire(user, "dalles") && !lecture} lectureSeule={lecture} onChange={charger}
            extraction={ref && !p.supprime ? { projet: { id: p.id, code: p.code, libelle: p.libelle, entite: p.entite }, entites: ref.entites } : undefined} />)}
      {onglet === "commercial" && (
        <>
          {peut(user, "devis") && <DevisProjet key={`devis-${version}`} projetId={p.id} dalles={dalles} lectureSeule={lecture} />}
          {peutLire(user, "contrats") && <ContratsProjet key={`contrats-${version}`} projetId={p.id} />}
          {/* Études des dalles (affectation, clôture), avec les droits de la page Études (décidé le 2026-12-14). */}
          {peut(user, "devis") && peut(user, "etudes") && !zonesActivite && <EtudesProjet key={`etudes-${version}`} projetId={p.id} />}
        </>
      )}
      {onglet === "preexecution" && (
        <>
          <div className="mt-5"><PreExecutionProjet key={`preexec-${version}`} projetId={p.id} lectureSeule={lecture} onChange={chargerDevisSansPdf} onDallesEcarts={setDallesEcarts} /></div>
          <FichiersEtRemarques code="preexecution/fichiers" key={`fichiers-${version}`} projetId={p.id} niveau="pre_execution" ailleurs={dallesEcarts} fichiersOuverts={fichiersDe} onFermer={() => setFichiersDe(null)} lectureSeule={lecture}
            titre="Fichiers par dalle" aide="Plans et pièces propres à chaque dalle. « Valider les fichiers » les déclare prêts pour les plans d'exécution et prévient le dessinateur en chef, dalle par dalle ; c'est distinct de la validation du chiffrage, plus haut." dalles={simples} />
        </>
      )}
      {onglet === "execution" && !zonesActivite && (
        <ExecutionProjet key={`execution-${version}`} projetId={p.id} dalles={dalles} ouverte={dalleExecution} onOuvrir={(d) => { setFichiersDe(null); setDalleOuverte(d); }} lectureSeule={lecture} onChange={charger} />
      )}
      {onglet === "execution" && zonesActivite && (
        <>
          <IngenieurProjet key={`ingenieur-${version}`} projetId={p.id} role="ingenieur" horsPlans lectureSeule={lecture} />
          <ZonesActivite key={`execution-${version}`} vue="execution" projetId={p.id} ouverte={dalleOuverte} onOuvrir={setDalleOuverte} ecriture={false} lectureSeule={lecture} onChange={charger} />
          <DallesDuNiveau code="execution/fichiers" key={`fichiers-${version}`} projetId={p.id} niveau="execution" fichiersOuverts={fichiersDe} onFermer={() => setFichiersDe(null)} lectureSeule={lecture}
            titre="Fichiers par zone" aide="Plans et pièces propres à chaque zone." dalles={simples} />
        </>
      )}
      {onglet === "chantier" && (zonesActivite
        ? <ZonesActivite key={`chantier-${version}`} vue="chantier" projetId={p.id} ouverte={dalleOuverte} onOuvrir={setDalleOuverte} ecriture={false} lectureSeule={lecture} onChange={charger} />
        : <ChantierProjet key={`chantier-${version}`} projetId={p.id} dalles={dalles} ouverte={dalleOuverte} onOuvrir={setDalleOuverte} onChange={charger} />)}
      {onglet === "livraisons" && (
        <>
          <LivraisonsFactures key={`livraisons-${version}`} projetId={p.id} livraisons={peutLire(user, "livraisons")} factures={voitFactures(user)} prestation={estPrestation(activites, p.activite)} lectureSeule={lecture} onChange={charger} />
          {voitVentesDirectes(user) && (
            <Partie code="livraisons/ventes" titre="Ventes directes rattachées au projet" corps="px-4 pb-4 md:px-6 md:pb-6">
              <VentesDirectesProjet key={`ventes-${version}`} projetId={p.id} />
            </Partie>
          )}
        </>
      )}
      {onglet === "paiements" && (
        <>
          {peut(user, "factures") && <SituationProjet key={`situation-${version}`} projetId={p.id} />}
          {voitMontants(user) && <PaiementsProjet key={`paiements-${version}`} projetId={p.id} onChange={() => setVersion((v) => v + 1)} />}
          {voitDepenses(user) && <DepensesProjet key={`depenses-${version}`} projetId={p.id} />}
        </>
      )}
      {onglet === "courriers" && <CourriersProjet key={`courriers-${version}`} projetId={p.id} />}
      {onglet === "intervenants" && (
        <>
          <EquipeProjet key={`equipe-${version}`} projetId={p.id} lectureSeule={lecture} prestation={estPrestation(activites, p.activite)} />
          <PartenairesProjet key={`partenaires-${version}`} projetId={p.id} ecriture={ecriture && !p.supprime} />
        </>
      )}
      {onglet === "documents" && (
        <DocumentsProjet key={`documents-${version}`} projetId={p.id} lectureSeule={lecture} />
      )}

      <MessagerieProjet projetId={p.id} titre={`${p.code} · ${p.libelle}`} ecriture={!lecture && peut(user, "projets", 2)} ouvertAuDepart={ancienneRemarque} />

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

function Retour() {
  return (
    <Link href="/projets" className="mb-4 inline-flex items-center gap-1.5 md:hidden text-[13px] font-semibold text-secondaire hover:text-marine">
      <ArrowLeft size={15} />Tous les projets
    </Link>
  );
}
