"use client";

import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, optionsDepuis, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { AlarmClock, Plus, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { useActivites } from "@/lib/activites";
import { cn, formatDate, formatDH, formatSurface } from "@/lib/utils";
import { useThemesEntite } from "@/lib/themes-entite";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { BadgeEntite } from "@/components/badge-entite";
import { BadgeActivite } from "@/components/badge-activite";
import { STATUTS, jours, type Demande } from "./types";

type Liste = {
  indicateurs: { dureeMoyenneJours: number | null; decidees: number; enAttente: number; enRetard: number; seuil: number; mois: number };
  droits: { creer: boolean; decider: boolean };
  items: Demande[];
};

const FILTRES = [
  { code: "en_attente", label: "En attente" },
  { code: "retard", label: "En retard" },
  { code: "validee", label: "Validées" },
  { code: "annulee", label: "Annulées" },
  { code: "", label: "Toutes" },
] as const;

function Indicateur({ label, valeur, detail, alerte }: { label: string; valeur: string; detail?: string; alerte?: boolean }) {
  return (
    <div className={cn("rounded-xl border bg-white p-4", alerte ? "border-rouge-vif/40" : "border-bordure")}>
      <p className="text-[12px] font-semibold uppercase tracking-wide text-attenue">{label}</p>
      <p className={cn("mt-1 font-display text-2xl font-bold", alerte && "text-rouge-texte")}>{valeur}</p>
      {detail && <p className="mt-0.5 text-[12px] text-secondaire">{detail}</p>}
    </div>
  );
}

/** Attente ou délai de réponse d'une demande, en clair. */
function Delai({ d }: { d: Demande }) {
  if (d.statut !== "en_attente") return <span className="text-secondaire">Répondu en {jours(d.delaiReponseJours)}</span>;
  return (
    <span className={cn("inline-flex items-center gap-1 font-semibold", d.enRetard ? "text-rouge-texte" : "text-secondaire")}>
      {d.enRetard && <AlarmClock className="h-3.5 w-3.5" aria-hidden />}
      {d.joursAttente === 0 ? "Depuis aujourd'hui" : `Depuis ${d.joursAttente} j`}{d.enRetard ? " · en retard" : ""}
    </span>
  );
}

/**
 * Demandes de devis : le commercial les crée et suit les siennes ; le chef de projet les valide ou les annule.
 * Indicateurs : durée moyenne de réponse sur 6 mois, demandes en attente et en retard (seuil réglé par le chef de projet).
 */

export default function DemandesDevisPage() {
  return <Suspense fallback={null}><DemandesDevis /></Suspense>;
}

function DemandesDevis() {
  const router = useRouter();
  const { user } = useAuth();
  const activites = useActivites();
  const { lisere } = useThemesEntite();
  const [filtre, setFiltre] = useState<string>("en_attente");
  const [entite, setEntite] = useState("");
  const [recherche, setRecherche] = useState("");
  const [q, setQ] = useState("");
  const [vue, setVue] = useState<Liste | null>(null);
  const [erreur, setErreur] = useState("");
  // Filtres par colonne (décidé le 2026-12-17) : la liste arrive en entier, elle se filtre sur l'écran.
  const colonnes = useMemo<ColonneFiltre<Demande>[]>(() => [
    { cle: "code", libelle: "Demande", type: "texte", valeur: (d) => d.code },
    { cle: "creeLe", libelle: "Créée le", type: "date", valeur: (d) => d.creeLe },
    { cle: "client", libelle: "Client", type: "texte", valeur: (d) => d.client },
    { cle: "libelle", libelle: "Projet", type: "texte", valeur: (d) => d.libelle },
    { cle: "ville", libelle: "Ville", type: "texte", valeur: (d) => d.ville },
    { cle: "type", libelle: "Type de construction", type: "choix", options: optionsDepuis(vue?.items, (d) => d.typeConstruction, (d) => d.typeLibelle), valeur: (d) => d.typeConstruction },
    { cle: "prestation", libelle: "Prestations", type: "choix", options: activites.map((a) => ({ valeur: a.code, libelle: a.libelle })), valeur: (d) => d.activites.map((a) => a.code) },
    { cle: "surface", libelle: "Surface (m²)", type: "nombre", valeur: (d) => d.surface },
    { cle: "estimation", libelle: "Estimation HT", type: "nombre", valeur: (d) => d.estimationHT },
    { cle: "commercial", libelle: "Commercial", type: "choix", options: optionsDepuis(vue?.items, (d) => d.commercialId, (d) => d.commercialNom), valeur: (d) => d.commercialId },
    { cle: "attente", libelle: "Jours d'attente", type: "nombre", valeur: (d) => d.joursAttente },
    { cle: "retard", libelle: "En retard", type: "booleen", valeur: (d) => d.enRetard },
  ], [vue, activites]);
  const filtres = useFiltres(colonnes);
  const lignes = useMemo(() => filtrerLignes(vue?.items, filtres), [vue, filtres]);

  useEffect(() => { const t = setTimeout(() => setQ(recherche.trim()), 300); return () => clearTimeout(t); }, [recherche]);

  const charger = useCallback(async () => {
    const p = new URLSearchParams();
    if (filtre === "retard") p.set("enRetard", "true"); else if (filtre) p.set("statut", filtre);
    if (entite) p.set("entite", entite);
    if (q) p.set("q", q);
    try { setVue(await api<Liste>(`/commercial/demandes-devis?${p}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Les demandes de devis n'ont pas pu être chargées."); }
  }, [filtre, entite, q]);
  useEffect(() => { charger(); }, [charger]);

  const i = vue?.indicateurs;
  const ouvrir = (d: Demande) => router.push(`/demandes-devis/${d.id}`);
  return (
    <div>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-bold">Demandes de devis</h1>
          <p className="mt-1 max-w-3xl text-[13px] text-secondaire">
            {vue?.droits.decider
              ? "Validez une demande pour créer le projet, affecter ses ingénieurs et ouvrir le devis brouillon ; annulez-la avec un motif."
              : "Vos demandes au chef de projet : type de construction, surface, prestations et plans du client. Vous êtes averti de sa décision."}
          </p>
        </div>
        {vue?.droits.creer && <Button onClick={() => router.push("/demandes-devis/nouvelle")}><Plus className="h-4 w-4" aria-hidden />Nouvelle demande</Button>}
      </div>

      {i && (
        <div className="mt-5 grid grid-cols-2 gap-3 sm:gap-4 xl:grid-cols-4">
          <Indicateur label="Durée moyenne de réponse" valeur={jours(i.dureeMoyenneJours)}
            detail={i.decidees ? `${i.decidees} demande${i.decidees > 1 ? "s" : ""} décidée${i.decidees > 1 ? "s" : ""} sur ${i.mois} mois` : `aucune décision sur ${i.mois} mois`} />
          <Indicateur label="En attente" valeur={String(i.enAttente)} detail="à valider ou annuler" />
          <Indicateur label="En retard" valeur={String(i.enRetard)} alerte={i.enRetard > 0} detail={`en attente depuis plus de ${i.seuil} jour${i.seuil > 1 ? "s" : ""}`} />
          <Indicateur label="Seuil d'alerte" valeur={`${i.seuil} j`} detail={vue?.droits.decider ? "réglable dans Paramétrage › Projets et devis" : "réglé par le chef de projet"} />
        </div>
      )}

      <BarreFiltres filtres={filtres} className="mt-5 mb-0">
        <div role="group" aria-label="Filtrer par statut" className="flex flex-wrap gap-2">
          {FILTRES.map((f) => (
            <button key={f.code} type="button" aria-pressed={filtre === f.code} onClick={() => setFiltre(f.code)}
              className={cn("cursor-pointer rounded-full px-3.5 py-1.5 text-[13px] font-semibold",
                filtre === f.code ? "bg-marine text-white" : "border border-bordure-forte bg-white text-texte hover:bg-fond")}>
              {f.label}{f.code === "retard" && i ? ` · ${i.enRetard}` : f.code === "en_attente" && i ? ` · ${i.enAttente}` : ""}
            </button>
          ))}
        </div>
        <div className="ml-auto flex w-full flex-wrap items-center gap-2 sm:w-auto">
          {!user?.entite && (
            <Select className="w-full sm:w-auto" aria-label="Société" value={entite} onChange={(e) => setEntite(e.target.value)}>
              <option value="">Les deux sociétés</option><option value="APT">AFRICA PT</option><option value="BBR">BECOMAR</option>
            </Select>
          )}
          <div className="relative w-full sm:w-72">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-attenue" aria-hidden />
            <Input value={recherche} onChange={(e) => setRecherche(e.target.value)} placeholder="Numéro, client, projet ou commercial" aria-label="Rechercher une demande" className="pl-9" />
          </div>
        </div>
      </BarreFiltres>

      <div className="mt-4">
        {erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>
          : !vue ? <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>
          : lignes.length === 0 ? (
            <div className="rounded-xl border border-bordure bg-white px-5 py-12 text-center">
              <div className="font-display font-bold">Aucune demande dans cette vue</div>
              <p className="mt-1 text-[13px] text-secondaire">{vue.droits.creer ? "Créez une demande depuis le bouton ci-dessus ou depuis une affaire." : "Les demandes des commerciaux apparaissent ici dès leur envoi."}</p>
            </div>
          ) : (
            <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
              <table className="tableau-cartes w-full min-w-[1080px] border-collapse text-sm">
                <thead>
                  <tr className="border-b border-bordure bg-fond text-left text-[12px] text-secondaire">
                    <th className="px-4 py-3 font-semibold">Demande</th>
                    <th className="px-4 py-3 font-semibold">Client et projet</th>
                    <th className="px-4 py-3 font-semibold">Prestations</th>
                    <th className="px-4 py-3 text-right font-semibold">Surface</th>
                    <th className="px-4 py-3 text-right font-semibold">Estimation HT</th>
                    <th className="px-4 py-3 font-semibold">Commercial</th>
                    <th className="px-4 py-3 font-semibold">Statut</th>
                    <th className="px-4 py-3 font-semibold">Délai</th>
                  </tr>
                </thead>
                <tbody>
                  {lignes.map((d) => (
                    <tr key={d.id} tabIndex={0} style={lisere(d.entite)} onClick={() => ouvrir(d)} onKeyDown={(e) => { if (e.key === "Enter") ouvrir(d); }}
                      className={cn("cursor-pointer border-b border-bordure last:border-0 hover:bg-fond", d.enRetard && "bg-rouge-fond/40")}>
                      <td className="whitespace-nowrap px-4 py-3">
                        <Link href={`/demandes-devis/${d.id}`} onClick={(e) => e.stopPropagation()} className="font-display font-bold text-marine hover:underline">{d.code}</Link>
                        <div className="mt-1 flex items-center gap-2 text-[12px] text-attenue"><BadgeEntite entite={d.entite} />{formatDate(d.creeLe)}</div>
                      </td>
                      <td className="min-w-[220px] px-4 py-3">
                        <div className="font-semibold">{d.client}</div>
                        <div className="text-[12px] text-secondaire">{[d.libelle, d.typeLibelle, d.ville].filter(Boolean).join(" · ")}</div>
                      </td>
                      <td className="px-4 py-3">
                        <div className="flex flex-wrap justify-end gap-1 md:justify-start">{d.activites.map((a) => <BadgeActivite key={a.code} code={a.code} activites={activites} />)}</div>
                      </td>
                      <td className="whitespace-nowrap px-4 py-3 text-right font-display">{formatSurface(d.surface)}</td>
                      <td className="whitespace-nowrap px-4 py-3 text-right">
                        {d.estimationHT === null ? <span className="text-[12px] text-attenue">Pas assez d&apos;historique</span> : (
                          <><span className="font-display font-semibold">{formatDH(d.estimationHT)}</span>
                            <div className="text-[11px] text-attenue">indicatif · {d.estimationDevis} devis</div></>
                        )}
                      </td>
                      <td className="whitespace-nowrap px-4 py-3 text-secondaire">{d.commercialNom}</td>
                      <td className="whitespace-nowrap px-4 py-3">
                        <Badge plein={d.statut !== "en_attente"} ton={STATUTS[d.statut].ton}>{STATUTS[d.statut].label}</Badge>
                        {d.projetCode && <div className="mt-1 font-display text-[12px] text-secondaire">{d.projetCode}</div>}
                      </td>
                      <td className="whitespace-nowrap px-4 py-3 text-[13px]"><Delai d={d} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
      </div>
    </div>
  );
}
