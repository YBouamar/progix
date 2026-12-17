"use client";

import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, optionsDepuis, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Plus, Search } from "lucide-react";
import { api } from "@/lib/api";
import { peut, useAuth } from "@/lib/auth";
import { cn, formatDH } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { ChoixVue, useVue } from "@/components/colonnes";
import { SOCIETES, STATUTS_AFFAIRE } from "../commun/libelles";
import { texteErreur } from "../parametres/utilitaires";
import { ColonnesAffaires, suivi } from "./colonnes";
import { EditionAffaire } from "./edition";
import { libelleListe, type LigneAffaire, type ListeAffaires, type OptionsAffaires, type ReferentielsAffaires } from "./types";

/** Affaires : pipeline en colonnes ou en liste, filtres (recherche, commercial, source, statut, société), création. */

export default function AffairesPage() {
  return <Suspense fallback={null}><Affaires /></Suspense>;
}

function Affaires() {
  const router = useRouter();
  const { user } = useAuth();
  const [vue, setVue] = useVue("commercial-affaires");
  const [recherche, setRecherche] = useState("");
  const [q, setQ] = useState("");
  const [commercial, setCommercial] = useState("");
  const [source, setSource] = useState("");
  const [statut, setStatut] = useState("");
  const [entite, setEntite] = useState("");
  const [donnees, setDonnees] = useState<ListeAffaires | null>(null);
  const [options, setOptions] = useState<OptionsAffaires | null>(null);
  const [referentiels, setReferentiels] = useState<ReferentielsAffaires | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
  // Filtres par colonne (décidé le 2026-12-17), sur la liste chargée (1000 affaires au plus), en plus des filtres envoyés à l'API.
  const colonnes = useMemo<ColonneFiltre<LigneAffaire>[]>(() => [
    { cle: "numero", libelle: "Numéro", type: "texte", valeur: (a) => a.code },
    { cle: "client", libelle: "Client", type: "texte", valeur: (a) => a.client },
    { cle: "nomProjet", libelle: "Projet", type: "texte", valeur: (a) => a.projet },
    { cle: "ville", libelle: "Ville", type: "texte", valeur: (a) => a.ville },
    { cle: "technicien", libelle: "Technicien", type: "choix", options: optionsDepuis(donnees?.items, (a) => a.technicienId, (a) => a.technicienNom), valeur: (a) => a.technicienId },
    { cle: "caEstime", libelle: "CA estimé HT", type: "nombre", valeur: (a) => a.caEstime },
    { cle: "dateOffre", libelle: "Date de l'offre", type: "date", valeur: (a) => a.dateOffre },
    { cle: "prochaineAction", libelle: "Prochaine action le", type: "date", valeur: (a) => a.prochaineActionDate },
    { cle: "retard", libelle: "Action en retard", type: "booleen", valeur: (a) => a.actionEnRetard },
    { cle: "modifieLe", libelle: "Modifiée le", type: "date", valeur: (a) => a.modifieLe },
  ], [donnees]);
  const barre = useFiltres(colonnes);
  const lignes = useMemo(() => filtrerLignes(donnees?.items, barre), [donnees, barre]);

  useEffect(() => { const t = setTimeout(() => setQ(recherche.trim()), 300); return () => clearTimeout(t); }, [recherche]);
  useEffect(() => {
    api<OptionsAffaires>("/commercial/affaires/options").then(setOptions).catch(() => undefined);
    api<ReferentielsAffaires>("/commercial/parametres/referentiels").then(setReferentiels).catch(() => undefined);
  }, []);

  // Le statut ne filtre que la liste : les colonnes montrent tout le pipeline.
  const statutEnvoye = vue === "liste" ? statut : "";
  const charger = useCallback(async () => {
    const p = new URLSearchParams();
    if (q) p.set("q", q);
    if (commercial) p.set("commercialId", commercial);
    if (source) p.set("source", source);
    if (statutEnvoye) p.set("statut", statutEnvoye);
    if (entite) p.set("entite", entite);
    try { setDonnees(await api<ListeAffaires>(`/commercial/affaires?${p}`)); setErreur(""); }
    catch (e) { setErreur(texteErreur(e, "Les affaires n'ont pas pu être chargées.")); }
  }, [q, commercial, source, statutEnvoye, entite]);
  useEffect(() => { charger(); }, [charger]);

  const sources = referentiels?.listes.source;
  const deuxSocietes = !user?.entite;
  const filtres = !!(q || commercial || source || statut || entite) || barre.nbActifs > 0;
  const peutCreer = peut(user, "com_affaires", 2);

  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">Affaires</h1>
          <p className="mt-1 text-[13px] text-secondaire">
            {donnees ? `${donnees.total} affaire${donnees.total > 1 ? "s" : ""} · ${formatDH(donnees.caEnCours)} de CA estimé HT en cours` : "Pipeline commercial"}
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          <ChoixVue vue={vue} onChange={setVue} />
          {peutCreer && <Button onClick={() => setCreation(true)}><Plus className="h-4 w-4" aria-hidden />Nouvelle affaire</Button>}
        </div>
      </div>

      <BarreFiltres filtres={barre} className="mt-5 mb-0">
        <div className="relative w-full sm:w-80">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-attenue" aria-hidden />
          <Input type="search" value={recherche} onChange={(e) => setRecherche(e.target.value)} placeholder="Client, projet, ville, numéro, BET, architecte"
            aria-label="Rechercher une affaire" className="pl-9" />
        </div>
        {(options?.commerciaux.length ?? 0) > 0 && (
          <Select value={commercial} onChange={(e) => setCommercial(e.target.value)} aria-label="Commercial" className="w-auto">
            <option value="">Tous les commerciaux</option>
            {options!.commerciaux.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
          </Select>
        )}
        <Select value={source} onChange={(e) => setSource(e.target.value)} aria-label="Source" className="w-auto">
          <option value="">Toutes les sources</option>
          {(sources ?? []).map((s) => <option key={s.code} value={s.code}>{s.libelle}{s.actif ? "" : " (n'est plus proposée)"}</option>)}
        </Select>
        {vue === "liste" && (
          <Select value={statut} onChange={(e) => setStatut(e.target.value)} aria-label="Statut" className="w-auto">
            <option value="">Tous les statuts</option>
            {Object.entries(STATUTS_AFFAIRE).map(([k, s]) => <option key={k} value={k}>{s.label}</option>)}
          </Select>
        )}
        {deuxSocietes && (
          <Select value={entite} onChange={(e) => setEntite(e.target.value)} aria-label="Société" className="w-auto">
            <option value="">Les deux sociétés</option>
            {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
          </Select>
        )}
        {filtres && (
          <Button variant="ghost" size="sm" onClick={() => { setRecherche(""); setQ(""); setCommercial(""); setSource(""); setStatut(""); setEntite(""); }}>
            Effacer la recherche et les choix
          </Button>
        )}
      </BarreFiltres>

      <div className="mt-4">
        {erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>
          : !donnees ? <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>
          : lignes.length === 0 ? (
            <p className="rounded-xl border border-bordure bg-white px-5 py-10 text-center text-[13px] text-secondaire">
              {filtres ? "Aucune affaire ne correspond à ces filtres." : "Aucune affaire pour le moment."}
            </p>
          ) : vue === "colonnes" ? <ColonnesAffaires items={lignes} sources={sources} deuxSocietes={deuxSocietes} /> : (
            <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
              <table className="tableau-cartes w-full min-w-[980px] border-collapse text-sm">
                <thead>
                  <tr className="border-b border-bordure text-left text-[12px] uppercase tracking-wide text-attenue">
                    <th className="px-4 py-3 font-semibold">Numéro</th><th className="px-4 py-3 font-semibold">Client et projet</th>
                    <th className="px-4 py-3 font-semibold">Ville</th><th className="px-4 py-3 font-semibold">Commercial</th>
                    <th className="px-4 py-3 font-semibold">Statut</th><th className="px-4 py-3 text-right font-semibold">CA estimé HT</th>
                    <th className="px-4 py-3 font-semibold">Source</th><th className="px-4 py-3 font-semibold">Suivi</th>
                  </tr>
                </thead>
                <tbody>
                  {lignes.map((a) => {
                    const s = STATUTS_AFFAIRE[a.statut] ?? { label: a.statut, ton: "neutre" as const };
                    const info = suivi(a, sources);
                    return (
                      <tr key={a.id} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond" onClick={() => router.push(`/commercial/affaires/${a.id}`)}>
                        <td className="whitespace-nowrap px-4 py-3">
                          <span className="font-display font-bold text-marine">{a.code}</span>
                          {deuxSocietes && <div className="text-[12px] text-attenue">{SOCIETES[a.entite] ?? a.entite}</div>}
                        </td>
                        <td className="px-4 py-3">
                          <Link href={`/commercial/affaires/${a.id}`} onClick={(ev) => ev.stopPropagation()} className="font-semibold hover:text-marine hover:underline">{a.client}</Link>
                          <div className="text-[12px] text-secondaire">{a.projet}</div>
                        </td>
                        <td className="px-4 py-3 text-secondaire">{a.ville}</td>
                        <td className="px-4 py-3">{a.commercialNom}</td>
                        <td className="px-4 py-3"><Badge ton={s.ton}>{s.label}</Badge></td>
                        <td className="whitespace-nowrap px-4 py-3 text-right font-display font-semibold">{a.caEstime !== null ? formatDH(a.caEstime) : ""}</td>
                        <td className="px-4 py-3 text-secondaire">{libelleListe(sources, a.source)}</td>
                        <td className={cn("px-4 py-3 text-[12px] font-semibold", info.retard ? "text-rouge-texte" : "text-attenue")}>{info.texte}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        {donnees && donnees.total >= 1000 && (
          <p className="mt-3 text-[13px] text-secondaire">Seules les 1000 affaires modifiées le plus récemment s&apos;affichent : affinez la recherche.</p>
        )}
      </div>

      {creation && (
        <EditionAffaire detail={null} options={options} referentiels={referentiels} onFermer={() => setCreation(false)}
          onEnregistre={(id) => { setCreation(false); router.push(`/commercial/affaires/${id}`); }} />
      )}
    </div>
  );
}
