"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { CalendarDays, ChevronDown, ChevronsDownUp, ChevronsUpDown, List, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { useListeStable } from "@/lib/liste-stable";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatSurface } from "@/lib/utils";
import { Agenda, BarrePeriode, bornes, type EvenementAgenda, type Periode } from "@/components/agenda";
import { OptionsDate, TitreGroupe } from "@/components/titre-jour";
import { Badge } from "@/components/ui/badge";
import { Bascule } from "@/components/ui/bascule";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { AttenteLignes } from "@/components/ui/attente";
import { NomDalle } from "@/components/dalle";
import { AncienneDate, BadgeDate, ChampDateEtude, ChoixIngenieur, enregistrerDateEtude, enregistrerIngenieurEtude, TON_ETAPE, type EtapeEtude, type EtudeProjet, type Personne, type SituationDate } from "@/components/ingenieur-projet";

type Dalle = { id: string; reference: string; emplacement: string; surface: number; etape: EtapeEtude; etapeLabel: string; /** Crans remplis, de 0 à 4. */ crans: number; detail: string | null; depassement: boolean; lien: string };
/** « À planifier » (sans date qui vaille), un jour de livraison, ou « Chez le client » (date suspendue). */
type CodeGroupe = "a_planifier" | "jour" | "client";
type Projet = { id: string; code: string; libelle: string; ville: string | null; client: string; bloque: boolean; groupe: CodeGroupe; nbDalles: number; terminees: number; depassements: number; etude: EtudeProjet; dalles: Dalle[] };
type Groupe = { code: CodeGroupe; date: string | null; /** Vrai nombre, même coupé. */ nb: number; montres: number };
type Commun = { aujourdhui: string; /** Faux : un ingénieur, qui ne voit que ses projets. */ voitTout: boolean; compteurs: { code: string; label: string; nb: number }[]; ingenieurs: (Personne & { actif: boolean })[] };
type Liste = Commun & { items: Projet[]; groupes: Groupe[]; total: number; /** Projets rangés à un jour : eux seuls se paginent. */ totalDates: number; page: number; pageSize: number; peutAffecter: boolean };
type Evenement = { id: string; code: string; libelle: string; bloque: boolean; ingenieur: string | null; date: string | null; situation: SituationDate; situationLabel: string; etapeLabel: string; lien: string };
type AgendaEtudes = Commun & { items: Evenement[]; sansDate: Evenement[]; /** Projets chez le client sans date : ils ne se voient que dans la liste. */ clientSansDate: number };

/** Une page laissée ouverte relit les retards : ils changent avec le jour, sans qu'aucun projet ne soit modifié. */
const RELECTURE = 5 * 60_000;
/** Projets montrés d'office dans « À planifier » et « Chez le client » (l'API en décide). */
const APERCU = 10;
const CRANS = ["Devis fait", "Devis accepté", "Pré-exécution", "Fichiers validés"];
/** Filtres sur l'affectation et la date ; les suivants sont les étapes. */
const FILTRES = ["", "a_affecter", "retard", "sans_date"];
/** Colonnes d'une ligne sur un grand écran ; en dessous, elle s'empile en carte. */
const COLONNES = "xl:grid xl:grid-cols-[minmax(0,1fr)_7rem_9.5rem_13.5rem_9.5rem] xl:items-start xl:gap-x-4";

/** Projets pliés ou dépliés, gardés sur l'appareil : « Tout plier » ou « Tout déplier », puis les choix faits un par un. */
const CLE_PLIS = "progix-etude-plis";
type Plis = { tout: boolean | null; choix: Record<string, boolean> };
const lirePlis = (): Plis => { try { const p = JSON.parse(localStorage.getItem(CLE_PLIS) ?? "") as Plis; return { tout: typeof p.tout === "boolean" ? p.tout : null, choix: p.choix ?? {} }; } catch { return { tout: null, choix: {} }; } };

/** Vue, période et groupes pliés : gardés sur l'appareil. */
const CLE_VUE = "progix-etude-vue", CLE_PERIODE = "progix-etude-periode", CLE_GROUPES = "progix-etude-groupes";
const lire = (cle: string) => { try { return localStorage.getItem(cle); } catch { return null; } };
const ecrire = (cle: string, v: string) => { try { localStorage.setItem(cle, v); } catch { /* stockage indisponible */ } };
const TITRES: Record<CodeGroupe, string> = { a_planifier: "À planifier", jour: "", client: "Chez le client, date suspendue" };

/**
 * Page Étude (2026-12-26) : les projets en étude, du devis à la validation des fichiers de leurs dalles, avec leur ingénieur et leur date.
 * Rangés comme les demandes du Planning : en liste, jour par jour, ou en agenda.
 */
export default function EtudesPage() {
  const { user } = useAuth();
  const router = useRouter();
  const [vue, setVue] = useState<"agenda" | "liste" | null>(null);
  const [periode, setPeriode] = useState<Periode>("mois");
  const [ancre, setAncre] = useState(() => new Date().toLocaleDateString("fr-CA"));
  const [filtre, setFiltre] = useState("");
  /** Filtre de la liste sur la date ; « En retard » et « Sans date » sont les mêmes choix que les compteurs du haut. */
  const [quand, setQuand] = useState("");
  const [entre, setEntre] = useState({ du: "", au: "" });
  /** Groupes sans jour montrés en entier, et groupes pliés. */
  const [entiers, setEntiers] = useState<string[]>([]);
  const [plies, setPlies] = useState<string[]>([]);
  const [ingenieur, setIngenieur] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [liste, montrer] = useListeStable<Liste>();
  const [agenda, setAgenda] = useState<AgendaEtudes | null>(null);
  const [erreur, setErreur] = useState("");
  /** Refus d'un enregistrement, par projet : gardé ici, la ligne pouvant changer de place entre-temps. */
  const [refus, setRefus] = useState<Record<string, string>>({});
  const [plis, setPlis] = useState<Plis>({ tout: null, choix: {} });
  useEffect(() => {
    setPlis(lirePlis()); setPlies((lire(CLE_GROUPES) ?? "").split(",").filter(Boolean));
    setVue(lire(CLE_VUE) === "agenda" ? "agenda" : "liste"); if (lire(CLE_PERIODE) === "semaine") setPeriode("semaine");
  }, []);
  const garder = (p: Plis) => { setPlis(p); ecrire(CLE_PLIS, JSON.stringify(p)); };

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
    const propres = vue === "agenda" ? { du, au } : {
      page: String(page), ...(quand === "periode" ? { livraisonDu: entre.du, livraisonAu: entre.au } : { quand }),
      toutAPlanifier: entiers.includes("a_planifier") ? "true" : "", toutClient: entiers.includes("client") ? "true" : "",
    };
    for (const [k, v] of Object.entries({ filtre, q, ingenieur, ...propres })) if (v) p.set(k, v);
    try {
      const r = await api<Liste | AgendaEtudes>(`/etudes?${p}`);
      if (n !== lecture.current) return;
      if (vue === "agenda") setAgenda(r as AgendaEtudes); else montrer(r as Liste);
      setErreur("");
    } catch (e) { if (n === lecture.current) setErreur(e instanceof ApiError ? e.message : "Chargement impossible."); }
  }, [vue, du, au, page, quand, entre, entiers, filtre, q, ingenieur, montrer]);
  useEffect(() => { void charger(); }, [charger]);
  useEffect(() => { const t = setInterval(() => void charger(), RELECTURE); return () => clearInterval(t); }, [charger]);
  useActualisation(["type:Affectation", "type:Projet", "type:Dalle", "type:EtapeDalle", "type:VersionPlan", "type:DevisEntete", "type:PreExecution", "type:AccordDepassement", "type:Fichier"], () => { void charger(); }, { forcer: true });

  const donnees = vue === "agenda" ? agenda : liste;
  const aujourdhui = donnees?.aujourdhui ?? new Date().toLocaleDateString("fr-CA");
  const compteurs = donnees?.compteurs ?? [];
  const choisir = (v: string) => { setFiltre(v); if (v === "retard" || v === "sans_date") setQuand(""); setPage(1); };
  const choisirQuand = (v: string) => { if (v === "retard" || v === "sans_date") choisir(v); else { setQuand(v); if (filtre === "retard" || filtre === "sans_date") setFiltre(""); setPage(1); } };
  const choisirVue = (v: "agenda" | "liste") => { ecrire(CLE_VUE, v); setVue(v); };
  const choisirPeriode = (v: Periode) => { ecrire(CLE_PERIODE, v); setPeriode(v); };
  const plierGroupe = (code: string) => { const l = plies.includes(code) ? plies.filter((c) => c !== code) : [...plies, code]; setPlies(l); ecrire(CLE_GROUPES, l.join(",")); };
  const pages = liste ? Math.max(1, Math.ceil(liste.totalDates / liste.pageSize)) : 1;
  const enEvenement = (e: Evenement): EvenementAgenda => ({
    cle: e.id, jour: e.date, titre: e.libelle, detail: e.ingenieur ?? "À affecter",
    suite: [e.bloque && "Bloqué", ["retard", "attente_client", "nouvelle_date"].includes(e.situation) && e.situationLabel, e.situation !== "attente_client" && e.etapeLabel].filter(Boolean).join(" · "),
    ton: e.situation === "retard" || e.situation === "proche" ? e.situation : e.situation === "attente_client" ? "suspendue" : "autre", onOuvrir: () => router.push(e.lien),
  });
  // D'office, un ingénieur voit ouverts ses projets en retard ou à livrer aujourd'hui.
  const ouvert = (p: Projet) => plis.choix[p.id] ?? plis.tout ?? (!liste?.voitTout && (p.etude.situation === "retard" || (p.etude.situation === "proche" && p.etude.date === liste?.aujourdhui)));
  const montres = liste?.items.filter((p) => p.nbDalles > 0 && !plies.includes(p.groupe)) ?? [];
  const nbOuverts = montres.filter(ouvert).length;
  const filtree = !!(filtre || q || ingenieur || quand);

  async function enregistrer(p: Projet, action: () => Promise<unknown>) {
    setRefus((r) => ({ ...r, [p.id]: "" }));
    try { await action(); } catch (e) { setRefus((r) => ({ ...r, [p.id]: e instanceof ApiError ? e.message : "Enregistrement impossible." })); }
    await charger();
  }

  const puce = (c: { code: string; label: string; nb: number }) => (
    <button key={c.code} type="button" aria-pressed={filtre === c.code} onClick={() => choisir(filtre === c.code ? "" : c.code)}
      className={cn("flex min-h-9 cursor-pointer items-center gap-2 rounded-full border px-3.5 text-[13px] font-semibold max-md:min-h-11",
        filtre === c.code ? "border-marine bg-marine text-white" : c.nb > 0 && c.code === "retard" ? "border-rouge-vif/40 bg-rouge-fond text-rouge-texte" : "border-bordure-forte bg-white hover:bg-fond")}>
      {c.label}<span className={cn("font-display text-[12px]", filtre === c.code ? "text-white/80" : "text-attenue")}>{c.nb}</span>
    </button>
  );

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <Bascule label="Affichage" valeur={vue} onChange={choisirVue}
          options={[{ code: "liste", label: "Liste", icone: <List size={15} aria-hidden /> }, { code: "agenda", label: "Agenda", icone: <CalendarDays size={15} aria-hidden /> }]} />
        <div className="bande flex flex-wrap gap-2" role="group" aria-label="Affectation et date">{compteurs.filter((c) => FILTRES.includes(c.code) && (donnees?.voitTout || c.code !== "a_affecter")).map(puce)}</div>
        <div className="bande flex w-full flex-wrap items-center gap-2 max-md:w-[calc(100%+2rem)]" role="group" aria-label="Étape">
          <span className="text-[12px] font-semibold text-secondaire">Étape</span>{compteurs.filter((c) => !FILTRES.includes(c.code)).map(puce)}
        </div>
      </div>

      <div className="mb-5 grid grid-cols-2 gap-3 md:flex md:flex-wrap md:items-center">
        <div className="relative col-span-2 md:w-72">
          <Search size={16} className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
          <Input type="search" className="h-11 pl-9 md:h-10" placeholder="Code, libellé, client ou ville" aria-label="Rechercher un projet" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        {vue === "liste" && (
          <Select className={cn("max-md:h-11 max-md:pl-2 max-md:pr-5 md:w-auto", !donnees?.voitTout && "max-md:col-span-2")} aria-label="Filtrer par date de livraison" value={filtre === "retard" || filtre === "sans_date" ? filtre : quand} onChange={(e) => choisirQuand(e.target.value)}>
            <option value="">Livraison : toutes</option>
            <OptionsDate />
          </Select>
        )}
        {donnees?.voitTout && (
          <Select className={cn("max-md:h-11 max-md:pl-2 max-md:pr-5 md:w-auto md:max-w-64", vue === "agenda" && "max-md:col-span-2")} value={ingenieur} onChange={(e) => { setIngenieur(e.target.value); setPage(1); }} aria-label="Filtrer par ingénieur d'étude">
            <option value="">Ingénieur : tous</option>
            {donnees.ingenieurs.map((i) => <option key={i.id} value={i.id}>{i.id === user?.id ? `${i.nom} (moi)` : i.nom}{i.actif ? "" : " (inactif)"}</option>)}
          </Select>
        )}
        {vue === "liste" && montres.length > 0 && (
          <Button variant="ghost" size="sm" className="ml-auto max-md:col-span-2 max-md:h-11" onClick={() => garder({ tout: nbOuverts === 0, choix: {} })}>
            {nbOuverts > 0 ? <><ChevronsDownUp size={15} />Tout plier</> : <><ChevronsUpDown size={15} />Tout déplier</>}
          </Button>
        )}
        {vue === "liste" && quand === "periode" && (
          <div className="col-span-2 grid grid-cols-2 gap-3 md:flex md:w-full" data-sans-saisie>
            <Field label="Livraison du" className="md:w-44"><Input type="date" value={entre.du} onChange={(e) => { setEntre({ ...entre, du: e.target.value }); setPage(1); }} /></Field>
            <Field label="au" className="md:w-44"><Input type="date" value={entre.au} onChange={(e) => { setEntre({ ...entre, au: e.target.value }); setPage(1); }} /></Field>
          </div>
        )}
      </div>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {vue === "agenda" && (
        <>
          <BarrePeriode ancre={ancre} periode={periode} aujourdhui={aujourdhui} onAncre={setAncre} onPeriode={choisirPeriode} />
          {agenda ? <Agenda ancre={ancre} periode={periode} items={agenda.items.map(enEvenement)} sansDate={agenda.sansDate.map(enEvenement)} aujourdhui={aujourdhui}
            textes={{ jourVide: "Aucune étude à livrer.", periodeVide: "Aucune étude à livrer sur cette période.", sansDate: "Projets à planifier, sans date", toutSansDate: (n) => `Voir les ${n} projets sans date` }} /> : !erreur && <AttenteLignes />}
          {agenda && agenda.clientSansDate > 0 && (
            <p className="mt-3 text-[13px] text-secondaire">{agenda.clientSansDate > 1 ? `${agenda.clientSansDate} projets sans date attendent` : "1 projet sans date attend"} le client : à voir dans la liste.</p>
          )}
        </>
      )}

      {vue !== "agenda" && !liste && !erreur && <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>}
      {vue === "liste" && liste && liste.items.length === 0 && (
        <div className="rounded-xl border border-bordure bg-white px-6 py-14 text-center">
          <div className="font-display font-bold">{filtree ? "Aucun projet ne correspond" : "Aucun projet en étude"}</div>
          <div className="text-secondaire">{filtree ? "Modifiez la recherche ou les filtres." : liste.voitTout ? "Un projet figure ici de sa création à la validation des fichiers de ses dalles." : "Les projets dont vous êtes l'ingénieur d'étude s'afficheront ici."}</div>
        </div>
      )}
      {vue === "liste" && liste && liste.items.length > 0 && (
        <div className="max-xl:space-y-5 xl:overflow-hidden xl:rounded-xl xl:border xl:border-bordure xl:bg-white">
          <div aria-hidden className={cn("hidden border-b border-bordure bg-fond py-3 pl-14 pr-5 text-[12px] font-semibold text-secondaire", COLONNES)}>
            <span>Projet</span><span>Dalles</span><span>Étape</span><span>Ingénieur d&apos;étude</span><span>Livraison</span>
          </div>
          {liste.groupes.map((g) => {
            const cle = g.date ?? g.code, sansJour = g.code !== "jour", plie = sansJour && plies.includes(g.code), entier = entiers.includes(g.code);
            const titre = <TitreGroupe g={{ date: g.date, nb: g.nb, ouvertes: g.nb }} montrees={plie ? g.nb : g.montres} aujourdhui={liste.aujourdhui} unite="projet" sansDate={TITRES[g.code]} coupe={sansJour ? "affichés" : undefined} />;
            return (
              <section key={cle} data-groupe={cle} className="xl:border-b xl:border-bordure xl:last:border-0">
                <h2 className={cn("max-xl:mb-2 xl:bg-fond xl:px-3", !sansJour && "xl:py-2")}>
                  {sansJour ? (
                    <button type="button" aria-expanded={!plie} onClick={() => plierGroupe(g.code)} className="flex min-h-9 w-full cursor-pointer items-center gap-2 text-left hover:text-marine max-md:min-h-11">
                      <ChevronDown size={16} aria-hidden className={cn("shrink-0 text-secondaire transition-transform", plie && "-rotate-90")} />{titre}
                    </button>
                  ) : titre}
                </h2>
                {!plie && (
                  <ul className="max-xl:space-y-2 xl:divide-y xl:divide-bordure xl:border-t xl:border-bordure">
                    {liste.items.filter((p) => p.groupe === g.code && (sansJour || p.etude.date === g.date)).map((p) => (
                      <LigneProjet key={p.id} p={p} ouvert={ouvert(p)} onBasculer={() => garder({ ...plis, choix: { ...plis.choix, [p.id]: !ouvert(p) } })} ingenieurs={liste.ingenieurs.filter((i) => i.actif)} peut={liste.peutAffecter} refus={refus[p.id]}
                        onIngenieur={(id) => enregistrer(p, () => enregistrerIngenieurEtude(p.etude, id))} onDate={(d) => enregistrer(p, () => enregistrerDateEtude(p.etude, d))} />
                    ))}
                  </ul>
                )}
                {!plie && sansJour && (g.montres < g.nb || (entier && g.nb > APERCU)) && (
                  <button type="button" onClick={() => setEntiers(entier ? entiers.filter((c) => c !== g.code) : [...entiers, g.code])}
                    className="flex min-h-11 w-full cursor-pointer items-center px-3 text-[13px] font-semibold text-marine hover:underline xl:border-t xl:border-bordure xl:pl-14">
                    {entier ? "Réduire" : g.nb - g.montres > 1 ? `Voir les ${g.nb - g.montres} autres` : "Voir l'autre"}
                  </button>
                )}
              </section>
            );
          })}
        </div>
      )}

      {vue === "liste" && liste && (
        <div className="mt-4 flex flex-wrap items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{liste.total} projet{liste.total > 1 ? "s" : ""}{liste.totalDates < liste.total && `, dont ${liste.totalDates} à un jour`}</span>
          {liste.totalDates > liste.pageSize && (
            <span className="flex items-center gap-3">
              Jours, page {liste.page} sur {pages}
              <Button variant="outline" size="sm" className="max-md:h-11" disabled={liste.page <= 1} onClick={() => setPage(liste.page - 1)}>Précédent</Button>
              <Button variant="outline" size="sm" className="max-md:h-11" disabled={liste.page >= pages} onClick={() => setPage(liste.page + 1)}>Suivant</Button>
            </span>
          )}
        </div>
      )}
    </div>
  );
}

/** Un projet : un clic l'ouvre, le chevron montre ses dalles, l'ingénieur et la date se changent sur place. */
function LigneProjet({ p, ouvert, onBasculer, ingenieurs, peut, refus, onIngenieur, onDate }: {
  p: Projet; ouvert: boolean; onBasculer: () => void; ingenieurs: Personne[]; peut: boolean; refus?: string; onIngenieur: (id: string | null) => void; onDate: (d: string | null) => Promise<void>;
}) {
  const router = useRouter();
  const e = p.etude;
  const fiche = `/projets/${p.id}`;
  const deplie = ouvert && p.nbDalles > 0;
  // Un clic dans un champ ne quitte pas la page ; une fenêtre ouverte depuis la ligne non plus.
  const surPlace = { onClick: (ev: React.MouseEvent) => ev.stopPropagation() };
  return (
    <li data-projet={p.code} className={cn("bg-white max-xl:overflow-hidden max-xl:rounded-xl max-xl:border max-xl:border-l-4 max-xl:border-bordure", e.situation === "retard" ? "max-xl:border-l-rouge-vif" : e.situation === "proche" ? "max-xl:border-l-gaine" : "max-xl:border-l-bordure")}>
      <div onClick={() => router.push(fiche)} className="flex cursor-pointer items-start gap-1 py-3 pl-2 pr-4 hover:bg-fond xl:pl-3 xl:pr-5">
        <button type="button" aria-expanded={deplie} aria-label={`${deplie ? "Plier" : "Déplier"} les dalles de ${p.libelle}`} disabled={p.nbDalles === 0} onClick={(ev) => { ev.stopPropagation(); onBasculer(); }}
          className="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-lg text-secondaire hover:bg-neutre-fond hover:text-marine disabled:invisible max-md:h-11 max-md:w-11">
          <ChevronDown size={18} aria-hidden className={cn("transition-transform", !deplie && "-rotate-90")} />
        </button>
        <div className={cn("min-w-0 flex-1 max-xl:space-y-2", COLONNES)}>
          <div className="min-w-0">
            <Link href={fiche} onClick={(ev) => ev.stopPropagation()} className="block break-words font-semibold hover:text-marine hover:underline max-md:min-h-6">{p.libelle}</Link>
            <div className="text-[12px] text-secondaire"><span className="whitespace-nowrap">{p.code}</span>{[p.client, p.ville].filter(Boolean).map((x) => ` · ${x}`)}</div>
            {(p.bloque || !e.ingenieur) && <span className="mt-1 flex flex-wrap gap-1">{p.bloque && <Badge ton="rouge">Bloqué</Badge>}{!e.ingenieur && <Badge ton="orange">À affecter</Badge>}</span>}
          </div>
          <div className="text-[13px] max-xl:inline-block max-xl:mr-3">
            {p.nbDalles === 0 ? <span className="text-secondaire">Aucune dalle</span> : <>{p.nbDalles} dalle{p.nbDalles > 1 ? "s" : ""}<span className="text-secondaire xl:block">{p.terminees > 0 && <span className="xl:hidden">, </span>}{p.terminees > 0 && `${p.terminees} terminée${p.terminees > 1 ? "s" : ""}`}</span></>}
          </div>
          <div className="flex flex-wrap gap-1 max-xl:inline-flex">
            <Badge ton={TON_ETAPE[e.etape]} className="whitespace-nowrap">{e.etapeLabel}</Badge>
            {p.depassements > 0 && <Badge ton="rouge">Dépassement à valider</Badge>}
          </div>
          <div className="contents max-xl:grid max-xl:gap-3 sm:max-xl:grid-cols-2">
            <div {...(peut ? surPlace : {})} className="min-w-0 cursor-auto text-[13px]">
              <span aria-hidden className="mb-1 block text-[12px] font-semibold text-secondaire xl:hidden">Ingénieur d&apos;étude</span>
              <ChoixIngenieur libelle={`Ingénieur d'étude, ${p.libelle}`} cle={`ing-${p.id}`} actuel={e.ingenieur} candidats={ingenieurs} peut={peut} onChoisir={onIngenieur} />
            </div>
            <div {...(peut ? surPlace : {})} className="min-w-0 cursor-auto text-[13px]">
              <span aria-hidden className="mb-1 block text-[12px] font-semibold text-secondaire xl:hidden">Livraison de l&apos;étude</span>
              <ChampDateEtude etude={e} libelle={`Date de livraison de l'étude, ${p.libelle}`} cle={`date-${p.id}`} peut={peut} onDate={onDate} erreur={!!refus} />
              <span className="mt-1 flex flex-wrap items-center gap-1 empty:hidden"><BadgeDate etude={e} /></span>
              <AncienneDate etude={e} />
            </div>
          </div>
          {refus && <p role="alert" className="text-[13px] text-rouge-texte xl:col-span-full xl:mt-2">{refus}</p>}
        </div>
      </div>
      {deplie && (
        <ul className="border-t border-bordure bg-fond/60">
          {p.dalles.map((d) => (
            <li key={d.id} className="border-b border-bordure last:border-0">
              <Link href={d.lien} className="flex min-h-11 flex-wrap items-center gap-x-5 gap-y-1.5 py-2.5 pl-14 pr-4 hover:bg-fond max-md:pl-4 xl:pr-5">
                <NomDalle className="w-64 max-md:w-full" reference={d.reference} emplacement={d.emplacement} suite={d.surface > 0 ? formatSurface(d.surface) : "Surface à renseigner"} />
                <Avancement crans={d.crans} />
                <span className="flex flex-wrap items-center gap-1.5">
                  <Badge ton={TON_ETAPE[d.etape]}>{d.etapeLabel}</Badge>
                  {d.depassement && <Badge ton="rouge">Dépassement à valider</Badge>}
                  {d.detail && <span className="text-[13px] text-secondaire">{d.detail}</span>}
                </span>
              </Link>
            </li>
          ))}
        </ul>
      )}
    </li>
  );
}

/** Quatre crans ; l'état écrit à côté dit la même chose en toutes lettres. */
function Avancement({ crans }: { crans: number }) {
  return (
    <span role="img" aria-label={`Avancement : ${crans} sur ${CRANS.length}`} title={CRANS.map((c, i) => `${c} : ${i < crans ? "oui" : "non"}`).join("\n")} className="flex shrink-0 items-center gap-1">
      {CRANS.map((c, i) => <span key={c} className={cn("h-2 w-8 rounded-sm", i < crans ? "bg-vert-texte" : "bg-bordure-forte/60")} />)}
    </span>
  );
}
