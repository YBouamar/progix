"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { ChevronDown, ChevronsDownUp, ChevronsUpDown, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { useListeStable } from "@/lib/liste-stable";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { AttenteLignes } from "@/components/ui/attente";
import { NomDalle } from "@/components/dalle";
import { AncienneDate, BadgeDate, ChampDateEtude, ChoixIngenieur, enregistrerDateEtude, enregistrerIngenieurEtude, TON_ETAPE, type EtapeEtude, type EtudeProjet, type Personne } from "@/components/ingenieur-projet";

type Dalle = { id: string; reference: string; emplacement: string; surface: number; etape: EtapeEtude; etapeLabel: string; /** Crans remplis, de 0 à 4. */ crans: number; detail: string | null; depassement: boolean; lien: string };
type Projet = { id: string; code: string; libelle: string; ville: string | null; client: string; bloque: boolean; nbDalles: number; terminees: number; depassements: number; etude: EtudeProjet; dalles: Dalle[] };
type Liste = {
  items: Projet[]; total: number; page: number; pageSize: number; aujourdhui: string; /** Faux : un ingénieur, qui ne voit que ses projets. */ voitTout: boolean; peutAffecter: boolean;
  compteurs: { code: string; label: string; nb: number }[]; ingenieurs: (Personne & { actif: boolean })[];
};

/** Une page laissée ouverte relit les retards : ils changent avec le jour, sans qu'aucun projet ne soit modifié. */
const RELECTURE = 5 * 60_000;
const CRANS = ["Devis fait", "Devis accepté", "Pré-exécution", "Fichiers validés"];
/** Filtres sur l'affectation et la date ; les suivants sont les étapes. */
const FILTRES = ["", "a_affecter", "retard", "sans_date"];
/** Colonnes d'une ligne sur un grand écran ; en dessous, elle s'empile en carte. */
const COLONNES = "xl:grid xl:grid-cols-[minmax(0,1fr)_7rem_9.5rem_13.5rem_9.5rem] xl:items-start xl:gap-x-4";

/** Projets pliés ou dépliés, gardés sur l'appareil : « Tout plier » ou « Tout déplier », puis les choix faits un par un. */
const CLE_PLIS = "progix-etude-plis";
type Plis = { tout: boolean | null; choix: Record<string, boolean> };
const lirePlis = (): Plis => { try { const p = JSON.parse(localStorage.getItem(CLE_PLIS) ?? "") as Plis; return { tout: typeof p.tout === "boolean" ? p.tout : null, choix: p.choix ?? {} }; } catch { return { tout: null, choix: {} }; } };

/** Page Étude (2026-12-26) : les projets en étude, du devis à la validation des fichiers de leurs dalles, avec leur ingénieur et leur date. */
export default function EtudesPage() {
  const { user } = useAuth();
  const [filtre, setFiltre] = useState("");
  const [ingenieur, setIngenieur] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [data, montrer] = useListeStable<Liste>();
  const [erreur, setErreur] = useState("");
  /** Refus d'un enregistrement, par projet : gardé ici, la ligne pouvant changer de place entre-temps. */
  const [refus, setRefus] = useState<Record<string, string>>({});
  const [plis, setPlis] = useState<Plis>({ tout: null, choix: {} });
  useEffect(() => { setPlis(lirePlis()); }, []);
  const garder = (p: Plis) => { setPlis(p); try { localStorage.setItem(CLE_PLIS, JSON.stringify(p)); } catch { /* stockage indisponible */ } };

  useEffect(() => {
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  const lecture = useRef(0);
  const charger = useCallback(async () => {
    // Seule la dernière lecture demandée s'affiche, quel que soit l'ordre des réponses.
    const n = ++lecture.current;
    const p = new URLSearchParams({ page: String(page) });
    for (const [k, v] of Object.entries({ filtre, q, ingenieur })) if (v) p.set(k, v);
    try {
      const r = await api<Liste>(`/etudes?${p}`);
      if (n === lecture.current) { montrer(r); setErreur(""); }
    } catch (e) { if (n === lecture.current) setErreur(e instanceof ApiError ? e.message : "Chargement impossible."); }
  }, [page, filtre, q, ingenieur, montrer]);
  useEffect(() => { void charger(); }, [charger]);
  useEffect(() => { const t = setInterval(() => void charger(), RELECTURE); return () => clearInterval(t); }, [charger]);
  useActualisation(["type:Affectation", "type:Projet", "type:Dalle", "type:EtapeDalle", "type:VersionPlan", "type:DevisEntete", "type:PreExecution", "type:AccordDepassement", "type:Fichier"], () => { void charger(); }, { forcer: true });

  const compteurs = data?.compteurs ?? [];
  const choisir = (v: string) => { setFiltre(v); setPage(1); };
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  // D'office, un ingénieur voit ouverts ses projets en retard ou à livrer aujourd'hui.
  const ouvert = (p: Projet) => plis.choix[p.id] ?? plis.tout ?? (!data?.voitTout && (p.etude.situation === "retard" || (p.etude.situation === "proche" && p.etude.date === data?.aujourdhui)));
  const nbOuverts = data?.items.filter((p) => p.nbDalles > 0 && ouvert(p)).length ?? 0;
  const depliables = data?.items.some((p) => p.nbDalles > 0);
  const filtree = !!(filtre || q || ingenieur);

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
      <div className="mb-4 space-y-2">
        <div className="bande flex flex-wrap gap-2" role="group" aria-label="Affectation et date">{compteurs.filter((c) => FILTRES.includes(c.code) && (data?.voitTout || c.code !== "a_affecter")).map(puce)}</div>
        <div className="bande flex flex-wrap items-center gap-2" role="group" aria-label="Étape">
          <span className="text-[12px] font-semibold text-secondaire">Étape</span>{compteurs.filter((c) => !FILTRES.includes(c.code)).map(puce)}
        </div>
      </div>

      <div className="mb-5 flex flex-wrap items-center gap-3">
        <div className="relative w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
          <Input type="search" className="h-11 pl-9 md:h-10" placeholder="Code, libellé, client ou ville" aria-label="Rechercher un projet" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        {data?.voitTout && (
          <Select className="w-auto max-md:h-11 max-md:w-full" value={ingenieur} onChange={(e) => { setIngenieur(e.target.value); setPage(1); }} aria-label="Filtrer par ingénieur d'étude">
            <option value="">Ingénieur d&apos;étude : tous</option>
            {data.ingenieurs.map((i) => <option key={i.id} value={i.id}>{i.id === user?.id ? `${i.nom} (moi)` : i.nom}{i.actif ? "" : " (inactif)"}</option>)}
          </Select>
        )}
        {depliables && (
          <Button variant="ghost" size="sm" className="ml-auto max-md:h-11" onClick={() => garder({ tout: nbOuverts === 0, choix: {} })}>
            {nbOuverts > 0 ? <><ChevronsDownUp size={15} />Tout plier</> : <><ChevronsUpDown size={15} />Tout déplier</>}
          </Button>
        )}
      </div>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      <div className="rounded-xl border border-bordure bg-white max-xl:border-0 max-xl:bg-transparent">
        <div aria-hidden className={cn("hidden rounded-t-xl border-b border-bordure bg-fond py-3 pl-14 pr-5 text-[12px] font-semibold text-secondaire", COLONNES)}>
          <span>Projet</span><span>Dalles</span><span>Étape</span><span>Ingénieur d&apos;étude</span><span>Livraison</span>
        </div>
        <ul className="max-xl:space-y-2 xl:divide-y xl:divide-bordure">
          {data?.items.map((p) => (
            <LigneProjet key={p.id} p={p} ouvert={ouvert(p)} onBasculer={() => garder({ ...plis, choix: { ...plis.choix, [p.id]: !ouvert(p) } })} ingenieurs={data.ingenieurs.filter((i) => i.actif)} peut={data.peutAffecter} refus={refus[p.id]}
              onIngenieur={(id) => enregistrer(p, () => enregistrerIngenieurEtude(p.etude, id))} onDate={(d) => enregistrer(p, () => enregistrerDateEtude(p.etude, d))} />
          ))}
        </ul>
        {data && data.items.length === 0 && (
          <div className="rounded-xl bg-white px-6 py-14 text-center max-xl:border max-xl:border-bordure">
            <div className="font-display font-bold">{filtree ? "Aucun projet ne correspond" : "Aucun projet en étude"}</div>
            <div className="text-secondaire">{filtree ? "Modifiez la recherche ou les filtres." : data.voitTout ? "Un projet figure ici de sa création à la validation des fichiers de ses dalles." : "Les projets dont vous êtes l'ingénieur d'étude s'afficheront ici."}</div>
          </div>
        )}
        {!data && !erreur && <div className="rounded-xl bg-white"><AttenteLignes /></div>}
      </div>

      {data && (
        <div className="mt-4 flex items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{data.total} projet{data.total > 1 ? "s" : ""}</span>
          {data.total > data.pageSize && (
            <span className="flex items-center gap-3">
              Page {data.page} sur {pages}
              <Button variant="outline" size="sm" className="max-md:h-11" disabled={data.page <= 1} onClick={() => setPage(data.page - 1)}>Précédent</Button>
              <Button variant="outline" size="sm" className="max-md:h-11" disabled={data.page >= pages} onClick={() => setPage(data.page + 1)}>Suivant</Button>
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
    <li data-projet={p.code} className={cn("bg-white max-xl:overflow-hidden max-xl:rounded-xl max-xl:border max-xl:border-l-4 max-xl:border-bordure xl:last:rounded-b-xl", e.situation === "retard" ? "max-xl:border-l-rouge-vif" : e.situation === "proche" ? "max-xl:border-l-gaine" : "max-xl:border-l-bordure")}>
      <div onClick={() => router.push(fiche)} className="flex cursor-pointer items-start gap-1 py-3 pl-2 pr-4 hover:bg-fond xl:pl-3 xl:pr-5">
        <button type="button" aria-expanded={deplie} aria-label={`${deplie ? "Plier" : "Déplier"} les dalles de ${p.libelle}`} disabled={p.nbDalles === 0} onClick={(ev) => { ev.stopPropagation(); onBasculer(); }}
          className="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-lg text-secondaire hover:bg-neutre-fond hover:text-marine disabled:invisible max-md:h-11 max-md:w-11">
          <ChevronDown size={18} aria-hidden className={cn("transition-transform", !deplie && "-rotate-90")} />
        </button>
        <div className={cn("min-w-0 flex-1 max-xl:space-y-2", COLONNES)}>
          <div className="min-w-0">
            <Link href={fiche} onClick={(ev) => ev.stopPropagation()} className="block break-words font-semibold hover:text-marine hover:underline max-md:min-h-6">{p.libelle}</Link>
            <div className="text-[12px] text-secondaire"><span className="whitespace-nowrap">{p.code}</span>{[p.client, p.ville].filter(Boolean).map((x) => ` · ${x}`)}</div>
            {p.bloque && <Badge ton="rouge" className="mt-1">Bloqué</Badge>}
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
        <ul className="border-t border-bordure bg-fond/60 xl:rounded-b-[inherit]">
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
