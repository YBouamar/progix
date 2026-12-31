"use client";

import Link from "next/link";
import { Suspense, useCallback, useEffect, useRef, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { ChevronDown, Plus, Search, SlidersHorizontal } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutDiriger, peutGererProjets, peutSupprimerProjet, useAuth } from "@/lib/auth";
import { cn, formatDate, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { AttenteLignes } from "@/components/ui/attente";
import { CLES_FILTRES, FiltresActifs, PanneauFiltres, type ChoixFiltres, type Filtres } from "./filtres";
import { ProjetSheet } from "./projet-sheet";
import { SupprimerProjet } from "./suppression";
import { POUTRE, TON_STATUT, type ProjetListe, type Referentiel } from "./types";
import { useActualisation } from "@/lib/temps-reel";

const PAGE = 20;
/** Dernière adresse de la liste, reprise par « Tous les projets » sur la fiche d'un projet. */
const ADRESSE_LISTE = "progix.projets.liste";
const PANNEAU = "progix.projets.filtres";
const ANNEE = new Date().getFullYear();

/** L'adresse porte tous les filtres : ils survivent à l'ouverture d'un projet, à un rechargement, et la liste filtrée se partage par son lien. */
export default function ProjetsPage() {
  return <Suspense fallback={null}><Projets /></Suspense>;
}

function Projets() {
  const { user } = useAuth();
  const router = useRouter();
  const adresse = useSearchParams();
  const ecriture = peutGererProjets(user);
  const suppression = peutSupprimerProjet(user);
  const [ref, setRef] = useState<Referentiel | null>(null);
  const [statut, setStatut] = useState(adresse.get("statut") ?? "");
  const [entite, setEntite] = useState(adresse.get("entite") ?? "");
  // Le dessinateur en chef voit tout ce qui attend des plans, quelle que soit l'année du projet.
  const [annee, setAnnee] = useState(() => { const a = adresse.get("annee"); return a === "toutes" ? "" : a ?? (user?.role === "dessinateur_chef" ? "" : String(ANNEE)); });
  const [supprimes, setSupprimes] = useState(adresse.get("supprimes") === "true");
  const [saisie, setSaisie] = useState(adresse.get("q") ?? "");
  const [q, setQ] = useState(saisie);
  const [page, setPage] = useState(Math.max(1, Number(adresse.get("page")) || 1));
  const [f, setF] = useState<Filtres>(() => Object.fromEntries(CLES_FILTRES.map((c) => [c, adresse.get(c) ?? ""])));
  const [choix, setChoix] = useState<ChoixFiltres>({});
  // Panneau des filtres plié ou déplié : le choix est gardé sur l'appareil.
  const [ouvert, setOuvert] = useState(false);
  useEffect(() => { try { setOuvert(localStorage.getItem(PANNEAU) === "1"); } catch { /* stockage refusé */ } }, []);
  const plier = (oui: boolean) => { setOuvert(oui); try { localStorage.setItem(PANNEAU, oui ? "1" : "0"); } catch { /* stockage refusé */ } };
  const [data, setData] = useState<ProjetListe | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);

  useEffect(() => { api<Referentiel>("/projets/referentiel").then(setRef).catch(() => undefined); }, []);
  useEffect(() => { api<ChoixFiltres>("/projets/filtres").then(setChoix).catch(() => undefined); }, []);

  // « Nouveau projet » lancé depuis la recherche globale : la fiche de création s'ouvre, puis l'adresse est nettoyée.
  const demandeCreation = adresse.get("nouveau") === "1";
  useEffect(() => {
    if (!demandeCreation || !ecriture) return;
    setCreation(true);
    router.replace("/projets");
  }, [demandeCreation, ecriture, router]);

  useEffect(() => {
    if (saisie.trim() === q) return;
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie, q]);

  // Des dates de création précises remplacent la période.
  const datesPrecises = !!(f.du || f.au);
  const nbFiltres = CLES_FILTRES.filter((c) => f[c]).length;
  const filtrer = (patch: Filtres) => { setF((x) => ({ ...x, ...patch })); setPage(1); };

  useEffect(() => {
    if (demandeCreation) return;
    const p = new URLSearchParams(Object.entries({ statut, entite, q, ...f }).filter(([, v]) => v));
    p.set("annee", annee || "toutes");
    if (supprimes) p.set("supprimes", "true");
    if (page > 1) p.set("page", String(page));
    window.history.replaceState(null, "", `/projets?${p}`);
    try { sessionStorage.setItem(ADRESSE_LISTE, `/projets?${p}`); } catch { /* stockage refusé : le retour ouvre la liste entière */ }
  }, [statut, entite, annee, q, supprimes, page, f, demandeCreation]);

  const charger = useCallback(async () => {
    try {
      const p = new URLSearchParams({ page: String(page), pageSize: String(PAGE), liste: "true", supprimes: String(supprimes) });
      if (statut) p.set("statut", statut);
      if (entite) p.set("entite", entite);
      if (annee && !datesPrecises) p.set("annee", annee);
      if (q) p.set("q", q);
      for (const c of CLES_FILTRES) if (f[c]) p.set(c, f[c]);
      setData(await api<ProjetListe>(`/projets?${p}`));
      setErreur("");
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Chargement impossible.");
    }
  }, [page, statut, entite, annee, q, supprimes, f, datesPrecises]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation((s) => s.some((x) => x.startsWith("projet:") || x === "type:Dalle" || x === "type:EtapeDalle" || x === "type:VersionPlan"), () => { charger(); }, { forcer: true });

  useEffect(() => { charger(); }, [charger]);

  // « Projets » cliqué dans le menu depuis la liste filtrée : l'adresse redevient nue, la liste repart entière.
  const nue = adresse.toString() === "";
  const etaitNue = useRef(true);
  useEffect(() => {
    if (nue && !etaitNue.current) {
      setStatut(""); setEntite(""); setSaisie(""); setQ(""); setSupprimes(false); setF({}); setPage(1);
      setAnnee(user?.role === "dessinateur_chef" ? "" : String(ANNEE));
    }
    etaitNue.current = nue;
  }, [nue, user]);

  const compteurs = data?.compteurs ?? [];
  const onglets = [{ statut: "", label: "Tous", nb: compteurs.reduce((s, c) => s + c.nb, 0) }, ...compteurs];
  const pages = data ? Math.max(1, Math.ceil(data.total / PAGE)) : 1;
  const filtre = (v: string, set: (v: string) => void) => { set(v); setPage(1); };

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="bande flex flex-wrap gap-2 max-md:w-[calc(100%+2rem)]">
          {onglets.map((o) => (
            <button key={o.statut} aria-pressed={statut === o.statut} onClick={() => filtre(o.statut, setStatut)}
              className={cn("flex min-h-9 cursor-pointer items-center gap-2 rounded-full border px-3.5 py-1.5 text-[13px] font-semibold",
                statut === o.statut ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
              {o.label}
              <span className={cn("font-display text-[12px]", statut === o.statut ? "text-white/80" : "text-attenue")}>{o.nb}</span>
            </button>
          ))}
        </div>
        {/* Téléphone : bouton flottant au-dessus de la barre du bas. */}
        {ecriture && <Button className="ml-auto max-md:fixed max-md:bottom-[calc(72px+max(env(safe-area-inset-bottom),8px))] max-md:right-4 max-md:z-20 max-md:h-12 max-md:rounded-full max-md:px-5 max-md:shadow-lg" onClick={() => setCreation(true)}><Plus size={16} />Nouveau projet</Button>}
      </div>

      <div className="mb-5 flex flex-wrap items-center gap-3">
        <div className="relative w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
          <Input type="search" className="h-11 pl-9 md:h-10" placeholder="Code, libellé, client ou ville" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        <Select className="w-auto max-md:flex-1" value={datesPrecises ? "dates" : annee} disabled={datesPrecises} onChange={(e) => filtre(e.target.value, setAnnee)} aria-label="Période">
          {datesPrecises && <option value="dates">Période : dates choisies</option>}
          <option value={ANNEE}>Période : {ANNEE}</option>
          <option value={ANNEE - 1}>{ANNEE - 1}</option>
          <option value="">Toutes</option>
        </Select>
        <Select className="w-auto max-md:flex-1" value={entite} onChange={(e) => filtre(e.target.value, setEntite)} aria-label="Entité">
          <option value="">Entité : toutes</option>
          {ref?.entites.map((e) => <option key={e.code} value={e.code}>{e.code}</option>)}
        </Select>
        <Button variant="outline" className="max-md:flex-1" aria-expanded={ouvert} aria-controls="filtres-projets" title={ouvert ? "Replier les filtres" : "Déplier les filtres"} onClick={() => plier(!ouvert)}>
          <SlidersHorizontal size={16} />Filtres{nbFiltres > 0 && ` (${nbFiltres})`}
          <ChevronDown size={16} className={cn("transition-transform", ouvert && "rotate-180")} />
        </Button>
        <label className="ml-auto flex min-h-10 cursor-pointer items-center gap-2 text-[13px] font-semibold text-secondaire">
          <input type="checkbox" className="h-4 w-4 accent-marine" checked={supprimes}
            onChange={(e) => { setSupprimes(e.target.checked); setPage(1); }} />
          Projets supprimés
        </label>
      </div>

      {ouvert && <PanneauFiltres f={f} choix={choix} types={ref?.types ?? []} onChange={filtrer} onReplier={() => plier(false)} />}
      <FiltresActifs f={f} choix={choix} types={ref?.types ?? []} onChange={filtrer} />

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {data?.limiteAMesProjets && (
        <p className="mb-4 rounded-lg bg-marine/5 px-4 py-3 text-[13px] text-secondaire">Seuls s&apos;affichent vos projets. Les autres se consultent par la recherche générale, la loupe de l&apos;en-tête, sans pouvoir les modifier.</p>
      )}
      {data?.limiteAuxPlans && (
        <p className="mb-4 rounded-lg bg-marine/5 px-4 py-3 text-[13px] text-secondaire">Seuls s&apos;affichent les projets qui attendent des plans d&apos;exécution, leur envoi au bureau de contrôle ou sa réponse. Les autres s&apos;ouvrent par la recherche générale, la loupe de l&apos;en-tête.</p>
      )}

      {/* Téléphone : une carte par projet. */}
      <ul className="space-y-2 md:hidden">
        {data?.items.map((p) => (
          <li key={p.id} className={cn("relative rounded-xl border border-bordure bg-white", p.supprime && "bg-fond")}>
            <Link href={`/projets/${p.id}`} className="block px-4 py-3">
              <span className="flex items-center gap-2 pr-8">
                <span className={cn("flex-1 font-display text-[13px] font-bold", p.supprime ? "text-secondaire" : "text-marine")}>{p.code}</span>
                <Badge ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>
                {p.bloque && <Badge ton="rouge">Bloqué</Badge>}
                {p.typeOuvrage === POUTRE && <Badge ton="violet">Poutre</Badge>}
              </span>
              <span className="mt-0.5 block font-semibold">{p.libelle}</span>
              <span className="block text-[13px] text-secondaire">{[p.supprime ? p.suppressionInfo : p.client, p.ville].filter(Boolean).join(" · ")}</span>
              <span className="mt-2 flex items-center gap-2 text-[12px] text-secondaire">
                {p.nbDalles > 0 && (
                  <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-neutre-fond" aria-hidden>
                    <span className={cn("block h-full rounded-full", p.dallesRealisees >= p.nbDalles ? "bg-vert-texte" : "bg-marine")}
                      style={{ width: `${Math.min(100, p.dallesRealisees / p.nbDalles * 100)}%` }} />
                  </span>
                )}
                <span className={p.nbDalles > 0 ? "" : "flex-1"}>{p.dallesRealisees} sur {p.nbDalles} dalle{p.nbDalles > 1 ? "s" : ""} · {formatSurface(p.surface)}</span>
              </span>
              <span className="mt-1 block text-[12px] text-secondaire">{[p.entite, p.typeLabel].filter(Boolean).join(" · ")}</span>
              <span className="block text-[12px] text-secondaire">Étude : {p.ingenieurEtude || "non affecté"} · Exécution : {p.ingenieurs || "non affecté"}</span>
            </Link>
            {suppression && !p.supprime && <span className="absolute right-2 top-2"><SupprimerProjet projet={p} direction={peutDiriger(user)} onSupprime={charger} /></span>}
          </li>
        ))}
      </ul>

      <div className={cn("overflow-x-auto rounded-xl border border-bordure bg-white", data && data.items.length > 0 && "max-md:hidden")}>
        <table className="w-full text-left max-md:hidden">
          <thead className="whitespace-nowrap border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-2.5 py-3 font-semibold">Code</th>
              <th className="px-2.5 py-3 font-semibold">Libellé et client</th>
              <th className="px-2.5 py-3 font-semibold">Ville</th>
              <th className="px-2.5 py-3 font-semibold">Créé le</th>
              <th className="px-2.5 py-3 font-semibold">Entité, type</th>
              <th className="px-2.5 py-3 font-semibold">Ingénieurs</th>
              <th className="px-2.5 py-3 font-semibold">Statut</th>
              <th className="px-2.5 py-3 text-right font-semibold">Dalles</th>
              <th className="px-2.5 py-3 text-right font-semibold">Surface</th>
              {suppression && <th className="w-10" aria-label="Actions" />}
            </tr>
          </thead>
          <tbody>
            {data?.items.map((p) => (
              <tr key={p.id} onClick={() => router.push(`/projets/${p.id}`)}
                className={cn("cursor-pointer border-b border-bordure last:border-0 hover:bg-fond", p.supprime && "bg-fond text-secondaire")}>
                <td className={cn("whitespace-nowrap px-2.5 py-3 font-display font-bold", p.supprime ? "text-secondaire" : "text-marine")}>{p.code}</td>
                <td className="min-w-[190px] px-2.5 py-3">
                  <div className="font-semibold">{p.libelle}{p.typeOuvrage === POUTRE && <Badge ton="violet" className="ml-2 align-middle">Poutre</Badge>}</div>
                  <div className="text-[13px] text-secondaire">{p.supprime ? p.suppressionInfo : p.client}</div>
                </td>
                <td className="px-2.5 py-3 text-secondaire">{p.ville}</td>
                <td className="whitespace-nowrap px-2.5 py-3 font-display text-secondaire">{formatDate(p.dateCreation)}</td>
                <td className="px-2.5 py-3"><span className="block font-display">{p.entite}</span><span className="text-[13px] text-secondaire">{p.typeLabel}</span></td>
                <td className="px-2.5 py-3 text-[12px]">
                  {[["Étude", p.ingenieurEtude], ["Exécution", p.ingenieurs]].map(([l, nom]) => (
                    <span key={l} title={nom ? `${l} : ${nom}` : undefined} className="block w-40 truncate"><span className="text-secondaire">{l} : </span>{nom || <span className="text-secondaire">non affecté</span>}</span>
                  ))}
                </td>
                <td className="whitespace-nowrap px-2.5 py-3"><span className="flex flex-col items-start gap-1">
                  <Badge ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>
                  {p.bloque && <Badge ton="rouge">Bloqué</Badge>}
                </span></td>
                <td className="whitespace-nowrap px-2.5 py-3 text-right font-display">
                  {p.dallesRealisees} sur {p.nbDalles}
                  {/* Part des dalles réalisées : lisible d'un coup d'oeil dans la liste. */}
                  {p.nbDalles > 0 && (
                    <span className="ml-auto mt-1.5 block h-1 w-16 overflow-hidden rounded-full bg-neutre-fond" aria-hidden>
                      <span className={cn("block h-full rounded-full", p.dallesRealisees >= p.nbDalles ? "bg-vert-texte" : "bg-marine")}
                        style={{ width: `${Math.min(100, p.dallesRealisees / p.nbDalles * 100)}%` }} />
                    </span>
                  )}
                </td>
                <td className="whitespace-nowrap px-2.5 py-3 text-right font-display">{formatSurface(p.surface)}</td>
                {suppression && <td className="w-10 py-3 pr-3">{!p.supprime && <SupprimerProjet projet={p} direction={peutDiriger(user)} onSupprime={charger} />}</td>}
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && (
          <div className="px-6 py-14 text-center">
            <div className="font-display font-bold">Aucun projet ne correspond</div>
            <div className="text-secondaire">Modifiez la recherche ou les filtres.</div>
          </div>
        )}
        {!data && !erreur && <AttenteLignes />}
      </div>

      {data && (
        <div className="mt-4 flex items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{data.total} {supprimes ? "projet(s) supprimé(s), en lecture seule" : "projet(s)"}</span>
          {data.total > PAGE && (
            <span className="flex items-center gap-3">
              Page {page} sur {pages}
              <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
              <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
            </span>
          )}
        </div>
      )}

      {creation && ref && (
        <ProjetSheet projet={null} referentiel={ref} onClose={() => setCreation(false)}
          onSaved={(p) => router.push(`/projets/${p.id}`)} />
      )}
    </div>
  );
}
