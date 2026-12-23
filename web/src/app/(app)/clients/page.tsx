"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { FileText, Gauge, Link2, ListChecks, Plus, Search, Upload } from "lucide-react";
import Link from "next/link";
import { api, ApiError, type Paged } from "@/lib/api";
import { peutEcrire, useAuth, voitMontants } from "@/lib/auth";
import { cn } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { BarreFiltres, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { AttenteLignes } from "@/components/ui/attente";
import { PartenaireSheet } from "./partenaire-sheet";
import { ImportPartenaires } from "./import";
import { ImportWord } from "./import-word";
import { DemanderInformations, SuiviInformations, type Lien } from "./informations";
import type { Compteur, PartenaireListItem } from "./types";
import { useActualisation } from "@/lib/temps-reel";

const PAGE = 20;

/** Types de partenaire qui peuvent être clients d'un projet : eux seuls ont une fiche 360° (situation financière). */
const TYPES_CLIENT = ["client_final", "entreprise_construction"];

/** Filtres par colonne (décidé le 2026-12-17), appliqués par l'API ; le type reste filtré par les onglets. */
const COLONNES: ColonneFiltre[] = [
  { cle: "nom", libelle: "Nom ou raison sociale", type: "texte" },
  { cle: "identifiant", libelle: "ICE ou CIN", type: "texte" },
  { cle: "nature", libelle: "Catégorie", type: "choix", options: [{ valeur: "morale", libelle: "Personne morale" }, { valeur: "physique", libelle: "Personne physique" }, { valeur: "autre", libelle: "Autre" }] },
  { cle: "ville", libelle: "Ville", type: "texte" },
  { cle: "telephone", libelle: "Téléphone", type: "texte" },
  { cle: "contacts", libelle: "Contacts", type: "nombre" },
];

/** L'adresse peut porter la fiche à ouvrir (recherche globale). */
export default function ClientsPage() {
  return <Suspense fallback={null}><Clients /></Suspense>;
}

function Clients() {
  const { user } = useAuth();
  const router = useRouter();
  const params = useSearchParams();
  const ficheDemandee = params.get("fiche");
  const receptionDemandee = params.get("reception");
  const ecriture = peutEcrire(user, "clients");
  const [compteurs, setCompteurs] = useState<Compteur[]>([]);
  const [type, setType] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<Paged<PartenaireListItem> | null>(null);
  const [erreur, setErreur] = useState("");
  const [fiche, setFiche] = useState<{ id: string | null } | null>(null);
  const [importOuvert, setImport] = useState(false);
  const [importWord, setImportWord] = useState(false);
  // Liens de saisie envoyés aux clients : filtre des fiches à vérifier, suivi, et création.
  const [aVerifier, setAVerifier] = useState(false);
  const [nbAVerifier, setNbAVerifier] = useState(0);
  const [nbATraiter, setNbATraiter] = useState(0);
  const [suivi, setSuivi] = useState<{ reception: string | null } | null>(null);
  const [demande, setDemande] = useState(false);
  const [relecture, setRelecture] = useState(0);
  const allerPremierePage = useCallback(() => setPage(1), []);
  const filtres = useFiltres(COLONNES, allerPremierePage);
  const { versApi } = filtres;

  // Fiche ouverte depuis la recherche globale, puis adresse nettoyée.
  useEffect(() => {
    if (!ficheDemandee) return;
    setFiche({ id: ficheDemandee });
    router.replace("/clients");
  }, [ficheDemandee, router]);

  // Informations reçues ouvertes depuis la cloche.
  useEffect(() => {
    if (!receptionDemandee) return;
    if (ecriture) setSuivi({ reception: receptionDemandee });
    router.replace("/clients");
  }, [receptionDemandee, ecriture, router]);

  useEffect(() => {
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  const charger = useCallback(async () => {
    try {
      const p = versApi(new URLSearchParams({ page: String(page), pageSize: String(PAGE) }));
      if (type) p.set("type", type);
      if (q) p.set("q", q);
      if (aVerifier) p.set("aVerifier", "true");
      const [liste, c] = await Promise.all([
        api<Paged<PartenaireListItem>>(`/partenaires?${p}`),
        api<Compteur[]>("/partenaires/compteurs"),
      ]);
      setData(liste);
      setCompteurs(c);
      setErreur("");
      api<Paged<unknown>>("/partenaires?aVerifier=true&pageSize=1").then((r) => setNbAVerifier(r.total)).catch(() => undefined);
      if (ecriture) api<Lien[]>("/partenaires/informations/liens").then((l) => setNbATraiter(l.filter((x) => x.reception && ["doublon", "propositions"].includes(x.reception.etat)).length)).catch(() => undefined);
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Chargement impossible.");
    }
  }, [page, type, q, aVerifier, ecriture, versApi]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation((s) => s.some((x) => x.startsWith("client:") || x === "type:Contact" || x === "type:ReceptionInformations"), () => { charger(); }, { forcer: true });

  useEffect(() => { charger(); }, [charger]);

  const total = compteurs.reduce((s, c) => s + c.nb, 0);
  const onglets = [{ type: "", label: "Tous", nb: total }, ...compteurs];
  const pages = data ? Math.max(1, Math.ceil(data.total / PAGE)) : 1;

  return (
    <div>
      <BarreFiltres filtres={filtres} className="mb-5">
        <div className="flex flex-wrap gap-1 rounded-xl border border-bordure bg-white p-1 max-md:w-full max-md:flex-nowrap max-md:overflow-x-auto max-md:[scrollbar-width:none] max-md:[&>*]:shrink-0">
          {onglets.map((o) => (
            <button key={o.type} onClick={() => { setType(o.type); setPage(1); }}
              className={cn("flex cursor-pointer items-center gap-2 rounded-lg px-3 py-1.5 text-[13px] font-semibold",
                type === o.type ? "bg-marine text-white" : "text-secondaire hover:bg-neutre-fond")}>
              {o.label}
              <span className={cn("rounded-full px-1.5 font-display text-[12px]", type === o.type ? "bg-white/20" : "bg-neutre-fond")}>{o.nb}</span>
            </button>
          ))}
        </div>
        <div className="relative ml-auto w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
          <Input className="pl-9" placeholder="Nom, ICE, CIN, ville" aria-label="Recherche par nom, ICE, CIN ou ville" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
      </BarreFiltres>
      {(ecriture || nbAVerifier > 0 || aVerifier) && (
        <div className="mb-5 flex flex-wrap items-center gap-2">
          {(nbAVerifier > 0 || aVerifier) && (
            <Button variant={aVerifier ? "default" : "outline"} aria-pressed={aVerifier} onClick={() => { setAVerifier(!aVerifier); setPage(1); }}>
              <ListChecks size={16} />À vérifier<span className={cn("rounded-full px-1.5 font-display text-[12px]", aVerifier ? "bg-white/20" : "bg-orange-fond text-orange-texte")}>{nbAVerifier}</span>
            </Button>
          )}
          {ecriture && (
            <>
              <Button variant="outline" onClick={() => setSuivi({ reception: null })}><Link2 size={16} />Liens de saisie
                {nbATraiter > 0 && <span className="rounded-full bg-orange-fond px-1.5 font-display text-[12px] text-orange-texte" title="Informations reçues à traiter">{nbATraiter}</span>}</Button>
              <span className="md:ml-auto" />
              <Button variant="outline" onClick={() => setImport(true)}><Upload size={16} />Importer Excel</Button>
              <Button variant="outline" onClick={() => setImportWord(true)}><FileText size={16} />Importer une fiche Word</Button>
              <Button variant="outline" onClick={() => setDemande(true)}><Link2 size={16} />Demander les informations</Button>
              <Button onClick={() => setFiche({ id: null })}><Plus size={16} />Nouveau</Button>
            </>
          )}
        </div>
      )}

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full text-left">
          <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-5 py-3 font-semibold">Nom ou raison sociale</th>
              <th className="px-5 py-3 font-semibold">Type</th>
              <th className="px-5 py-3 font-semibold">Catégorie</th>
              <th className="px-5 py-3 font-semibold">Ville</th>
              <th className="px-5 py-3 font-semibold">Téléphone</th>
              <th className="px-5 py-3 text-right font-semibold">Contacts</th>
              {voitMontants(user) && <th className="w-32" aria-label="Fiche 360°" />}
            </tr>
          </thead>
          <tbody>
            {data?.items.map((r) => (
              <tr key={r.id} onClick={() => setFiche({ id: r.id })}
                className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                <td className="px-5 py-3">
                  <div className="break-words font-semibold">{r.nom}{r.aVerifier && <Badge ton="orange" className="ml-2">À vérifier</Badge>}</div>
                  <div className="font-display text-[12px] text-attenue">
                    {r.identifiant ? `${r.nature === "physique" ? "CIN" : "ICE"} ${r.identifiant}` : r.nature === "autre" ? "" : "Identifiant non renseigné"}
                  </div>
                </td>
                <td className="px-5 py-3">
                  <Badge ton={r.type === "client_final" ? "violet" : "neutre"}>{r.typeLabel}</Badge>
                  {r.exonereTva && <Badge ton="orange" className="ml-1.5">Exonéré de TVA</Badge>}
                  {r.entiteGroupe && <Badge ton="vert" className="ml-1.5">Société du groupe</Badge>}
                </td>
                <td className="px-5 py-3 text-secondaire">{r.nature === "morale" ? "Personne morale" : r.nature === "physique" ? "Personne physique" : "Autre"}</td>
                <td className="px-5 py-3 text-secondaire">{r.ville}</td>
                <td className="px-5 py-3 font-display text-secondaire">{r.telephone}</td>
                <td className="px-5 py-3 text-right font-display">{r.nbContacts}</td>
                {voitMontants(user) && (
                  <td className="px-3 py-3 text-right">
                    {/* Pas de situation financière pour un partenaire non client (bureau d'études, laboratoire, sous-traitant...). */}
                    {TYPES_CLIENT.includes(r.type) && <Link href={`/clients/${r.id}`} onClick={(e) => e.stopPropagation()} title="Situation du client : projets, paiements, impayés"
                      className="inline-flex items-center gap-1.5 whitespace-nowrap rounded-lg px-2 py-1 text-[13px] font-semibold text-marine hover:bg-marine/5">
                      <Gauge size={14} aria-hidden />Fiche 360°
                    </Link>}
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && (
          <div className="px-6 py-14 text-center">
            <div className="font-display font-bold">Aucun partenaire ne correspond</div>
            <div className="text-secondaire">Modifiez la recherche ou le type sélectionné.</div>
          </div>
        )}
        {!data && !erreur && <AttenteLignes />}
      </div>

      {data && data.total > PAGE && (
        <div className="mt-4 flex items-center justify-end gap-3 text-[13px] text-secondaire">
          <span>Page {page} sur {pages} · {data.total} résultats</span>
          <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
          <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
        </div>
      )}

      {importOuvert && <ImportPartenaires onClose={() => setImport(false)} onImporte={charger} />}
      {suivi && <SuiviInformations key={suivi.reception ?? "liste"} receptionInitiale={suivi.reception} relecture={relecture} onClose={() => { setSuivi(null); charger(); }} onDemander={() => setDemande(true)} onOuvrirFiche={(id) => setFiche({ id })} />}
      {demande && <DemanderInformations onClose={() => setDemande(false)} onCree={() => setRelecture((n) => n + 1)} />}
      {importWord && <ImportWord types={compteurs} onClose={() => setImportWord(false)} onImporte={() => { setImportWord(false); charger(); }} />}

      {fiche && (
        <PartenaireSheet id={fiche.id} ecriture={ecriture} types={compteurs}
          onClose={() => setFiche(null)} onSaved={() => { setFiche(null); charger(); }} />
      )}
    </div>
  );
}
