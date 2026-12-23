"use client";

import { Suspense, useCallback, useEffect, useRef, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { CalendarDays, ChevronLeft, ChevronRight, List, Paperclip, Plus, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDate } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { BadgeEntite } from "@/components/badge-entite";
import { Agenda, bornes, decaler, titrePeriode, type Periode } from "./agenda";
import { DemandeForm } from "./demande-form";
import { DemandeSheet } from "./demande-sheet";
import { TEXTE_ALERTE, TON_ETAT, type AgendaDemandes, type Demande, type ListeDemandes, type ReferentielPlanning } from "./types";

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
  const [ingenieur, setIngenieur] = useState("");
  const [entite, setEntite] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [liste, setListe] = useState<ListeDemandes | null>(null);
  const [agenda, setAgenda] = useState<AgendaDemandes | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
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
  const charger = useCallback(async () => {
    if (!vue) return;
    // Seule la dernière lecture demandée s'affiche, quel que soit l'ordre des réponses.
    const n = ++lecture.current;
    const p = new URLSearchParams();
    for (const [k, v] of Object.entries({ etat, alerte, ingenieur, entite, q, ...(vue === "agenda" ? { du, au } : { page: String(page), pageSize: String(PAGE) }) })) if (v) p.set(k, v);
    try {
      const r = await api<ListeDemandes | AgendaDemandes>(`/planning?${p}`);
      if (n !== lecture.current) return;
      if (vue === "agenda") setAgenda(r as AgendaDemandes); else setListe(r as ListeDemandes);
      setErreur("");
    } catch (e) { if (n === lecture.current) setErreur(e instanceof ApiError ? e.message : "Chargement impossible."); }
  }, [vue, etat, alerte, ingenieur, entite, q, page, du, au]);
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
  const filtree = !!(q || ingenieur || entite || alerte || etat !== "ouvertes");

  // Compteurs : un clic ne garde que ces demandes, un second clic les rend toutes.
  const puces = [
    { cle: "retard", label: "En retard", nb: compteurs?.retard ?? 0, actif: alerte === "retard", ton: "border-rouge-vif/40 bg-rouge-fond text-rouge-texte", choix: () => { filtre(alerte === "retard" ? "" : "retard", setAlerte); setEtat("ouvertes"); } },
    { cle: "proche", label: "Dans les 24 h", nb: compteurs?.proche ?? 0, actif: alerte === "proche", ton: "border-gaine/60 bg-orange-fond text-orange-texte", choix: () => { filtre(alerte === "proche" ? "" : "proche", setAlerte); setEtat("ouvertes"); } },
    { cle: "a_affecter", label: "À affecter", nb: compteurs?.aAffecter ?? 0, actif: etat === "a_affecter", ton: "border-violet-texte/30 bg-violet-fond text-violet-texte", choix: () => { filtre(etat === "a_affecter" ? "ouvertes" : "a_affecter", setEtat); setAlerte(""); } },
  ];
  const bascule = <T extends string>(valeur: T, courant: T | null, label: string, choisir: (v: T) => void, icone?: React.ReactNode) => (
    <button key={valeur} type="button" aria-pressed={courant === valeur} onClick={() => choisir(valeur)}
      className={cn("flex min-h-9 cursor-pointer items-center gap-1.5 rounded-md px-3 text-[13px] font-semibold", courant === valeur ? "bg-marine text-white" : "text-secondaire hover:text-texte")}>
      {icone}{label}
    </button>
  );

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="inline-flex rounded-lg border border-bordure-forte bg-white p-0.5" role="group" aria-label="Affichage">
          {bascule("liste", vue, "Liste", choisirVue, <List size={15} aria-hidden />)}
          {bascule("agenda", vue, "Agenda", choisirVue, <CalendarDays size={15} aria-hidden />)}
        </div>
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
        <Select className="max-md:col-span-2 md:w-auto md:max-w-64" aria-label="Filtrer par ingénieur" value={ingenieur} onChange={(e) => filtre(e.target.value, setIngenieur)}>
          <option value="">Ingénieur : tous</option>
          {ref?.ingenieurs.map((i) => <option key={i.id} value={i.id}>{i.nom}{i.actif ? "" : " (inactif)"}</option>)}
        </Select>
      </div>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {vue === "agenda" && (
        <>
          <div className="mb-3 flex flex-wrap items-center gap-2">
            <Button variant="outline" size="icon" aria-label={periode === "mois" ? "Mois précédent" : "Semaine précédente"} onClick={() => setAncre(decaler(ancre, periode, -1))}><ChevronLeft size={17} /></Button>
            <Button variant="outline" size="icon" aria-label={periode === "mois" ? "Mois suivant" : "Semaine suivante"} onClick={() => setAncre(decaler(ancre, periode, 1))}><ChevronRight size={17} /></Button>
            <Button variant="outline" className="h-9" onClick={() => setAncre(aujourdhui)}>Aujourd&apos;hui</Button>
            <h2 aria-live="polite" className="text-[16px] font-bold first-letter:uppercase max-md:order-last max-md:w-full md:ml-2">{titrePeriode(ancre, periode)}</h2>
            <div className="ml-auto inline-flex rounded-lg border border-bordure-forte bg-white p-0.5" role="group" aria-label="Période">
              {bascule("mois", periode, "Mois", choisirPeriode)}
              {bascule("semaine", periode, "Semaine", choisirPeriode)}
            </div>
          </div>
          {agenda ? <Agenda ancre={ancre} periode={periode} items={agenda.items} sansDate={agenda.sansDate} aujourdhui={aujourdhui} onOuvrir={ouvrir} /> : !erreur && <AttenteLignes />}
        </>
      )}

      {vue === "liste" && !liste && !erreur && <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>}
      {vue === "liste" && liste && (
        <>
          <Cartes items={liste.items} onOuvrir={ouvrir} />
          <Tableau items={liste.items} onOuvrir={ouvrir} />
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

/** Téléphone : une carte par demande. */
function Cartes({ items, onOuvrir }: { items: Demande[]; onOuvrir: (id: string) => void }) {
  return (
    <ul className="space-y-2 md:hidden">
      {items.map((d) => (
        <li key={d.id}>
          <button type="button" onClick={() => onOuvrir(d.id)}
            className={cn("block w-full cursor-pointer rounded-xl border border-l-4 border-bordure bg-white px-4 py-3 text-left", d.alerte === "retard" ? "border-l-rouge-vif" : d.alerte === "proche" ? "border-l-gaine" : "border-l-bordure")}>
            <Situation d={d} />
            <span className="mt-1 block font-semibold break-words">{d.libelle}</span>
            <Origine d={d} />
            <span className="block text-[13px] text-secondaire">{[d.client, d.ville, d.entite, d.projet?.code].filter(Boolean).join(" · ")}</span>
            <span className={cn("mt-1 block text-[13px]", TEINTE[d.alerte])}>{d.envoyeeLe ? `Envoyée le ${formatDate(d.envoyeeLe)}` : d.dateLimite ? `À envoyer le ${formatDate(d.dateLimite)}` : "Sans date limite"}</span>
            <span className="flex items-center gap-2 text-[13px] text-secondaire">
              <span className="min-w-0 flex-1">{d.ingenieurs.map((i) => i.nom).join(", ") || "Aucun ingénieur"}</span>
              {d.fichiers > 0 && <span className="flex shrink-0 items-center gap-1"><Paperclip size={13} aria-hidden />{d.fichiers}<span className="sr-only"> fichier(s)</span></span>}
            </span>
          </button>
        </li>
      ))}
    </ul>
  );
}

/** Les colonnes du fichier Excel de planning. */
function Tableau({ items, onOuvrir }: { items: Demande[]; onOuvrir: (id: string) => void }) {
  if (items.length === 0) return null;
  return (
    <div className="overflow-x-auto rounded-xl border border-bordure bg-white max-md:hidden">
      <table className="w-full text-left text-[13px]">
        <thead className="whitespace-nowrap border-b border-bordure bg-fond text-[12px] text-secondaire">
          <tr>{["Projet", "Situation", "Client", "Commercial", "Entrée", "Envoi", "Société", "Ingénieurs", "Remarque", "Fichiers"].map((c) => <th key={c} className="px-3 py-3 font-semibold">{c}</th>)}</tr>
        </thead>
        <tbody className="divide-y divide-bordure">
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
              <td className={cn("whitespace-nowrap px-3 py-3 font-display", TEINTE[d.alerte])}>
                {d.dateLimite ? formatDate(d.dateLimite) : <span className="text-attenue">Sans date</span>}
                {d.envoyeeLe && <div className="text-[12px] font-normal text-vert-texte">envoyée le {formatDate(d.envoyeeLe)}</div>}
              </td>
              <td className="px-3 py-3">{d.entite && <BadgeEntite entite={d.entite} />}</td>
              <td className="px-3 py-3">{d.ingenieurs.length > 0 ? d.ingenieurs.map((i) => <div key={i.id}>{i.nom}</div>) : <span className="text-attenue">Aucun</span>}</td>
              <td className="max-w-[220px] px-3 py-3 text-secondaire"><span className="line-clamp-2" title={d.remarque ?? undefined}>{d.remarque}</span></td>
              <td className="px-3 py-3 font-display">{d.fichiers > 0 && <span className="flex items-center gap-1"><Paperclip size={13} aria-hidden />{d.fichiers}</span>}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
