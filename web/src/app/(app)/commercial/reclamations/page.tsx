"use client";

import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, optionsDepuis, OPTIONS_SOCIETES, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Plus, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ETAPES_RECLAMATION, SOCIETES } from "../commun/libelles";
import { NouvelleReclamation, texteDuree } from "./nouvelle";

type Ligne = {
  id: string; numero: string; entite: string; dateReception: string; client: string; projet: string | null; ville: string | null;
  natureProduits: string[]; natureServices: string[]; natureAutre: string | null;
  etape: string; serviceCode: string | null; responsableNom: string | null; delai: string; echeance: string | null; horsDelai: boolean;
  nombreRelances: number; clotureeLe: string | null;
};
type Liste = {
  peutSaisir: boolean;
  indicateurs: { ouvertes: number; horsDelai: number; clotureesAnnee: number; verifiees: number; efficaces: number; delaiMoyenHeures: number | null };
  items: Ligne[];
};
type Referentiels = {
  listes: Record<string, { code: string; libelle: string }[]>;
  services: { code: string; libelle: string }[];
};

const FILTRES = [
  { code: "", label: "En cours" },
  { code: "retard", label: "Hors délai" },
  { code: "traitement", label: "Traitement" },
  { code: "verification", label: "Vérification" },
  { code: "analyse", label: "Analyse" },
  { code: "cloturee", label: "Clôturées" },
] as const;

function Indicateur({ label, valeur, detail, alerte }: { label: string; valeur: string; detail?: string; alerte?: boolean }) {
  return (
    <div className="rounded-xl border border-bordure bg-white p-4">
      <p className="text-[12px] font-semibold uppercase tracking-wide text-attenue">{label}</p>
      <p className={cn("mt-1 font-display text-2xl font-bold", alerte && "text-rouge-texte")}>{valeur}</p>
      {detail && <p className="mt-0.5 text-[12px] text-secondaire">{detail}</p>}
    </div>
  );
}

/** Réclamations : indicateurs, filtres par étape ou retard, recherche, et saisie d'une nouvelle réclamation. */

export default function ReclamationsPage() {
  return <Suspense fallback={null}><Reclamations /></Suspense>;
}

function Reclamations() {
  const router = useRouter();
  const [filtre, setFiltre] = useState<string>("");
  const [recherche, setRecherche] = useState("");
  const [q, setQ] = useState("");
  const [vue, setVue] = useState<Liste | null>(null);
  const [ref, setRef] = useState<Referentiels | null>(null);
  const [erreur, setErreur] = useState("");
  const [nouvelle, setNouvelle] = useState(false);
  // Filtres par colonne (décidé le 2026-12-17), sur la liste chargée, en plus de l'étape et de la recherche.
  const colonnes = useMemo<ColonneFiltre<Ligne>[]>(() => [
    { cle: "numero", libelle: "Numéro", type: "texte", valeur: (r) => r.numero },
    { cle: "societe", libelle: "Société", type: "choix", options: OPTIONS_SOCIETES, valeur: (r) => r.entite },
    { cle: "recueLe", libelle: "Reçue le", type: "date", valeur: (r) => r.dateReception },
    { cle: "client", libelle: "Client", type: "texte", valeur: (r) => r.client },
    { cle: "nomProjet", libelle: "Projet", type: "texte", valeur: (r) => r.projet },
    { cle: "service", libelle: "Service", type: "choix", options: (ref?.services ?? []).map((s) => ({ valeur: s.code, libelle: s.libelle })), valeur: (r) => r.serviceCode },
    { cle: "responsable", libelle: "Responsable", type: "choix", options: optionsDepuis(vue?.items, (r) => r.responsableNom), valeur: (r) => r.responsableNom },
    { cle: "relances", libelle: "Relances", type: "nombre", valeur: (r) => r.nombreRelances },
    { cle: "clotureeLe", libelle: "Clôturée le", type: "date", valeur: (r) => r.clotureeLe },
  ], [vue, ref]);
  const barre = useFiltres(colonnes);
  const lignes = useMemo(() => filtrerLignes(vue?.items, barre), [vue, barre]);

  // Recherche différée : un appel par pause de frappe.
  useEffect(() => { const t = setTimeout(() => setQ(recherche.trim()), 300); return () => clearTimeout(t); }, [recherche]);

  const charger = useCallback(async () => {
    const p = new URLSearchParams();
    if (filtre === "retard") p.set("retard", "true"); else if (filtre) p.set("etape", filtre);
    if (q) p.set("q", q);
    try { setVue(await api<Liste>(`/commercial/reclamations?${p}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Les réclamations n'ont pas pu être chargées."); }
  }, [filtre, q]);
  useEffect(() => { charger(); }, [charger]);
  useEffect(() => { api<Referentiels>("/commercial/parametres/referentiels").then(setRef).catch(() => undefined); }, []);

  const service = (code: string | null) => ref?.services.find((s) => s.code === code)?.libelle ?? code ?? "";
  const nature = (r: Ligne) => {
    const libelle = (type: string, code: string) => ref?.listes[type]?.find((l) => l.code === code)?.libelle ?? code;
    return [...r.natureServices.map((c) => libelle("nature_service", c)), ...r.natureProduits.map((c) => libelle("produit", c)), r.natureAutre].filter(Boolean).join(", ");
  };
  const delai = (r: Ligne) => {
    if (r.etape === "cloturee") return { texte: `Clôturée le ${formatDate(r.clotureeLe)}`, retard: false };
    if (r.etape !== "traitement" || !r.echeance) return { texte: "", retard: false };
    const h = (new Date(r.echeance).getTime() - Date.now()) / 3_600_000;
    return h < 0 ? { texte: `Hors délai de ${texteDuree(h)}`, retard: true } : { texte: `Reste ${texteDuree(h)}`, retard: false };
  };

  const i = vue?.indicateurs;
  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">Réclamations</h1>
          <p className="mt-1 text-[13px] text-secondaire">Identification, traitement, vérification et analyse par la Qualité.</p>
        </div>
        {vue?.peutSaisir && <Button onClick={() => setNouvelle(true)}><Plus className="h-4 w-4" aria-hidden />Nouvelle réclamation</Button>}
      </div>

      {i && (
        <div className="mt-5 grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
          <Indicateur label="Réclamations ouvertes" valeur={String(i.ouvertes)} />
          <Indicateur label="Hors délai de traitement" valeur={String(i.horsDelai)} alerte={i.horsDelai > 0} detail={i.horsDelai ? "escaladées au directeur commercial" : "aucune"} />
          <Indicateur label="Délai moyen de traitement" valeur={i.delaiMoyenHeures === null ? "-" : texteDuree(i.delaiMoyenHeures)} detail={`${i.clotureesAnnee} clôturées en ${new Date().getFullYear()}`} />
          <Indicateur label="Traitements efficaces" valeur={i.verifiees ? `${Math.round((100 * i.efficaces) / i.verifiees)} %` : "-"} detail={`${i.efficaces} sur ${i.verifiees} vérifiés par la Qualité`} />
        </div>
      )}

      <BarreFiltres filtres={barre} className="mt-5 mb-0">
        <div role="group" aria-label="Filtrer par étape" className="flex flex-wrap gap-2">
          {FILTRES.map((f) => (
            <button key={f.code} type="button" aria-pressed={filtre === f.code} onClick={() => setFiltre(f.code)}
              className={cn("cursor-pointer rounded-full px-3.5 py-1.5 text-[13px] font-semibold",
                filtre === f.code ? "bg-marine text-white" : "border border-bordure-forte bg-white text-texte hover:bg-fond")}>
              {f.label}{f.code === "retard" && i ? ` · ${i.horsDelai}` : ""}
            </button>
          ))}
        </div>
        <div className="relative ml-auto w-full sm:w-72">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-attenue" aria-hidden />
          <Input value={recherche} onChange={(e) => setRecherche(e.target.value)} placeholder="Numéro, client, projet ou description" aria-label="Rechercher une réclamation" className="pl-9" />
        </div>
      </BarreFiltres>

      <div className="mt-4">
        {erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>
          : !vue ? <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>
          : lignes.length === 0 ? <p className="rounded-xl border border-bordure bg-white px-5 py-10 text-center text-[13px] text-secondaire">Aucune réclamation dans cette vue.</p>
          : (
            <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
              <table className="w-full min-w-[860px] border-collapse text-sm">
                <thead>
                  <tr className="border-b border-bordure text-left text-[12px] uppercase tracking-wide text-attenue">
                    <th className="px-4 py-3 font-semibold">Numéro</th><th className="px-4 py-3 font-semibold">Reçue le</th><th className="px-4 py-3 font-semibold">Client</th>
                    <th className="px-4 py-3 font-semibold">Nature</th><th className="px-4 py-3 font-semibold">Service et responsable</th>
                    <th className="px-4 py-3 font-semibold">Étape</th><th className="px-4 py-3 font-semibold">Délai</th>
                  </tr>
                </thead>
                <tbody>
                  {lignes.map((r) => {
                    const d = delai(r);
                    const e = ETAPES_RECLAMATION[r.etape] ?? { label: r.etape, ton: "neutre" as const };
                    return (
                      <tr key={r.id} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond" onClick={() => router.push(`/commercial/reclamations/${r.id}`)}>
                        <td className="px-4 py-3">
                          <Link href={`/commercial/reclamations/${r.id}`} onClick={(ev) => ev.stopPropagation()} className="font-semibold text-marine hover:underline">{r.numero}</Link>
                          <div className="text-[12px] text-attenue">{SOCIETES[r.entite] ?? r.entite}</div>
                        </td>
                        <td className="px-4 py-3 text-secondaire">{formatDate(r.dateReception)}</td>
                        <td className="px-4 py-3 font-semibold">{r.client}{r.projet && <div className="text-[12px] font-normal text-secondaire">{r.projet}</div>}</td>
                        <td className="max-w-[240px] truncate px-4 py-3" title={nature(r)}>{nature(r)}</td>
                        <td className="px-4 py-3">{r.responsableNom}<div className="text-[12px] text-secondaire">{service(r.serviceCode)}</div></td>
                        <td className="px-4 py-3">
                          <Badge ton={e.ton}>{e.label}</Badge>
                          {r.nombreRelances > 0 && <div className="mt-1 text-[12px] text-secondaire">{r.nombreRelances} relance{r.nombreRelances > 1 ? "s" : ""}</div>}
                        </td>
                        <td className={cn("px-4 py-3 text-[12px] font-semibold", d.retard ? "text-rouge-texte" : "text-secondaire")}>{d.texte}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
      </div>

      <NouvelleReclamation ouvert={nouvelle} onFermer={() => setNouvelle(false)} onCree={(id) => { setNouvelle(false); router.push(`/commercial/reclamations/${id}`); }} />
    </div>
  );
}
