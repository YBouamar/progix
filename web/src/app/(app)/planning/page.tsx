"use client";

import { Fragment, Suspense, useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { CalendarDays, FileText, List, Paperclip, Pencil, Plus, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDate } from "@/lib/utils";
import { Agenda, BarrePeriode, bornes, ecrire, plusJours, type EvenementAgenda, type Periode } from "@/components/agenda";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Bascule } from "@/components/ui/bascule";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { BadgeEntite } from "@/components/badge-entite";
import { DemandeForm } from "./demande-form";
import { DemandeSheet } from "./demande-sheet";
import { TEXTE_ALERTE, TON_ETAT, type AgendaDemandes, type Demande, type DemandeDetail, type GroupeDemandes, type ListeDemandes, type ReferentielPlanning } from "./types";

const PAGE = 50;
/** Vue et période choisies : gardées sur l'appareil. */
const CLE_VUE = "progix-planning-vue", CLE_PERIODE = "progix-planning-periode";
/** Une page laissée ouverte relit les alertes : elles changent avec le jour, sans qu'aucune demande ne soit modifiée. */
const RELECTURE = 5 * 60_000;

const lire = (cle: string) => { try { return localStorage.getItem(cle); } catch { return null; } };
const garder = (cle: string, v: string) => { try { localStorage.setItem(cle, v); } catch { /* stockage indisponible */ } };

/** L'adresse porte la demande ouverte (?demande=...) : la cloche s'en sert. */
export default function PlanningPage() {
  return <Suspense fallback={null}><Planning /></Suspense>;
}

function Planning() {
  const { user } = useAuth();
  const router = useRouter();
  const ouverte = useSearchParams().get("demande");
  const ecriture = peutEcrire(user, "planning");
  const [vue, setVue] = useState<"agenda" | "liste" | null>(null);
  const [periode, setPeriode] = useState<Periode>("mois");
  const [ancre, setAncre] = useState(() => new Date().toLocaleDateString("fr-CA"));
  const [ref, setRef] = useState<ReferentielPlanning | null>(null);
  const [etat, setEtat] = useState("ouvertes");
  const [alerte, setAlerte] = useState("");
  /** Filtre de la liste sur la date limite ; « En retard » est le même choix que le compteur du haut. */
  const [quand, setQuand] = useState("");
  const [entre, setEntre] = useState({ du: "", au: "" });
  const [ingenieur, setIngenieur] = useState("");
  const [entite, setEntite] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [liste, setListe] = useState<ListeDemandes | null>(null);
  const [agenda, setAgenda] = useState<AgendaDemandes | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
  const [erreursDates, setErreursDates] = useState<Record<string, string>>({});
  const [edition, setEdition] = useState<DemandeDetail | null>(null);
  /** Fichiers choisis à la création qui n'ont pas pu être déposés : dit dans la demande ouverte. */
  const [manques, setManques] = useState<{ id: string; noms: string[] } | null>(null);

  useEffect(() => { setVue(lire(CLE_VUE) === "agenda" ? "agenda" : "liste"); if (lire(CLE_PERIODE) === "semaine") setPeriode("semaine"); }, []);
  const chargerRef = useCallback(() => api<ReferentielPlanning>("/planning/referentiel").then(setRef).catch(() => undefined), []);
  useEffect(() => { void chargerRef(); }, [chargerRef]);
  useEffect(() => {
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  const { du, au } = bornes(ancre, periode);
  const lecture = useRef(0);
  /** Liste relue pendant qu'une date se tape sur une ligne : montrée à la fin de la frappe. */
  const enAttente = useRef<ListeDemandes | null>(null);
  const focus = useRef<string | null>(null);
  const montrer = useCallback((r: ListeDemandes) => {
    if (document.querySelector("[data-en-saisie]")) { enAttente.current = r; return; }
    enAttente.current = null;
    focus.current = (document.activeElement as HTMLElement | null)?.dataset.cle ?? null;
    setListe(r);
  }, []);
  // Une ligne qui change de groupe se déplace dans la page : le champ où l'on se trouvait reprend le focus, sans défilement.
  useLayoutEffect(() => {
    const cle = focus.current;
    focus.current = null;
    if (!cle || document.activeElement !== document.body) return;
    const y = window.scrollY;
    [...document.querySelectorAll<HTMLElement>(`[data-cle="${cle}"]`)].find((x) => x.offsetParent)?.focus({ preventScroll: true });
    // Chrome défile malgré « preventScroll » sur un champ date : la position est remise.
    if (window.scrollY !== y) window.scrollTo(0, y);
  }, [liste]);
  useEffect(() => {
    const fin = () => setTimeout(() => { if (enAttente.current) montrer(enAttente.current); }, 0);
    document.addEventListener("focusout", fin);
    return () => document.removeEventListener("focusout", fin);
  }, [montrer]);
  const charger = useCallback(async () => {
    if (!vue) return;
    // Seule la dernière lecture demandée s'affiche, quel que soit l'ordre des réponses.
    const n = ++lecture.current;
    const p = new URLSearchParams();
    for (const [k, v] of Object.entries({ etat, alerte, ingenieur, entite, q, ...(vue === "agenda" ? { du, au } : { quand: quand === "periode" ? "" : quand, limiteDu: quand === "periode" ? entre.du : "", limiteAu: quand === "periode" ? entre.au : "", page: String(page), pageSize: String(PAGE) }) })) if (v) p.set(k, v);
    try {
      const r = await api<ListeDemandes | AgendaDemandes>(`/planning?${p}`);
      if (n !== lecture.current) return;
      if (vue === "agenda") setAgenda(r as AgendaDemandes); else montrer(r as ListeDemandes);
      setErreur("");
    } catch (e) { if (n === lecture.current) setErreur(e instanceof ApiError ? e.message : "Chargement impossible."); }
  }, [vue, etat, alerte, quand, entre, ingenieur, entite, q, page, du, au, montrer]);
  useEffect(() => { void charger(); }, [charger]);
  useEffect(() => { const t = setInterval(() => void charger(), RELECTURE); return () => clearInterval(t); }, [charger]);
  useActualisation((s) => s.includes("type:DemandePlanning") || s.includes("type:Fichier"), () => { void charger(); void chargerRef(); }, { forcer: true });

  const donnees = vue === "agenda" ? agenda : liste;
  const aujourdhui = donnees?.aujourdhui ?? new Date().toLocaleDateString("fr-CA");
  const compteurs = donnees?.compteurs;
  const filtre = (v: string, set: (v: string) => void) => { set(v); setPage(1); };
  const choisirVue = (v: "agenda" | "liste") => { garder(CLE_VUE, v); setVue(v); };
  const choisirPeriode = (v: Periode) => { garder(CLE_PERIODE, v); setPeriode(v); };
  const ouvrir = (id: string) => router.push(`/planning?demande=${id}`, { scroll: false });
  const pages = liste ? Math.max(1, Math.ceil(liste.total / PAGE)) : 1;
  const filtree = !!(q || ingenieur || entite || alerte || quand || etat !== "ouvertes");
  const choisirQuand = (v: string) => { setAlerte(v === "retard" ? v : ""); setQuand(v === "retard" ? "" : v); if (v === "retard") setEtat("ouvertes"); setPage(1); };
  const modifier = (id: string) => { api<DemandeDetail>(`/planning/${id}`).then(setEdition).catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible.")); };

  // Compteurs : un clic ne garde que ces demandes, un second clic les rend toutes.
  const puces = [
    { cle: "retard", label: "En retard", nb: compteurs?.retard ?? 0, actif: alerte === "retard", ton: "border-rouge-vif/40 bg-rouge-fond text-rouge-texte", choix: () => { filtre(alerte === "retard" ? "" : "retard", setAlerte); setQuand(""); setEtat("ouvertes"); } },
    { cle: "proche", label: "Dans les 24 h", nb: compteurs?.proche ?? 0, actif: alerte === "proche", ton: "border-gaine/60 bg-orange-fond text-orange-texte", choix: () => { filtre(alerte === "proche" ? "" : "proche", setAlerte); setQuand(""); setEtat("ouvertes"); } },
    { cle: "a_affecter", label: "À affecter", nb: compteurs?.aAffecter ?? 0, actif: etat === "a_affecter", ton: "border-violet-texte/30 bg-violet-fond text-violet-texte", choix: () => { filtre(etat === "a_affecter" ? "ouvertes" : "a_affecter", setEtat); setAlerte(""); } },
  ];
  const enEvenement = (d: Demande): EvenementAgenda => ({
    cle: d.id, jour: d.dateLimite, titre: d.libelle, detail: [d.demandeDevis?.code, TEXTE_ALERTE[d.alerte] || d.etatLabel, d.ingenieurs.map((i) => i.nom).join(", ")].filter(Boolean).join(" · "),
    ton: d.alerte !== "aucune" ? d.alerte : d.etat === "envoyee" || d.etat === "annulee" ? d.etat : "autre", barre: d.etat === "annulee", onOuvrir: () => ouvrir(d.id),
  });

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <Bascule label="Affichage" valeur={vue} onChange={choisirVue}
          options={[{ code: "liste", label: "Liste", icone: <List size={15} aria-hidden /> }, { code: "agenda", label: "Agenda", icone: <CalendarDays size={15} aria-hidden /> }]} />
        <div className="bande flex flex-wrap gap-2 max-md:order-last max-md:w-[calc(100%+2rem)]">
          {puces.map((x) => (
            <button key={x.cle} type="button" aria-pressed={x.actif} onClick={x.choix}
              className={cn("flex min-h-9 cursor-pointer items-center gap-2 rounded-full border px-3.5 text-[13px] font-semibold", x.nb > 0 || x.actif ? x.ton : "border-bordure-forte bg-white text-secondaire", x.actif && "ring-2 ring-inset ring-marine")}>
              {x.label}<span className="font-display">{x.nb}</span>
            </button>
          ))}
        </div>
        {ecriture && <Button className="ml-auto max-md:fixed max-md:bottom-[calc(72px+max(env(safe-area-inset-bottom),8px))] max-md:right-4 max-md:z-20 max-md:h-12 max-md:rounded-full max-md:px-5 max-md:shadow-lg" disabled={!ref} onClick={() => setCreation(true)}><Plus size={16} />Nouvelle demande</Button>}
      </div>

      <div className="mb-5 grid grid-cols-2 gap-3 md:flex md:flex-wrap md:items-center">
        <div className="relative col-span-2 md:w-72">
          <Search size={16} className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
          <Input type="search" className="h-11 pl-9 md:h-10" placeholder="Rechercher une demande" aria-label="Rechercher une demande" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        <Select className="max-md:pl-2 max-md:pr-5 md:w-auto" aria-label="Filtrer par état" value={etat} onChange={(e) => { filtre(e.target.value, setEtat); setAlerte(""); }}>
          <option value="ouvertes">État : à traiter</option>
          <option value="">Tous les états</option>
          {ref?.etats.map((e) => <option key={e.code} value={e.code}>{e.label}</option>)}
        </Select>
        <Select className="max-md:pl-2 max-md:pr-5 md:w-auto" aria-label="Filtrer par société" value={entite} onChange={(e) => filtre(e.target.value, setEntite)}>
          {(ref?.entites.length ?? 2) > 1 && <option value="">Société : toutes</option>}
          {ref?.entites.map((e) => <option key={e.code} value={e.code}>{e.code}</option>)}
        </Select>
        {vue === "liste" && (
          <Select className="max-md:pl-2 max-md:pr-5 md:w-auto" aria-label="Filtrer par date limite" value={alerte === "retard" ? "retard" : quand} onChange={(e) => choisirQuand(e.target.value)}>
            <option value="">Date limite : toutes</option>
            <option value="retard">En retard</option>
            <option value="aujourdhui">Aujourd&apos;hui</option>
            <option value="semaine">Cette semaine</option>
            <option value="sans_date">Sans date</option>
            <option value="periode">Du... au...</option>
          </Select>
        )}
        <Select className={cn("max-md:pl-2 max-md:pr-5 md:w-auto md:max-w-64", vue === "agenda" && "max-md:col-span-2")} aria-label="Filtrer par ingénieur" value={ingenieur} onChange={(e) => filtre(e.target.value, setIngenieur)}>
          <option value="">Ingénieur : tous</option>
          {ref?.ingenieurs.map((i) => <option key={i.id} value={i.id}>{i.nom}{i.actif ? "" : " (inactif)"}</option>)}
        </Select>
        {vue === "liste" && quand === "periode" && (
          <div className="col-span-2 grid grid-cols-2 gap-3 md:flex md:w-full" data-sans-saisie>
            <Field label="Date limite du" className="md:w-44"><Input type="date" value={entre.du} onChange={(e) => { setEntre({ ...entre, du: e.target.value }); setPage(1); }} /></Field>
            <Field label="au" className="md:w-44"><Input type="date" value={entre.au} onChange={(e) => { setEntre({ ...entre, au: e.target.value }); setPage(1); }} /></Field>
          </div>
        )}
      </div>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {vue === "agenda" && (
        <>
          <BarrePeriode ancre={ancre} periode={periode} aujourdhui={aujourdhui} onAncre={setAncre} onPeriode={choisirPeriode} />
          {agenda ? <Agenda ancre={ancre} periode={periode} items={agenda.items.map(enEvenement)} sansDate={agenda.sansDate.map(enEvenement)} aujourdhui={aujourdhui}
            textes={{ jourVide: "Aucune demande à envoyer.", periodeVide: "Aucune demande à envoyer sur cette période.", sansDate: "Demandes sans date limite", toutSansDate: (n) => `Voir les ${n} demandes sans date` }} /> : !erreur && <AttenteLignes />}
        </>
      )}

      {vue === "liste" && !liste && !erreur && <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>}
      {vue === "liste" && liste && (
        <>
          <Cartes liste={liste} onOuvrir={ouvrir} onModifier={modifier} onDate={charger} erreurs={erreursDates} onErreur={(id, m) => setErreursDates((x) => ({ ...x, [id]: m }))} />
          <Tableau liste={liste} onOuvrir={ouvrir} onModifier={modifier} onDate={charger} erreurs={erreursDates} onErreur={(id, m) => setErreursDates((x) => ({ ...x, [id]: m }))} />
          {liste.items.length === 0 && (
            <div className="rounded-xl border border-bordure bg-white px-6 py-14 text-center">
              <div className="font-display font-bold">{filtree ? "Aucune demande ne correspond" : "Aucune demande à traiter"}</div>
              <div className="text-secondaire">{filtree ? "Modifiez la recherche ou les filtres." : ecriture ? "Enregistrez une demande dès son arrivée : son libellé suffit." : "Les demandes qui vous concernent s'afficheront ici."}</div>
            </div>
          )}
          <div className="mt-4 flex items-center justify-between gap-3 text-[13px] text-secondaire">
            <span>{liste.total} demande{liste.total > 1 ? "s" : ""}</span>
            {liste.total > PAGE && (
              <span className="flex items-center gap-3">
                Page {page} sur {pages}
                <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
                <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
              </span>
            )}
          </div>
        </>
      )}

      {creation && ref && (
        <DemandeForm demande={null} referentiel={ref} aujourdhui={aujourdhui} onClose={() => setCreation(false)}
          onSaved={(d, manques) => {
            setCreation(false); setManques(manques.length > 0 ? { id: d.id, noms: manques } : null); void charger(); ouvrir(d.id);
          }} />
      )}
      {edition && ref && <DemandeForm demande={edition} referentiel={ref} aujourdhui={aujourdhui} onClose={() => setEdition(null)} onSaved={() => { setEdition(null); void charger(); }} />}
      {ouverte && ref && <DemandeSheet key={ouverte} id={ouverte} referentiel={ref} aujourdhui={aujourdhui} manques={manques?.id === ouverte ? manques.noms : []} onClose={() => router.replace("/planning", { scroll: false })} />}
    </div>
  );
}

function Situation({ d }: { d: Demande }) {
  return (
    <span className="inline-flex flex-wrap gap-1">
      <Badge className="whitespace-nowrap" ton={TON_ETAT[d.etat]}>{d.etatLabel}</Badge>
      {d.alerte !== "aucune" && <Badge className="whitespace-nowrap" ton={d.alerte === "retard" ? "rouge" : "orange"}>{TEXTE_ALERTE[d.alerte]}</Badge>}
    </span>
  );
}

/** Origine « Demande de devis », avec son code. */
function Origine({ d }: { d: Demande }) {
  if (!d.demandeDevis) return null;
  return <span className="block text-[12px] text-violet-texte">Demande de devis <span className="whitespace-nowrap font-display font-semibold">{d.demandeDevis.code}</span></span>;
}

const TEINTE = { aucune: "", proche: "font-bold text-orange-texte", retard: "font-bold text-rouge-texte" };

type ActionsListe = { liste: ListeDemandes; onOuvrir: (id: string) => void; onModifier: (id: string) => void; onDate: () => Promise<void>;
  /** Refus d'une date, par demande : gardé ici, la ligne pouvant changer de groupe entre-temps. */
  erreurs: Record<string, string>; onErreur: (id: string, message: string) => void };

/** Titre d'un jour : le retard, aujourd'hui et demain se disent en toutes lettres. */
function titreJour({ date, ouvertes }: GroupeDemandes, aujourdhui: string) {
  if (!date) return "Sans date limite";
  const jour = ecrire(date, { weekday: "long", day: "numeric", month: "long", year: "numeric" });
  const jours = Math.round((Date.parse(aujourdhui) - Date.parse(date)) / 86_400_000);
  const quand = jours > 0 && ouvertes > 0 ? `En retard de ${jours} jour${jours > 1 ? "s" : ""}` : jours === 0 ? "Aujourd'hui" : date === plusJours(aujourdhui, 1) ? "Demain" : "";
  return quand ? `${quand} · ${jour}` : jour;
}

/** Les demandes de la page, jour par jour : celles sans date d'abord. */
const parJour = (l: ListeDemandes) => l.groupes.map((g) => ({ g, items: l.items.filter((d) => d.dateLimite === g.date) }));

function TitreGroupe({ g, montrees, aujourdhui }: { g: GroupeDemandes; montrees: number; aujourdhui: string }) {
  return (
    <span className="flex flex-wrap items-baseline gap-x-3 text-[13px]">
      <span className={cn("inline-block font-bold first-letter:uppercase", g.date && g.date < aujourdhui && g.ouvertes > 0 ? "text-rouge-texte" : g.date === aujourdhui ? "text-marine" : "text-texte")}>{titreJour(g, aujourdhui)}</span>
      <span className="font-normal text-secondaire">{g.nb} demande{g.nb > 1 ? "s" : ""}{montrees < g.nb && `, dont ${montrees} sur cette page`}</span>
    </span>
  );
}

/** Date limite changée sur la ligne : enregistrée à la sortie du champ, à Entrée ou au choix dans le calendrier. */
function DateLigne({ d, onDate, erreurs, onErreur, className }: { d: Demande; className?: string } & Pick<ActionsListe, "onDate" | "erreurs" | "onErreur">) {
  const [saisie, setSaisie] = useState<string | null>(null);
  const erreur = erreurs[d.id];
  // Version rendue par le dernier enregistrement : deux changements de suite n'attendent pas la relecture de la liste.
  const version = useRef(d.version);
  version.current = Math.max(version.current, d.version);
  useEffect(() => { setSaisie(null); }, [d.version]);

  async function enregistrer(date: string) {
    setSaisie(date); onErreur(d.id, "");
    try { version.current = (await api<DemandeDetail>(`/planning/${d.id}/date-limite`, { method: "PUT", body: JSON.stringify({ date: date || null, version: version.current }) })).version; }
    catch (e) { setSaisie(null); onErreur(d.id, e instanceof ApiError ? e.message : "Enregistrement impossible."); }
    await onDate();
  }
  return (
    <span className="block">
      <Input type="date" auLacher aria-label={`Date limite, ${d.libelle}`} data-cle={`date-${d.id}`} aria-invalid={!!erreur} value={saisie ?? d.dateLimite ?? ""} onChange={(e) => void enregistrer(e.target.value)}
        className={cn("h-9 w-[8.75rem] px-2 font-display text-[13px]", TEINTE[d.alerte], className)} />
      {erreur && <span role="alert" className="mt-1 block max-w-[220px] whitespace-normal font-sans text-[12px] font-normal text-rouge-texte">{erreur}</span>}
    </span>
  );
}

/** Téléphone : une carte par demande. */
function Cartes({ liste, onOuvrir, onModifier, ...date }: ActionsListe) {
  return (
    <div className="space-y-5 md:hidden">
      {parJour(liste).map(({ g, items }) => (
        <section key={g.date ?? "sans"}>
          <h2 className="mb-2"><TitreGroupe g={g} montrees={items.length} aujourdhui={liste.aujourdhui} /></h2>
          <ul className="space-y-2">
            {items.map((d) => (
              <li key={d.id} className={cn("rounded-xl border border-l-4 border-bordure bg-white", d.alerte === "retard" ? "border-l-rouge-vif" : d.alerte === "proche" ? "border-l-gaine" : "border-l-bordure")}>
                <button type="button" onClick={() => onOuvrir(d.id)} className="block w-full cursor-pointer px-4 pb-2 pt-3 text-left">
                  <Situation d={d} />
                  <span className="mt-1 block font-semibold break-words">{d.libelle}</span>
                  <Origine d={d} />
                  <span className="block text-[13px] text-secondaire">{[d.client, d.ville, d.entite, d.projet?.code].filter(Boolean).join(" · ")}</span>
                  {d.envoyeeLe && <span className="mt-1 block text-[13px] text-vert-texte">Envoyée le {formatDate(d.envoyeeLe)}</span>}
                  <span className="flex items-center gap-2 text-[13px] text-secondaire">
                    <span className="min-w-0 flex-1">{d.ingenieurs.map((i) => i.nom).join(", ") || "Aucun ingénieur"}</span>
                    {d.fichiers > 0 && <span className="flex shrink-0 items-center gap-1"><Paperclip size={13} aria-hidden />{d.fichiers}<span className="sr-only"> fichier(s)</span></span>}
                  </span>
                </button>
                {(d.affecter || d.modifier || d.demandeDevis?.visible) && (
                  <div className="flex items-end justify-between gap-3 px-4 pb-3">
                    {d.affecter ? <div><span aria-hidden className="mb-1 block text-[12px] font-semibold text-secondaire">Date limite</span><DateLigne d={d} {...date} className="h-11 w-44 text-[16px]" /></div> : <span />}
                    {d.modifier && <Button variant="outline" className="h-11" aria-label={`Modifier ${d.libelle}`} onClick={() => onModifier(d.id)}><Pencil size={15} />Modifier</Button>}
                    {d.demandeDevis?.visible && <Button asChild variant="outline" className="h-11"><Link href={`/demandes-devis/${d.demandeDevis.id}`} aria-label={`Ouvrir la demande de devis ${d.demandeDevis.code}`}><FileText size={15} />Demande de devis</Link></Button>}
                  </div>
                )}
              </li>
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}

/** Les colonnes du fichier Excel de planning, jour par jour. */
function Tableau({ liste, onOuvrir, onModifier, ...date }: ActionsListe) {
  if (liste.items.length === 0) return null;
  return (
    <div className="overflow-x-auto rounded-xl border border-bordure bg-white max-md:hidden">
      <table className="w-full text-left text-[13px]">
        <thead className="whitespace-nowrap border-b border-bordure bg-fond text-[12px] text-secondaire">
          <tr>
            {["Projet", "Situation", "Client", "Commercial", "Entrée", "Envoi", "Société", "Ingénieurs", "Remarque", "Fichiers"].map((c) => <th key={c} className="px-3 py-3 font-semibold">{c}</th>)}
            <th className="px-2 py-3"><span className="sr-only">Modifier</span></th>
          </tr>
        </thead>
        <tbody className="divide-y divide-bordure">
          {parJour(liste).map(({ g, items }) => (
            <Fragment key={g.date ?? "sans"}>
              <tr className="bg-fond"><th scope="rowgroup" colSpan={11} className="px-3 py-2 text-left"><TitreGroupe g={g} montrees={items.length} aujourdhui={liste.aujourdhui} /></th></tr>
              {items.map((d) => (
                <tr key={d.id} onClick={() => onOuvrir(d.id)} className="cursor-pointer align-top hover:bg-fond">
                  <td className="min-w-[180px] px-3 py-3">
                    <button type="button" onClick={(e) => { e.stopPropagation(); onOuvrir(d.id); }} className="cursor-pointer text-left font-semibold break-words hover:underline">{d.libelle}</button>
                    <Origine d={d} />
                    {(d.ville || d.projet) && <div className="text-[12px] text-secondaire">{[d.ville, d.projet?.code].filter(Boolean).join(" · ")}</div>}
                  </td>
                  <td className="px-3 py-3"><Situation d={d} /></td>
                  <td className="px-3 py-3">{d.client}</td>
                  <td className="px-3 py-3 text-secondaire">{d.commercial}</td>
                  <td className="whitespace-nowrap px-3 py-3 font-display text-secondaire">{formatDate(d.dateEntree)}</td>
                  <td className={cn("whitespace-nowrap px-3 font-display", d.affecter ? "py-1.5" : "py-3", TEINTE[d.alerte])} onClick={d.affecter ? (e) => e.stopPropagation() : undefined}>
                    {d.affecter ? <DateLigne d={d} {...date} /> : d.dateLimite ? formatDate(d.dateLimite) : <span className="text-attenue">Sans date</span>}
                    {d.envoyeeLe && <div className="text-[12px] font-normal text-vert-texte">envoyée le {formatDate(d.envoyeeLe)}</div>}
                  </td>
                  <td className="px-3 py-3">{d.entite && <BadgeEntite entite={d.entite} />}</td>
                  <td className="px-3 py-3">{d.ingenieurs.length > 0 ? d.ingenieurs.map((i) => <div key={i.id}>{i.nom}</div>) : <span className="text-attenue">Aucun</span>}</td>
                  <td className="max-w-[220px] px-3 py-3 text-secondaire"><span className="line-clamp-2" title={d.remarque ?? undefined}>{d.remarque}</span></td>
                  <td className="px-3 py-3 font-display">{d.fichiers > 0 && <span className="flex items-center gap-1"><Paperclip size={13} aria-hidden />{d.fichiers}</span>}</td>
                  <td className="px-2 py-1.5">
                    {d.modifier && <Button variant="ghost" size="icon" title="Modifier la demande" aria-label={`Modifier ${d.libelle}`} onClick={(e) => { e.stopPropagation(); onModifier(d.id); }}><Pencil size={15} /></Button>}
                    {d.demandeDevis?.visible && <Button asChild variant="ghost" size="icon"><Link href={`/demandes-devis/${d.demandeDevis.id}`} title="Ouvrir la demande de devis" aria-label={`Ouvrir la demande de devis ${d.demandeDevis.code}`} onClick={(e) => e.stopPropagation()}><FileText size={15} /></Link></Button>}
                  </td>
                </tr>
              ))}
            </Fragment>
          ))}
        </tbody>
      </table>
    </div>
  );
}
