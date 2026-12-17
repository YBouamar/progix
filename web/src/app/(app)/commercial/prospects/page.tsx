"use client";

import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { FileDown, Plus, Search, Upload } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { AffichageCoordonnee } from "../commun/coordonnee";
import { STATUTS_PROSPECT } from "../commun/libelles";
import { ImportProspects } from "./import";
import { ProspectSheet } from "./prospect-sheet";
import { libelleDe, type ListeProspects, type OptionsProspect } from "./types";

const TAILLE = 100;

function Indicateur({ label, valeur, detail }: { label: string; valeur: string; detail?: string }) {
  return (
    <div className="rounded-xl border border-bordure bg-white p-4">
      <p className="text-[12px] font-semibold uppercase tracking-wide text-attenue">{label}</p>
      <p className="mt-1 font-display text-2xl font-bold">{valeur}</p>
      {detail && <p className="mt-0.5 text-[12px] text-secondaire">{detail}</p>}
    </div>
  );
}

const Puce = ({ actif, onClick, children }: { actif: boolean; onClick: () => void; children: React.ReactNode }) => (
  <button type="button" aria-pressed={actif} onClick={onClick}
    className={cn("cursor-pointer rounded-full px-3.5 py-1.5 text-[13px] font-semibold", actif ? "bg-marine text-white" : "border border-bordure-forte bg-white text-texte hover:bg-fond")}>
    {children}
  </button>
);

/** Prospects : compteurs, filtres (source, statut, commercial, archives), liste, création, import et export Excel. */
/** L'adresse porte les filtres par colonne. */
export default function ProspectsPage() {
  return <Suspense fallback={null}><Prospects /></Suspense>;
}

function Prospects() {
  const router = useRouter();
  const [recherche, setRecherche] = useState("");
  const [q, setQ] = useState("");
  const [source, setSource] = useState("");
  const [statut, setStatut] = useState("");
  const [commercial, setCommercial] = useState("");
  const [archives, setArchives] = useState(false);
  const [page, setPage] = useState(1);
  const [vue, setVue] = useState<ListeProspects | null>(null);
  const [options, setOptions] = useState<OptionsProspect | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
  const [import_, setImport] = useState(false);
  // Filtres par colonne (décidé le 2026-12-17), appliqués par l'API.
  const colonnes = useMemo<ColonneFiltre[]>(() => [
    { cle: "raisonSociale", libelle: "Prospect", type: "texte" },
    { cle: "ville", libelle: "Ville", type: "texte" },
    { cle: "contact", libelle: "Contact", type: "texte" },
    { cle: "produit", libelle: "Produits", type: "choix", options: (options?.produits ?? []).map((p) => ({ valeur: p.code, libelle: p.libelle })) },
    { cle: "creeLe", libelle: "Créé le", type: "date" },
  ], [options]);
  const allerPremierePage = useCallback(() => setPage(1), []);
  const barre = useFiltres(colonnes, allerPremierePage);
  const { versApi } = barre;

  // Recherche différée : un appel par pause de frappe.
  useEffect(() => { const t = setTimeout(() => { setQ(recherche.trim()); setPage(1); }, 300); return () => clearTimeout(t); }, [recherche]);

  const parametres = useCallback(() => {
    const p = versApi(new URLSearchParams());
    if (q) p.set("q", q);
    if (source) p.set("source", source);
    if (statut) p.set("statut", statut);
    if (commercial === "aucun") p.set("nonAffectes", "true"); else if (commercial) p.set("commercialId", commercial);
    if (archives) p.set("archives", "true");
    return p;
  }, [q, source, statut, commercial, archives, versApi]);

  const charger = useCallback(async () => {
    const p = parametres();
    p.set("page", String(page)); p.set("taille", String(TAILLE));
    try { setVue(await api<ListeProspects>(`/commercial/prospects?${p}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Les prospects n'ont pas pu être chargés."); }
  }, [parametres, page]);
  useEffect(() => { charger(); }, [charger]);
  useEffect(() => { api<OptionsProspect>("/commercial/prospects/options").then(setOptions).catch(() => undefined); }, []);

  const droits = vue?.droits ?? options?.droits;
  const c = vue?.compteurs;
  const total = c ? c.actifs : 0;
  const conversion = c && c.actifs + c.devenusClientsAnnee > 0 ? Math.round((100 * c.devenusClientsAnnee) / (c.actifs + c.devenusClientsAnnee)) : 0;
  const pages = vue ? Math.max(1, Math.ceil(vue.total / TAILLE)) : 1;
  const modifie = (f: () => void) => { f(); setPage(1); };

  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">Prospects</h1>
          <p className="mt-1 text-[13px] text-secondaire">Suivi des prospects jusqu&apos;à leur passage client, à la première facture.</p>
        </div>
        <div className="flex flex-wrap gap-2">
          {droits?.peutExporter && (
            <a href={`/api/commercial/prospects/export.xlsx?${parametres()}`} className="inline-flex h-10 items-center gap-2 rounded-lg border border-bordure-forte bg-white px-4 text-sm font-semibold hover:bg-fond">
              <FileDown size={15} aria-hidden />Excel
            </a>
          )}
          {droits?.peutImporter && <Button variant="outline" onClick={() => setImport(true)}><Upload className="h-4 w-4" aria-hidden />Importer</Button>}
          {droits?.peutCreer && <Button onClick={() => setCreation(true)}><Plus className="h-4 w-4" aria-hidden />Nouveau prospect</Button>}
        </div>
      </div>

      {c && (
        <div className="mt-5 grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
          <Indicateur label="Prospects actifs" valeur={String(c.actifs)} detail="abandonnés exclus" />
          <Indicateur label="Nouveaux ce mois" valeur={String(c.nouveauxMois)} />
          <Indicateur label="Devenus clients cette année" valeur={String(c.devenusClientsAnnee)} detail={`${conversion} % des prospects suivis`} />
          <Indicateur label="À qualifier" valeur={String(c.parStatut.find((s) => s.statut === "a_qualifier")?.nombre ?? 0)}
            detail={`${c.parStatut.find((s) => s.statut === "qualifie")?.nombre ?? 0} qualifiés`} />
        </div>
      )}

      {c && c.parSource.length > 0 && (
        <div role="group" aria-label="Filtrer par source" className="mt-5 flex flex-wrap gap-2">
          <Puce actif={source === ""} onClick={() => modifie(() => setSource(""))}>Toutes les sources · {total}</Puce>
          {c.parSource.map((s) => (
            <Puce key={s.source} actif={source === s.source} onClick={() => modifie(() => setSource(s.source))}>
              {libelleDe(options?.sources, s.source) || s.source} · {s.nombre}
            </Puce>
          ))}
        </div>
      )}

      <BarreFiltres filtres={barre} className="mt-4 mb-0">
        <div className="relative w-full sm:w-72">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-attenue" aria-hidden />
          <Input value={recherche} onChange={(e) => setRecherche(e.target.value)} placeholder="Société, ville ou contact" aria-label="Rechercher un prospect" className="pl-9" />
        </div>
        <Select value={statut} onChange={(e) => modifie(() => setStatut(e.target.value))} aria-label="Statut" className="w-auto">
          <option value="">Statuts actifs</option>
          {Object.entries(STATUTS_PROSPECT).map(([k, s]) => <option key={k} value={k}>{s.label}</option>)}
          <option value="tous">Tous les statuts</option>
        </Select>
        {droits?.peutAffecter && (
          <Select value={commercial} onChange={(e) => modifie(() => setCommercial(e.target.value))} aria-label="Commercial" className="w-auto">
            <option value="">Tous les commerciaux</option>
            <option value="aucun">À affecter</option>
            {(options?.commerciaux ?? []).map((m) => <option key={m.id} value={m.id}>{m.nom}</option>)}
          </Select>
        )}
        {droits?.peutArchiver && (
          <label className="flex cursor-pointer items-center gap-2 text-[13px] text-secondaire">
            <input type="checkbox" className="h-4 w-4 accent-marine" checked={archives} onChange={(e) => modifie(() => setArchives(e.target.checked))} />
            Archivés
          </label>
        )}
      </BarreFiltres>

      <div className="mt-4">
        {erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>
          : !vue ? <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>
          : vue.items.length === 0 ? <p className="rounded-xl border border-bordure bg-white px-5 py-10 text-center text-[13px] text-secondaire">Aucun prospect dans cette vue. Créez-en un ou importez le fichier de l&apos;application salon.</p>
          : (
            <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
              <table className="tableau-cartes w-full min-w-[960px] border-collapse text-sm">
                <thead>
                  <tr className="border-b border-bordure text-left text-[12px] uppercase tracking-wide text-attenue">
                    <th className="px-4 py-3 font-semibold">Prospect</th><th className="px-4 py-3 font-semibold">Contact</th><th className="px-4 py-3 font-semibold">Produits</th>
                    <th className="px-4 py-3 font-semibold">Source</th><th className="px-4 py-3 font-semibold">Commercial</th>
                    <th className="px-4 py-3 font-semibold">Dernière action</th><th className="px-4 py-3 font-semibold">Statut</th><th className="px-4 py-3 font-semibold">Affaires</th>
                  </tr>
                </thead>
                <tbody>
                  {vue.items.map((p) => {
                    const s = STATUTS_PROSPECT[p.statutProspect] ?? { label: p.statutProspect, ton: "neutre" as const };
                    return (
                      <tr key={p.id} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond" onClick={() => router.push(`/commercial/fiches/${p.id}`)}>
                        <td className="px-4 py-3">
                          <Link href={`/commercial/fiches/${p.id}`} onClick={(ev) => ev.stopPropagation()} className="font-semibold text-marine hover:underline">{p.raisonSociale}</Link>
                          <div className="text-[12px] text-secondaire">{p.ville}</div>
                          {p.archive && <Badge ton="neutre" className="mt-1">Archivé</Badge>}
                        </td>
                        <td className="px-4 py-3">
                          {p.contactNom}
                          <div className="text-[12px] text-secondaire"><AffichageCoordonnee c={p.telephone} lien="tel" /></div>
                        </td>
                        <td className="max-w-[200px] px-4 py-3 text-secondaire">{p.produitsInteret.map((x) => libelleDe(options?.produits, x)).join(", ")}</td>
                        <td className="px-4 py-3">{libelleDe(options?.sources, p.source)}{p.sourceDetail && <div className="text-[12px] text-secondaire">{p.sourceDetail}</div>}</td>
                        <td className="px-4 py-3">{p.commercialNom ?? <span className="font-semibold text-orange-texte">À affecter</span>}</td>
                        <td className="px-4 py-3 text-secondaire">{p.derniereActivite ? formatDate(p.derniereActivite.date) : "Aucune"}</td>
                        <td className="px-4 py-3"><Badge ton={s.ton}>{s.label}</Badge></td>
                        <td className="px-4 py-3 text-secondaire">{p.affaires > 0 ? `${p.affaires} affaire${p.affaires > 1 ? "s" : ""}` : "-"}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
              {vue.coordonneesMasquees && <p className="border-t border-bordure px-4 py-3 text-[13px] text-secondaire">Les téléphones et courriels ne sont visibles que par la direction commerciale et le secrétariat.</p>}
            </div>
          )}
      </div>

      {vue && pages > 1 && (
        <div className="mt-3 flex items-center justify-end gap-3 text-[13px] text-secondaire">
          <span>Page {page} sur {pages} · {vue.total} prospects</span>
          <Button size="sm" variant="outline" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
          <Button size="sm" variant="outline" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
        </div>
      )}

      <ProspectSheet ouvert={creation} options={options} onFermer={() => setCreation(false)} onCree={(id) => { setCreation(false); router.push(`/commercial/fiches/${id}`); }} />
      {import_ && <ImportProspects options={options} onClose={() => setImport(false)} onImporte={() => charger()} />}
    </div>
  );
}
