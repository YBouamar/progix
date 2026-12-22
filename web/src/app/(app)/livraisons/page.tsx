"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import { BarreFiltres, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { Plus, Search } from "lucide-react";
import { api, ApiError, type Paged } from "@/lib/api";
import { formatDate, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { useActualisation } from "@/lib/temps-reel";
import { BadgeEntite } from "@/components/badge-entite";
import { type Bon, CreationBon, FicheBon } from "./bon";

const PAGE = 20;
const ANNEE = new Date().getFullYear();
const ENTITES: Record<string, string> = { APT: "Africa PT / MK4", BBR: "BECOMAR" };

/** Filtres par colonne (décidé le 2026-12-17), appliqués par l'API. */
const COLONNES: ColonneFiltre[] = [
  { cle: "entite", libelle: "Société", type: "choix", options: Object.entries(ENTITES).map(([valeur, libelle]) => ({ valeur, libelle })) },
  { cle: "numero", libelle: "Bon", type: "texte" },
  { cle: "dateLivraison", libelle: "Date", type: "date" },
  { cle: "projet", libelle: "Projet", type: "texte" },
  { cle: "client", libelle: "Client", type: "texte" },
  { cle: "surface", libelle: "Surface (m²)", type: "nombre" },
  { cle: "facture", libelle: "Facturé", type: "booleen" },
  { cle: "intervention", libelle: "Bon d'intervention", type: "booleen" },
];

/** L'adresse porte les filtres par colonne. */
export default function LivraisonsPage() {
  return <Suspense fallback={null}><Livraisons /></Suspense>;
}

function Livraisons() {
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [annee, setAnnee] = useState(String(ANNEE));
  const [page, setPage] = useState(1);
  const [data, setData] = useState<Paged<Bon> | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
  const [ouvert, setOuvert] = useState<Bon | null>(null);
  const allerPremierePage = useCallback(() => setPage(1), []);
  const filtres = useFiltres(COLONNES, allerPremierePage);
  const { versApi } = filtres;

  useEffect(() => { const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300); return () => clearTimeout(t); }, [saisie]);

  const charger = useCallback(() => {
    const p = versApi(new URLSearchParams({ page: String(page), pageSize: String(PAGE) }));
    if (q) p.set("q", q);
    if (annee) p.set("annee", annee);
    api<Paged<Bon>>(`/livraisons?${p}`).then((r) => { setData(r); setErreur(""); })
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [page, q, annee, versApi]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation(["type:BonLivraison", "type:LigneLivraison", "type:Facture", "type:EtapeDalle"], () => { charger(); }, { forcer: true });
  useEffect(() => { charger(); }, [charger]);

  const pages = data ? Math.max(1, Math.ceil(data.total / PAGE)) : 1;

  return (
    <div>
      <BarreFiltres filtres={filtres} className="mb-5">
        <div className="relative w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
          <Input className="pl-9" placeholder="Numéro, projet" aria-label="Recherche par numéro ou projet" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        <Select className="w-auto" aria-label="Période" value={annee} onChange={(e) => { setAnnee(e.target.value); setPage(1); }}>
          <option value={ANNEE}>Période : {ANNEE}</option><option value={ANNEE - 1}>{ANNEE - 1}</option><option value="">Toutes</option>
        </Select>
        <Button className="ml-auto" onClick={() => setCreation(true)}><Plus size={16} />Nouveau bon de livraison</Button>
      </BarreFiltres>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full text-left">
          <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-5 py-3 font-semibold">Bon de livraison</th>
              <th className="px-5 py-3 font-semibold">Date</th>
              <th className="px-5 py-3 font-semibold">Projet et client</th>
              <th className="px-5 py-3 font-semibold">Dalles livrées</th>
              <th className="px-5 py-3 text-right font-semibold">Surface</th>
              <th className="px-5 py-3 font-semibold">Facturation</th>
            </tr>
          </thead>
          <tbody>
            {data?.items.map((b) => (
              <tr key={b.id} onClick={() => setOuvert(b)} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                <td className="whitespace-nowrap px-5 py-3"><div className="font-display font-bold text-marine">{b.numero}</div><div className="mt-0.5 text-[12px] text-attenue"><BadgeEntite entite={b.entite} className="align-middle" />{b.intervention ? " · bon d'intervention" : ""}</div></td>
                <td className="whitespace-nowrap px-5 py-3 font-display text-secondaire">{formatDate(b.dateLivraison)}</td>
                <td className="px-5 py-3"><div className="font-semibold">{b.projet}</div><div className="text-[13px] text-secondaire">{b.client}</div></td>
                <td className="px-5 py-3 font-display text-[13px]">{b.dalles.length === 1 ? b.dalles[0].reference : `${b.dalles.length} dalles : ${b.dalles.map((d) => d.reference.split("-").pop()).join(", ")}`}</td>
                <td className="whitespace-nowrap px-5 py-3 text-right font-display">{formatSurface(b.surface)}</td>
                <td className="px-5 py-3"><Badge ton={b.facture ? "vert" : "neutre"}>{b.facture ? `Facturé · ${b.facture}` : "Non facturé"}</Badge>{!b.signePar && <div className="mt-1 text-[12px] text-orange-texte">À signer</div>}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && (
          <div className="px-6 py-14 text-center">
            <div className="font-display font-bold">Aucun bon de livraison</div>
            <div className="text-secondaire">Modifiez la recherche ou la période.</div>
          </div>
        )}
      </div>
      {data && (
        <div className="mt-3 flex items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{data.total} bon(s) de livraison · un bon de livraison émis ne se modifie pas et ne se supprime pas</span>
          {data.total > PAGE && (
            <span className="flex items-center gap-3">Page {page} sur {pages}
              <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
              <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
            </span>
          )}
        </div>
      )}

      {creation && <CreationBon onClose={() => setCreation(false)} onEmis={(b) => { setCreation(false); charger(); setOuvert(b); }} />}
      {ouvert && (
        <FicheBon bon={ouvert} onClose={() => setOuvert(null)} onChange={(b) => { setOuvert(b); charger(); }} />
      )}
    </div>
  );
}
