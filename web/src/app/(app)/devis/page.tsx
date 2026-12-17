"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import { BarreFiltres, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { FiltresSocieteActivite } from "@/components/filtres-societe";
import { useRouter } from "next/navigation";
import { Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { aQualite, limiteeAffectations, useAuth } from "@/lib/auth";
import Link from "next/link";
import { cn, formatDH, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { TON_ETAT, type DevisListe } from "./types";
import { SupprimerDevis } from "./suppression";
import { useActualisation } from "@/lib/temps-reel";
import { useThemesEntite } from "@/lib/themes-entite";
import { BadgeEntite } from "@/components/badge-entite";

const PAGE = 20;
/** Valeur du filtre Ingénieur pour les devis sans ingénieur. */
const SANS = "aucun";
type Filtres = { ingenieur: string; avecSans: boolean; commercial: string; projet: string; du: string; au: string; entite: string; activite: string };
const VIDE: Filtres = { ingenieur: "", avecSans: false, commercial: "", projet: "", du: "", au: "", entite: "", activite: "" };
/** État fictif de la liste : les projets qui n'ont encore aucun devis. */
const A_CREER = "a_creer";
type ACreer = { projetId: string; projetCode: string; projet: string; entite: string; client: string; commercial: string | null; dalles: number; surface: number };
type Choix = { commerciaux: { id: string; nom: string }[]; projets: { id: string; code: string; libelle: string }[] };

/** États mis en avant en grandes cases : les étapes du travail sur un devis. */
const PRINCIPAUX = [A_CREER, "brouillon", "envoye", "valide"];

/** Colonnes filtrables en plus des filtres d'origine (décidé le 2026-12-17), appliquées par l'API. */
const COLONNES: ColonneFiltre[] = [
  { cle: "numero", libelle: "Numéro", type: "texte" },
  { cle: "projet", libelle: "Projet", type: "texte" },
  { cle: "client", libelle: "Client", type: "texte" },
  { cle: "echeance", libelle: "Échéance", type: "date" },
  { cle: "montant", libelle: "Montant TTC", type: "nombre" },
];

/** L'adresse porte les filtres par colonne. */
export default function DevisPage() {
  return <Suspense fallback={null}><ListeDevis /></Suspense>;
}

function ListeDevis() {
  const { lisere } = useThemesEntite();
  const router = useRouter();
  const [etat, setEtat] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<DevisListe | null>(null);
  const [erreur, setErreur] = useState("");
  // Un ingénieur arrive sur ses devis et ceux qui n'ont pas encore d'ingénieur ; il élargit s'il le veut.
  const { user } = useAuth();
  // Ingénieur limité à ses affectations : ses devis d'abord.
  const sesDevis = limiteeAffectations(user) && aQualite(user, "ingenieur");
  const parDefaut: Filtres = sesDevis && user ? { ...VIDE, ingenieur: user.id, avecSans: true } : VIDE;
  const [f, setF] = useState<Filtres>(parDefaut);
  const [ingenieurs, setIngenieurs] = useState<{ id: string; nom: string }[]>([]);
  const [choix, setChoix] = useState<Choix>({ commerciaux: [], projets: [] });
  const [aCreer, setACreer] = useState<{ peutCreer: boolean; items: ACreer[] }>({ peutCreer: false, items: [] });
  const [creation, setCreation] = useState("");
  const filtrer = (patch: Partial<Filtres>) => { setF((x) => ({ ...x, ...patch })); setPage(1); };
  const filtresActifs = JSON.stringify(f) !== JSON.stringify(VIDE);
  const allerPremierePage = useCallback(() => setPage(1), []);
  const filtres = useFiltres(COLONNES, allerPremierePage);
  const { versApi } = filtres;

  useEffect(() => {
    api<{ id: string; nom: string }[]>("/devis/ingenieurs").then(setIngenieurs).catch(() => undefined);
    api<Choix>("/devis/filtres").then(setChoix).catch(() => undefined);
  }, []);

  useEffect(() => {
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  // Devis à créer : projets sans devis, filtrés par la recherche, le projet et le commercial (ni ingénieur ni date tant que le devis n'existe pas).
  useEffect(() => {
    const p = new URLSearchParams();
    if (q) p.set("q", q);
    if (f.commercial) p.set("commercial", f.commercial);
    if (f.projet) p.set("projetId", f.projet);
    api<{ peutCreer: boolean; items: ACreer[] }>(`/devis/a-creer?${p}`).then(setACreer).catch(() => undefined);
  }, [q, f.commercial, f.projet]);

  async function creer(a: ACreer) {
    setCreation(a.projetId); setErreur("");
    try {
      const d = await api<{ id: string }>("/devis", { method: "POST", body: JSON.stringify({ projetId: a.projetId }) });
      router.push(`/devis/${d.id}`);
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Création impossible."); setCreation(""); }
  }

  const charger = useCallback(async () => {
    try {
      const p = versApi(new URLSearchParams({ page: String(page), pageSize: String(PAGE) }));
      if (etat && etat !== A_CREER) p.set("etat", etat);
      if (q) p.set("q", q);
      if (f.ingenieur === SANS) p.set("sansIngenieur", "true");
      else if (f.ingenieur) { p.set("ingenieur", f.ingenieur); if (f.avecSans) p.set("sansIngenieur", "true"); }
      if (f.commercial) p.set("commercial", f.commercial);
      if (f.projet) p.set("projetId", f.projet);
      if (f.du) p.set("du", f.du);
      if (f.au) p.set("au", f.au);
      if (f.entite) p.set("entite", f.entite);
      if (f.activite) p.set("activite", f.activite);
      setData(await api<DevisListe>(`/devis?${p}`));
      setErreur("");
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Chargement impossible.");
    }
  }, [page, etat, q, f, versApi]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation((s) => s.some((x) => x.startsWith("devis:")), () => { charger(); }, { forcer: true });

  useEffect(() => { charger(); }, [charger]);

  const compteurs = data?.compteurs ?? [];
  const onglets = [{ etat: "", label: "Tous", nb: compteurs.reduce((s, c) => s + c.nb, 0) + aCreer.items.length }, { etat: A_CREER, label: "À créer", nb: aCreer.items.length }, ...compteurs];
  // Les devis à créer ouvrent la liste « Tous » (première page) et forment seuls la liste « À créer ».
  const montreACreer = etat === A_CREER || (etat === "" && page === 1);
  const devis = etat === A_CREER ? [] : data?.items ?? [];
  const vide = !!data && devis.length === 0 && !(montreACreer && aCreer.items.length > 0);
  const pages = data ? Math.max(1, Math.ceil(data.total / PAGE)) : 1;

  return (
    <div>
      {/* Les étapes du travail en grandes cases, les autres états en pastilles. */}
      <div className="mb-3 grid grid-cols-2 gap-2 md:grid-cols-4">
        {onglets.filter((o) => PRINCIPAUX.includes(o.etat)).map((o) => (
          <button key={o.etat} aria-pressed={etat === o.etat} onClick={() => { setEtat(etat === o.etat ? "" : o.etat); setPage(1); }}
            className={cn("flex cursor-pointer flex-col items-start gap-0.5 rounded-xl bg-white px-4 py-3 text-left",
              etat === o.etat ? "border-2 border-marine" : "border border-bordure hover:border-bordure-forte")}>
            <span className="text-[13px] text-secondaire">{o.label}</span>
            <span className="font-display text-[26px] font-bold leading-tight">{o.nb}</span>
          </button>
        ))}
      </div>
      <div className="bande mb-4 flex flex-wrap gap-2">
        {onglets.filter((o) => !PRINCIPAUX.includes(o.etat)).map((o) => (
          <button key={o.etat} aria-pressed={etat === o.etat} onClick={() => { setEtat(o.etat); setPage(1); }}
            className={cn("flex cursor-pointer items-center gap-2 rounded-full border px-3.5 py-1.5 text-[13px] font-semibold",
              etat === o.etat ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            {o.label}
            <span className={cn("font-display text-[12px]", etat === o.etat ? "text-white/80" : "text-attenue")}>{o.nb}</span>
          </button>
        ))}
      </div>
      <BarreFiltres filtres={filtres} className="mb-3">
        <div className="relative w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
          <Input className="pl-9" placeholder="Numéro, projet" aria-label="Recherche par numéro ou projet" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        <span className="ml-auto text-[13px] text-secondaire max-md:hidden">Un devis se crée depuis la fiche du projet.</span>
      </BarreFiltres>
      <div className="mb-5 flex flex-wrap items-end gap-3 max-md:grid max-md:grid-cols-2 max-md:[&_select]:w-full max-md:[&_input]:w-full">
        <Field label="Ingénieur">
          <Select className="h-9 w-52" value={f.ingenieur} onChange={(e) => filtrer({ ingenieur: e.target.value, avecSans: e.target.value === user?.id && sesDevis })}>
            <option value="">Tous</option>
            <option value={SANS}>Sans ingénieur</option>
            {ingenieurs.map((i) => <option key={i.id} value={i.id}>{i.id === user?.id ? `${i.nom} (moi)` : i.nom}</option>)}
          </Select>
        </Field>
        {f.ingenieur && f.ingenieur !== SANS && (
          <label className="flex h-9 cursor-pointer items-center gap-2 text-[13px]">
            <input type="checkbox" className="h-4 w-4 accent-marine" checked={f.avecSans} onChange={(e) => filtrer({ avecSans: e.target.checked })} />
            Avec les devis sans ingénieur
          </label>
        )}
        <Field label="Commercial">
          <Select className="h-9 w-48" value={f.commercial} onChange={(e) => filtrer({ commercial: e.target.value })}>
            <option value="">Tous</option>
            {choix.commerciaux.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
          </Select>
        </Field>
        <Field label="Projet">
          <Select className="h-9 w-60" value={f.projet} onChange={(e) => filtrer({ projet: e.target.value })}>
            <option value="">Tous</option>
            {choix.projets.map((p) => <option key={p.id} value={p.id}>{p.code} · {p.libelle}</option>)}
          </Select>
        </Field>
        <Field label="Société et activité">
          <FiltresSocieteActivite entite={f.entite} onEntite={(v) => filtrer({ entite: v })} activite={f.activite} onActivite={(v) => filtrer({ activite: v })} />
        </Field>
        <Field label="Devis du"><Input type="date" className="h-9 w-40" value={f.du} onChange={(e) => filtrer({ du: e.target.value })} /></Field>
        <Field label="au"><Input type="date" className="h-9 w-40" value={f.au} onChange={(e) => filtrer({ au: e.target.value })} /></Field>
        {filtresActifs && <Button size="sm" variant="ghost" className="h-9" onClick={() => { setF(VIDE); setPage(1); }}>Voir tous les devis</Button>}
      </div>
      {sesDevis && f.ingenieur === user?.id && (
        <p className="-mt-2 mb-4 text-[13px] text-secondaire">Vous voyez vos devis{f.avecSans ? " et ceux qui n'ont pas encore d'ingénieur" : ""}. Pour voir ceux des autres, changez le filtre Ingénieur.</p>
      )}

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full text-left">
          <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-5 py-3 font-semibold">Devis</th>
              <th className="px-5 py-3 font-semibold">Projet et client</th>
              <th className="px-5 py-3 font-semibold">Avancement</th>
              <th className="px-5 py-3 font-semibold">Ingénieur</th>
              <th className="px-5 py-3 font-semibold">Commercial</th>
              <th className="px-5 py-3 font-semibold">État</th>
              <th className="px-5 py-3 font-semibold">Échéance</th>
              <th className="px-5 py-3 text-right font-semibold">Montant TTC</th>
              <th className="w-10" aria-label="Actions" />
            </tr>
          </thead>
          <tbody>
            {montreACreer && aCreer.items.map((a) => (
              <tr key={a.projetId} style={lisere(a.entite)} className="border-b border-bordure bg-orange-fond/40 last:border-0">
                <td className="whitespace-nowrap px-5 py-3">
                  <div className="font-display font-bold text-orange-texte">Devis à créer</div>
                  <div className="mt-0.5 text-[12px] text-attenue"><BadgeEntite entite={a.entite} className="mr-1 align-middle" />{a.dalles} dalle{a.dalles > 1 ? "s" : ""}{a.surface > 0 ? ` · ${formatSurface(a.surface)}` : ""}</div>
                </td>
                <td className="px-5 py-3">
                  <Link href={`/projets/${a.projetId}`} className="font-semibold hover:text-marine hover:underline">{a.projetCode} · {a.projet}</Link>
                  <div className="text-[13px] text-secondaire">{a.client}</div>
                </td>
                <td className="px-5 py-3 text-[13px] text-secondaire">Devis à créer</td>
                <td className="px-5 py-3 text-secondaire" />
                <td className="px-5 py-3 text-secondaire">{a.commercial ?? "Non renseigné"}</td>
                <td className="px-5 py-3"><Badge ton="orange">À créer</Badge></td>
                <td className="px-5 py-3 text-[13px] text-secondaire">{a.dalles === 0 ? "Ajoutez d'abord des dalles au projet" : ""}</td>
                <td className="whitespace-nowrap px-5 py-3 text-right">
                  {a.dalles === 0 ? <Link href={`/projets/${a.projetId}`} className="text-[13px] font-semibold text-marine hover:underline">Ouvrir le projet</Link>
                    : aCreer.peutCreer && <Button size="sm" disabled={!!creation} onClick={() => creer(a)}>{creation === a.projetId ? "Création..." : "Créer le devis"}</Button>}
                </td>
                <td />
              </tr>
            ))}
            {devis.map((d) => (
              <tr key={d.id} onClick={() => router.push(`/devis/${d.id}`)} style={lisere(d.entite)} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                <td className="whitespace-nowrap px-5 py-3">
                  <div className={cn("font-display font-bold text-marine", d.etat === "remplace" && "line-through")}>{d.numero}</div>
                  <div className="mt-0.5 text-[12px] text-attenue"><BadgeEntite entite={d.entite} className="mr-1 align-middle" />Version {d.version}</div>
                  {d.variante && <div className="text-[12px] font-semibold text-secondaire">{d.variante}</div>}
                </td>
                <td className="px-5 py-3">
                  <div className="font-semibold">{d.projet}</div>
                  <div className="text-[13px] text-secondaire">{d.client}</div>
                </td>
                <td className="px-5 py-3 text-[13px]">
                  <div className="font-semibold">{d.avancement.titre}</div>
                  {d.avancement.detail && <div className="text-secondaire">{d.avancement.detail}</div>}
                </td>
                <td className="px-5 py-3">{d.ingenieur ?? <span className="text-orange-texte">Sans ingénieur</span>}</td>
                <td className="px-5 py-3 text-secondaire">{d.commercial ?? "Non renseigné"}</td>
                <td className="px-5 py-3"><Badge ton={TON_ETAT[d.etat] ?? "neutre"}>{d.etatLabel}</Badge></td>
                <td className="min-w-[200px] px-5 py-3 text-[13px] text-secondaire">
                  {d.info}{d.alerte && <span className={d.alerte.startsWith("expire") ? "font-semibold text-rouge-texte" : "font-semibold text-orange-texte"}> · {d.alerte}</span>}{d.pdfSigne === false && <span className="font-semibold text-orange-texte"> · devis signé du client à importer</span>}
                </td>
                <td className="whitespace-nowrap px-5 py-3 text-right font-display font-bold">{formatDH(d.totalTTC)}</td>
                <td className="w-10 py-3 pr-3">{d.supprimable && <SupprimerDevis devis={d} documents={d.documents} onSupprime={charger} />}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {vide && (
          <div className="px-6 py-14 text-center">
            <div className="font-display font-bold">Aucun devis ne correspond</div>
            <div className="text-secondaire">Modifiez la recherche, l&apos;état ou les filtres.</div>
          </div>
        )}
      </div>

      {data && (
        <div className="mt-4 flex items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{etat === A_CREER ? `${aCreer.items.length} devis à créer` : `${data.total} devis${montreACreer && aCreer.items.length > 0 ? `, et ${aCreer.items.length} à créer` : ""}`}</span>
          {etat !== A_CREER && data.total > PAGE && (
            <span className="flex items-center gap-3">
              Page {page} sur {pages}
              <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
              <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
            </span>
          )}
        </div>
      )}
    </div>
  );
}
