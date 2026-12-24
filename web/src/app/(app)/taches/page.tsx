"use client";

import { Suspense, useCallback, useEffect, useRef, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { CalendarDays, List, Plus, Search, Sun } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutLire, useAuth } from "@/lib/auth";
import { useActualisation } from "@/lib/temps-reel";
import { cn } from "@/lib/utils";
import { Agenda, BarrePeriode, bornes, type EvenementAgenda, type Periode } from "@/components/agenda";
import { AttenteLignes } from "@/components/ui/attente";
import { Bascule } from "@/components/ui/bascule";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import type { AgendaDemandes } from "../planning/types";
import { Aujourdhui } from "./aujourdhui";
import { Cartes, Tableau } from "./lignes";
import { TacheForm } from "./tache-form";
import { TacheSheet } from "./tache-sheet";
import { enEvenement, type JourTaches, type ListeTaches, type ReferentielTaches, type Tache } from "./types";

type Vue = "aujourdhui" | "liste" | "calendrier";
const VUES: Vue[] = ["aujourdhui", "liste", "calendrier"];
const PAGE = 50;
/** Affichage et période choisis : gardés sur l'appareil. Aucune tâche n'y est gardée. */
const CLE_VUE = "progix-taches-vue", CLE_PERIODE = "progix-taches-periode";
/** Une page laissée ouverte se relit : les retards viennent avec l'heure, sans qu'aucune tâche ne soit modifiée. */
const RELECTURE = 60_000;
/** Temps laissé pour revenir sur une tâche cochée ; le serveur en laisse un peu plus. */
const RETOUR = 8_000;

const lire = (cle: string) => { try { return localStorage.getItem(cle); } catch { return null; } };
const garder = (cle: string, v: string) => { try { localStorage.setItem(cle, v); } catch { /* stockage indisponible */ } };
const FILTRES = { portee: "", etat: "", projet: "", echeance: "", priorite: "", du: "", au: "" };

/** L'adresse porte l'affichage (?vue=...) et la tâche ouverte (?tache=...) : la cloche s'en sert. */
export default function TachesPage() {
  return <Suspense fallback={null}><Taches /></Suspense>;
}

function Taches() {
  const { user } = useAuth();
  const router = useRouter();
  const params = useSearchParams();
  const ouverte = params.get("tache");
  const demandee = VUES.find((v) => v === params.get("vue"));
  const [gardee, setGardee] = useState<Vue | null>(null);
  const vue = demandee ?? gardee;
  const [periode, setPeriode] = useState<Periode>("mois");
  const [ancre, setAncre] = useState(() => new Date().toLocaleDateString("fr-CA"));
  const [ref, setRef] = useState<ReferentielTaches | null>(null);
  const [f, setF] = useState(FILTRES);
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [jour, setJour] = useState<JourTaches | null>(null);
  const [liste, setListe] = useState<ListeTaches | null>(null);
  const [calendrier, setCalendrier] = useState<ListeTaches | null>(null);
  const [demandes, setDemandes] = useState<EvenementAgenda[]>([]);
  const [planningManque, setPlanningManque] = useState(false);
  const [erreur, setErreur] = useState("");
  /** Création ouverte, avec l'échéance proposée. */
  const [creation, setCreation] = useState<{ jour?: string } | null>(null);
  const [cochee, setCochee] = useState<{ id: string; titre: string } | null>(null);

  useEffect(() => { setGardee(VUES.find((v) => v === lire(CLE_VUE)) ?? "aujourdhui"); if (lire(CLE_PERIODE) === "semaine") setPeriode("semaine"); }, []);
  const chargerRef = useCallback(() => api<ReferentielTaches>("/taches/referentiel").then(setRef).catch(() => undefined), []);
  useEffect(() => { void chargerRef(); }, [chargerRef]);
  useEffect(() => {
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  const { du, au } = bornes(ancre, periode);
  // Les demandes du Planning n'ont ni projet choisi, ni priorité, ni créateur de tâche : elles s'effacent quand un tel filtre est posé.
  const avecPlanning = vue === "calendrier" && peutLire(user, "planning") && ["", "miennes"].includes(f.portee) && !f.etat && !f.projet && !f.priorite && !q;
  const moi = user?.id;
  const lecture = useRef(0);
  const charger = useCallback(async () => {
    if (!vue) return;
    // Seule la dernière lecture demandée s'affiche, quel que soit l'ordre des réponses.
    const n = ++lecture.current;
    try {
      if (vue === "aujourdhui") {
        const r = await api<JourTaches>("/taches/aujourdhui");
        if (n === lecture.current) { setJour(r); setErreur(""); }
        return;
      }
      const p = new URLSearchParams();
      const { portee, etat, projet, priorite, echeance } = f;
      const dates = vue === "calendrier" ? { du, au, calendrier: "true" }
        : { ...(echeance === "periode" ? { du: f.du, au: f.au } : { echeance }), page: String(page), pageSize: String(PAGE) };
      for (const [k, v] of Object.entries({ portee, etat, projet, priorite, q, ...dates })) if (v) p.set(k, v);
      const [r, planning] = await Promise.all([
        api<ListeTaches>(`/taches?${p}`),
        avecPlanning ? api<AgendaDemandes>(`/planning?etat=ouvertes&ingenieur=${moi}&du=${du}&au=${au}`).catch(() => null) : undefined,
      ]);
      if (n !== lecture.current) return;
      if (vue === "liste") setListe(r);
      else {
        setCalendrier(r);
        setPlanningManque(planning === null);
        setDemandes((planning?.items ?? []).map((d) => ({ cle: `planning-${d.id}`, jour: d.dateLimite, titre: d.libelle, detail: `Planning · ${d.alerte === "retard" ? "En retard" : d.etatLabel}`, ton: "planning", onOuvrir: () => router.push(`/planning?demande=${d.id}`) })));
      }
      setErreur("");
    } catch (e) { if (n === lecture.current) setErreur(e instanceof ApiError ? e.message : "Chargement impossible."); }
  }, [vue, f, q, page, du, au, avecPlanning, moi, router]);
  useEffect(() => { void charger(); }, [charger]);
  useEffect(() => { const t = setInterval(() => void charger(), RELECTURE); return () => clearInterval(t); }, [charger]);
  useActualisation(["type:Tache", "type:DemandePlanning"], () => { void charger(); void chargerRef(); }, { delai: 400, forcer: true });
  useEffect(() => {
    if (!cochee) return;
    const t = setTimeout(() => setCochee(null), RETOUR);
    return () => clearTimeout(t);
  }, [cochee]);

  const aujourdhui = jour?.jour ?? liste?.aujourdhui ?? calendrier?.aujourdhui ?? new Date().toLocaleDateString("fr-CA");
  const adresse = (id?: string) => { const p = new URLSearchParams(); if (demandee) p.set("vue", demandee); if (id) p.set("tache", id); return p.size ? `/taches?${p}` : "/taches"; };
  const ouvrir = (id: string) => router.push(adresse(id), { scroll: false });
  const fermeture = adresse();
  const fermer = useCallback(() => router.replace(fermeture, { scroll: false }), [router, fermeture]);
  const choisirVue = (v: Vue) => { garder(CLE_VUE, v); setGardee(v); router.replace(`/taches?vue=${v}`, { scroll: false }); };
  const filtre = (k: keyof typeof FILTRES) => (e: { target: { value: string } }) => { setF((x) => ({ ...x, [k]: e.target.value })); setPage(1); };

  async function realiser(t: Tache) {
    setErreur("");
    try { await api(`/taches/${t.id}/etat`, { method: "POST", body: JSON.stringify({ etat: "realisee" }) }); setCochee({ id: t.id, titre: t.titre }); }
    catch (e) { setErreur(e instanceof ApiError && e.status !== 404 ? e.message : "Cette tâche ne vous est plus ouverte."); }
    void charger();
  }
  async function revenir() {
    if (!cochee) return;
    setCochee(null);
    try { await api(`/taches/${cochee.id}/annuler-realisation`, { method: "POST", body: "{}" }); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Action impossible."); }
    void charger();
  }

  const compteurs = (vue === "calendrier" ? calendrier : liste)?.compteurs;
  const puce = (cle: string, label: string, nb: number, ton: string) => (
    <button key={cle} type="button" aria-pressed={f.echeance === cle} onClick={() => { setF((x) => ({ ...x, echeance: x.echeance === cle ? "" : cle, etat: "" })); setPage(1); }}
      className={cn("flex min-h-9 cursor-pointer items-center gap-2 rounded-full border px-3.5 text-[13px] font-semibold", nb > 0 || f.echeance === cle ? ton : "border-bordure-forte bg-white text-secondaire", f.echeance === cle && "ring-2 ring-inset ring-marine")}>
      {label}<span className="font-display">{nb}</span>
    </button>
  );
  const pages = liste ? Math.max(1, Math.ceil(liste.total / PAGE)) : 1;
  const filtree = !!q || Object.values(f).some(Boolean);

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <Bascule label="Affichage" valeur={vue} onChange={choisirVue} options={[
          { code: "aujourdhui", label: "Aujourd'hui", icone: <Sun size={15} aria-hidden className="max-[359px]:hidden" /> },
          { code: "liste", label: "Liste", icone: <List size={15} aria-hidden className="max-[359px]:hidden" /> },
          { code: "calendrier", label: "Calendrier", icone: <CalendarDays size={15} aria-hidden className="max-[359px]:hidden" /> },
        ]} />
        {vue === "liste" && (
          <div className="flex flex-wrap gap-2">
            {puce("retard", "En retard", compteurs?.retard ?? 0, "border-rouge-vif/40 bg-rouge-fond text-rouge-texte")}
            {puce("aujourdhui", "Aujourd'hui", compteurs?.aujourdhui ?? 0, "border-gaine/60 bg-orange-fond text-orange-texte")}
          </div>
        )}
        <Button className="ml-auto max-md:fixed max-md:bottom-[calc(72px+max(env(safe-area-inset-bottom),8px))] max-md:right-4 max-md:z-20 max-md:h-12 max-md:rounded-full max-md:px-5 max-md:shadow-lg" disabled={!ref} onClick={() => setCreation({})}><Plus size={16} />Nouvelle tâche</Button>
      </div>

      {(vue === "liste" || vue === "calendrier") && (
        <div className="mb-5 grid grid-cols-2 gap-3 md:flex md:flex-wrap md:items-center">
          <div className="relative col-span-2 md:w-64">
            <Search size={16} className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
            <Input type="search" className="h-11 pl-9 md:h-10" placeholder="Rechercher une tâche" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
          </div>
          <Select className="max-md:pl-2 max-md:pr-5 md:w-auto" aria-label="Filtrer par portée" value={f.portee} onChange={filtre("portee")}>
            <option value="">Portée : toutes</option>
            <option value="miennes">Mes tâches</option>
            <option value="confiees">Confiées à d&apos;autres</option>
            <option value="participe">Où je participe</option>
          </Select>
          <Select className="max-md:pl-2 max-md:pr-5 md:w-auto" aria-label="Filtrer par état" value={f.etat} onChange={filtre("etat")}>
            <option value="">État : à faire</option>
            <option value="toutes">Tous les états</option>
            {ref?.etats.map((e) => <option key={e.code} value={e.code}>{e.label}</option>)}
          </Select>
          {vue === "liste" && (
            <Select className="max-md:pl-2 max-md:pr-5 md:w-auto" aria-label="Filtrer par échéance" value={f.echeance} onChange={filtre("echeance")}>
              <option value="">Date : toutes</option>
              <option value="retard">En retard</option>
              <option value="aujourdhui">Aujourd&apos;hui</option>
              <option value="semaine">7 jours</option>
              <option value="sans_date">Sans date</option>
              <option value="periode">Période</option>
            </Select>
          )}
          <Select className="max-md:pl-2 max-md:pr-5 md:w-auto" aria-label="Filtrer par priorité" value={f.priorite} onChange={filtre("priorite")}>
            <option value="">Priorité : toutes</option>
            {ref?.priorites.map((p) => <option key={p.code} value={p.code}>{p.label}</option>)}
          </Select>
          {(ref?.projets.length ?? 0) > 0 && (
            <Select className={cn("max-md:pl-2 max-md:pr-5 md:w-auto md:max-w-64", vue === "liste" && "max-md:col-span-2")} aria-label="Filtrer par projet" value={f.projet} onChange={filtre("projet")}>
              <option value="">Projet : tous</option>
              {ref?.projets.map((p) => <option key={p.id} value={p.id}>{p.code} {p.libelle}</option>)}
            </Select>
          )}
          {vue === "liste" && f.echeance === "periode" && (
            <div data-sans-saisie className="col-span-2 grid grid-cols-2 gap-3 md:flex md:w-full">
              <Field label="Du" className="md:w-44"><Input type="date" value={f.du} onChange={filtre("du")} /></Field>
              <Field label="Au" className="md:w-44"><Input type="date" value={f.au} onChange={filtre("au")} /></Field>
            </div>
          )}
        </div>
      )}

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {vue === "aujourdhui" && (jour ? <Aujourdhui donnees={jour} onOuvrir={ouvrir} onRealiser={realiser} onCree={() => void charger()} /> : !erreur && <AttenteLignes />)}

      {vue === "liste" && (liste ? (
        <>
          <Cartes className="md:hidden" items={liste.items} aujourdhui={aujourdhui} onOuvrir={ouvrir} onRealiser={realiser} />
          <Tableau items={liste.items} aujourdhui={aujourdhui} onOuvrir={ouvrir} onRealiser={realiser} />
          {liste.items.length === 0 && (
            <div className="rounded-xl border border-bordure bg-white px-6 py-14 text-center">
              <div className="font-display font-bold">{filtree ? "Aucune tâche ne correspond" : "Aucune tâche à faire"}</div>
              <div className="text-secondaire">{filtree ? "Modifiez la recherche ou les filtres." : "Notez ce que vous avez à faire, ou confiez-le à quelqu'un."}</div>
            </div>
          )}
          <div className="mt-4 flex items-center justify-between gap-3 text-[13px] text-secondaire">
            <span>{liste.total} tâche{liste.total > 1 ? "s" : ""}</span>
            {liste.total > PAGE && (
              <span className="flex items-center gap-3">
                Page {page} sur {pages}
                <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
                <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
              </span>
            )}
          </div>
        </>
      ) : !erreur && <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>)}

      {vue === "calendrier" && (
        <>
          <BarrePeriode ancre={ancre} periode={periode} aujourdhui={aujourdhui} onAncre={setAncre} onPeriode={(p) => { garder(CLE_PERIODE, p); setPeriode(p); }} />
          {planningManque && <p role="status" className="mb-3 text-[13px] text-orange-texte">Vos demandes du Planning n&apos;ont pas pu être chargées.</p>}
          {calendrier ? <Agenda ancre={ancre} periode={periode} aujourdhui={aujourdhui} items={[...calendrier.items.map((t) => enEvenement(t, ouvrir)), ...demandes]} onJour={(j) => setCreation({ jour: j })}
            textes={{ jourVide: "Rien de prévu.", periodeVide: "Aucune tâche sur cette période.", nouveau: "Nouvelle tâche" }} /> : !erreur && <AttenteLignes />}
        </>
      )}

      {cochee && (
        <div role="status" className="fixed inset-x-4 bottom-[calc(132px+max(env(safe-area-inset-bottom),8px))] z-30 mx-auto flex max-w-md items-center gap-3 rounded-xl bg-texte px-4 py-2.5 text-[13px] text-white shadow-lg md:bottom-6">
          <span className="min-w-0 flex-1 truncate">Réalisée : {cochee.titre}</span>
          <button type="button" onClick={revenir} className="min-h-9 shrink-0 cursor-pointer rounded-lg bg-white px-3 font-semibold text-texte hover:bg-white/90">Annuler</button>
        </div>
      )}
      {creation && ref && <TacheForm tache={null} jour={creation.jour} referentiel={ref} aujourdhui={aujourdhui} onClose={() => setCreation(null)} onSaved={() => { setCreation(null); void charger(); void chargerRef(); }} />}
      {ouverte && ref && <TacheSheet key={ouverte} id={ouverte} referentiel={ref} aujourdhui={aujourdhui} onClose={fermer} />}
    </div>
  );
}
