"use client";

import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { Plus, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate, formatDH } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { useActualisation } from "@/lib/temps-reel";
import { BadgeEntite } from "@/components/badge-entite";
import { CreationFacture, type Facture, FicheFacture, NumeroFacture, NumeroSans, TON } from "./facture";

type AvoirListe = { id: string; numero: string; sansNumero: boolean; referenceInterne: string | null; numerotationManuelle: boolean; factureSansNumero: boolean; entite: string; dateAvoir: string; motif: string; total: boolean; totalTTC: number; annule: boolean; factureId: string; factureNumero: string; projet: string; client: string };

type Liste = {
  indicateurs: { facture: number; encaisse: number; reste: number; retard: number };
  compteurs: { statut: string; label: string; nb: number }[]; items: Facture[]; total: number;
};

const PAGE = 20;
const ANNEE = new Date().getFullYear();
const ENTITES: Record<string, string> = { APT: "Africa PT / MK4", BBR: "BECOMAR" };

const OPTIONS_ENTITES = Object.entries(ENTITES).map(([valeur, libelle]) => ({ valeur, libelle }));
/** Filtres par colonne (décidé le 2026-12-17) : les factures sont filtrées par l'API, les avoirs (chargés en entier) sur l'écran. */
const COLONNES_FACTURES: ColonneFiltre[] = [
  { cle: "entite", libelle: "Société", type: "choix", options: OPTIONS_ENTITES },
  { cle: "numero", libelle: "Numéro", type: "texte" },
  { cle: "dateFacture", libelle: "Émise le", type: "date" },
  { cle: "echeance", libelle: "Échéance", type: "date" },
  { cle: "projet", libelle: "Projet", type: "texte" },
  { cle: "client", libelle: "Client", type: "texte" },
  { cle: "origine", libelle: "Origine", type: "texte" },
  { cle: "montant", libelle: "Montant TTC", type: "nombre" },
  { cle: "regle", libelle: "Réglé", type: "nombre" },
  { cle: "reste", libelle: "Reste", type: "nombre" },
];
const COLONNES_AVOIRS: ColonneFiltre<AvoirListe>[] = [
  { cle: "entite", libelle: "Société", type: "choix", options: OPTIONS_ENTITES, valeur: (a) => a.entite },
  { cle: "numero", libelle: "Numéro", type: "texte", valeur: (a) => a.numero },
  { cle: "dateAvoir", libelle: "Date", type: "date", valeur: (a) => a.dateAvoir },
  { cle: "facture", libelle: "Facture", type: "texte", valeur: (a) => a.factureNumero },
  { cle: "projet", libelle: "Projet", type: "texte", valeur: (a) => a.projet },
  { cle: "client", libelle: "Client", type: "texte", valeur: (a) => a.client },
  { cle: "motif", libelle: "Motif", type: "texte", valeur: (a) => a.motif },
  { cle: "montant", libelle: "Montant TTC", type: "nombre", valeur: (a) => a.totalTTC },
  { cle: "annule", libelle: "Annulé", type: "booleen", valeur: (a) => a.annule },
];

/** L'adresse porte les filtres par colonne. */
export default function FacturationPage() {
  return <Suspense fallback={null}><Facturation /></Suspense>;
}

function Facturation() {
  const [statut, setStatut] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [annee, setAnnee] = useState(String(ANNEE));
  const [page, setPage] = useState(1);
  const [data, setData] = useState<Liste | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
  const [ouverte, setOuverte] = useState<Facture | null>(null);
  const [avoirs, setAvoirs] = useState<AvoirListe[] | null>(null);
  const vueAvoirs = statut === "avoirs";
  const allerPremierePage = useCallback(() => setPage(1), []);
  const filtresFactures = useFiltres(COLONNES_FACTURES, allerPremierePage);
  const filtresAvoirs = useFiltres(COLONNES_AVOIRS);
  const { versApi } = filtresFactures;
  const avoirsVus = useMemo(() => filtrerLignes(avoirs, filtresAvoirs), [avoirs, filtresAvoirs]);

  useEffect(() => { const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300); return () => clearTimeout(t); }, [saisie]);

  const charger = useCallback(() => {
    const p = versApi(new URLSearchParams({ page: String(page), pageSize: String(PAGE) }));
    if (statut && statut !== "avoirs") p.set("statut", statut);
    if (statut === "avoirs") {
      const pa = new URLSearchParams(); if (q) pa.set("q", q); if (annee) pa.set("annee", annee);
      api<AvoirListe[]>(`/avoirs?${pa}`).then(setAvoirs).catch(() => setAvoirs([]));
    }
    if (q) p.set("q", q);
    if (annee) p.set("annee", annee);
    api<Liste>(`/factures?${p}`).then((r) => { setData(r); setErreur(""); }).catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [page, statut, q, annee, versApi]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation(["type:Facture", "type:LigneFacture", "type:Avoir", "type:Encaissement", "type:Contrat", "type:Courrier", "type:BonLivraison"], () => { charger(); }, { forcer: true });
  useEffect(() => { charger(); }, [charger]);

  const ouvrir = (id: string) => api<Facture>(`/factures/${id}`).then(setOuverte).catch(() => undefined);
  const k = data?.indicateurs;
  const onglets = [{ statut: "", label: "Toutes", nb: (data?.compteurs ?? []).reduce((s, c) => s + c.nb, 0) }, ...(data?.compteurs ?? [])];
  const pages = data ? Math.max(1, Math.ceil(data.total / PAGE)) : 1;

  return (
    <div>
      <div className="mb-5 grid grid-cols-2 gap-2 sm:gap-4 xl:grid-cols-4">
        {([[`Facturé${annee ? ` en ${annee}` : ""}, TTC`, k?.facture, ""], ["Encaissé", k?.encaisse, "text-vert-texte"], ["Reste à encaisser", k?.reste, ""], ["Dont en retard", k?.retard, "text-rouge-texte"]] as [string, number | undefined, string][]).map(([label, v, c]) => (
          <div key={label} className="rounded-xl border border-bordure bg-white p-3 sm:p-5">
            <div className="text-[13px] text-secondaire">{label}</div>
            <div className={cn("mt-1 font-display text-xl font-bold", c)}>{v === undefined ? "" : formatDH(v)}</div>
          </div>
        ))}
      </div>

      <div className="bande mb-4 flex flex-wrap items-center gap-2">
        {onglets.map((o) => (
          <button key={o.statut} aria-pressed={statut === o.statut} onClick={() => { setStatut(o.statut); setPage(1); }}
            className={cn("flex cursor-pointer items-center gap-2 rounded-full border px-3.5 py-1.5 text-[13px] font-semibold", statut === o.statut ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            {o.label}<span className={cn("font-display text-[12px]", statut === o.statut ? "text-white/80" : "text-attenue")}>{o.nb}</span>
          </button>
        ))}
        <button aria-pressed={vueAvoirs} onClick={() => { setStatut("avoirs"); setPage(1); }}
          className={cn("cursor-pointer rounded-full border px-3.5 py-1.5 text-[13px] font-semibold", vueAvoirs ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>Avoirs</button>
        <Button className="ml-auto max-md:fixed max-md:bottom-[calc(72px+max(env(safe-area-inset-bottom),8px))] max-md:right-4 max-md:z-20 max-md:h-12 max-md:rounded-full max-md:px-5 max-md:shadow-lg" onClick={() => setCreation(true)}><Plus size={16} />Nouvelle facture</Button>
      </div>
      <BarreFiltres filtres={vueAvoirs ? filtresAvoirs : filtresFactures} className="mb-5">
        <div className="relative w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
          <Input className="pl-9" placeholder="Numéro, projet ou client" aria-label="Recherche par numéro, projet ou client" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        <Select className="w-auto" aria-label="Période" value={annee} onChange={(e) => { setAnnee(e.target.value); setPage(1); }}>
          <option value={ANNEE}>Période : {ANNEE}</option><option value={ANNEE - 1}>{ANNEE - 1}</option><option value="">Toutes</option>
        </Select>
      </BarreFiltres>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {vueAvoirs && (
        <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
          <table className="tableau-cartes w-full text-left">
            <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
              <tr><th className="px-5 py-3 font-semibold">Avoir</th><th className="px-5 py-3 font-semibold">Date</th><th className="px-5 py-3 font-semibold">Facture</th>
                <th className="px-5 py-3 font-semibold">Projet et client</th><th className="px-5 py-3 font-semibold">Motif</th><th className="px-5 py-3 text-right font-semibold">Montant TTC</th></tr>
            </thead>
            <tbody>
              {avoirsVus.map((a) => (
                <tr key={a.id} onClick={() => ouvrir(a.factureId)} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                  <td className="whitespace-nowrap px-5 py-3">
                    {a.sansNumero ? <NumeroSans reference={a.numero} saisir={a.numerotationManuelle && !a.annule} onSaisir={() => ouvrir(a.factureId)} /> : <div className="font-display font-bold text-marine">{a.numero}</div>}
                    <div className="mt-0.5"><BadgeEntite entite={a.entite} className="" /></div>
                  </td>
                  <td className="whitespace-nowrap px-5 py-3 font-display">{formatDate(a.dateAvoir)}</td>
                  <td className="whitespace-nowrap px-5 py-3"><div className="font-display">{a.factureSansNumero ? `Sans numéro · ${a.factureNumero}` : a.factureNumero}</div><div className="text-[12px] text-secondaire">{a.total ? "Avoir total" : "Avoir partiel"}{a.annule ? " · annulé" : ""}</div></td>
                  <td className="px-5 py-3"><div className="font-semibold">{a.projet}</div><div className="text-[13px] text-secondaire">{a.client}</div></td>
                  <td className="px-5 py-3 text-[13px] text-secondaire">{a.motif}</td>
                  <td className={cn("whitespace-nowrap px-5 py-3 text-right font-display font-bold", a.annule && "text-attenue line-through")}>{formatDH(-a.totalTTC)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {avoirs && avoirsVus.length === 0 && <div className="px-6 py-14 text-center"><div className="font-display font-bold">Aucun avoir</div></div>}
        </div>
      )}
      <div className={cn("overflow-x-auto rounded-xl border border-bordure bg-white", vueAvoirs && "hidden")}>
        <table className="tableau-cartes w-full text-left">
          <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-5 py-3 font-semibold">Document</th>
              <th className="px-5 py-3 font-semibold">Émise le, échéance</th>
              <th className="px-5 py-3 font-semibold">Projet et client</th>
              <th className="px-5 py-3 font-semibold">Origine</th>
              <th className="px-5 py-3 text-right font-semibold">Montant TTC</th>
              <th className="px-5 py-3 text-right font-semibold">Réglé</th>
              <th className="px-5 py-3 font-semibold">Paiement</th>
            </tr>
          </thead>
          <tbody>
            {data?.items.map((f) => (
              <tr key={f.id} onClick={() => ouvrir(f.id)} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                <td className="whitespace-nowrap px-5 py-3"><NumeroFacture f={f} onSaisir={() => ouvrir(f.id)} /><div className="mt-0.5"><BadgeEntite entite={f.entite} className="" /></div></td>
                <td className="whitespace-nowrap px-5 py-3">
                  <div className="font-display">{formatDate(f.dateFacture)}</div>
                  <div className={cn("text-[12px]", f.statut === "retard" ? "font-semibold text-rouge-texte" : "text-secondaire")}>{f.statut === "retard" ? "Échue le" : "Échéance"} {formatDate(f.echeance)}</div>
                </td>
                <td className="px-5 py-3"><div className="font-semibold">{f.projet}</div><div className="text-[13px] text-secondaire">{f.client}</div></td>
                <td className="px-5 py-3 text-[13px] text-secondaire">{f.origine}</td>
                <td className="whitespace-nowrap px-5 py-3 text-right font-display font-bold">{formatDH(f.totalTTC)}{f.avoirsTTC > 0 && <div className="text-[12px] font-normal text-violet-texte">Avoirs {formatDH(-f.avoirsTTC)}</div>}</td>
                <td className="whitespace-nowrap px-5 py-3 text-right font-display">{formatDH(f.regle)}</td>
                <td className="px-5 py-3"><Badge ton={TON[f.statut] ?? "neutre"}>{f.statutLabel}</Badge></td>
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && (
          <div className="px-6 py-14 text-center"><div className="font-display font-bold">Aucune facture</div><div className="text-secondaire">Modifiez la recherche, la période ou le statut.</div></div>
        )}
      </div>
      {data && !vueAvoirs && (
        <div className="mt-3 flex items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{data.total} document(s) · une facture émise ne se modifie pas : une erreur se corrige par un avoir</span>
          {data.total > PAGE && (
            <span className="flex items-center gap-3">Page {page} sur {pages}
              <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
              <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
            </span>
          )}
        </div>
      )}

      {creation && <CreationFacture onClose={() => setCreation(false)} onEmise={(f) => { setCreation(false); charger(); setOuverte(f); }} />}
      {ouverte && (
        <FicheFacture facture={ouverte} onClose={() => setOuverte(null)} onChange={(f) => { setOuverte(f); charger(); }} />
      )}
    </div>
  );
}
