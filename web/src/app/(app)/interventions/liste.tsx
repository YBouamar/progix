"use client";

import { useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, optionsDepuis, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import Link from "next/link";
import { api, ApiError } from "@/lib/api";
import { limiteeAffectations, peut, useAuth } from "@/lib/auth";
import { libelleCharge, trierParCharge, useCharge } from "@/lib/charge";
import { cn, formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Input, Select } from "@/components/ui/input";
import { BadgeActivite } from "@/components/badge-activite";
import { useActivites } from "@/lib/activites";
import { useThemesEntite } from "@/lib/themes-entite";
import { NomDalle } from "@/components/dalle";

type Intervention = {
  projetId: string; projet: string; ville: string | null; bloque: boolean; activite: string; activiteCode: string; dalleId: string; reference: string; emplacement: string; lieu: string; detail: string | null; 
  datePrevue: string | null; faites: number; total: number; courante: string | null; equipe: string[];
};

type Option = { id: string; nom: string };
type Filtres = { projets: Option[]; techniciens: Option[] };

const aujourdhui = () => new Date().toLocaleDateString("fr-CA");

/**
 * Interventions des services (renforcement, réparation, inspection) : zones à traiter, par date prévue. Un ingénieur ou un technicien
 * ne voit que les projets de son équipe. Filtres par période (date prévue), technicien et projet (décidé le 2026-12-13).
 * Une ligne ouvre la fiche du projet sur ses zones, pour qui consulte les projets. Une page par activité (décidé le 2026-12-14) :
 * `activite` limite la liste à cette activité (inspection sous Technique, renforcement et réparation sous Chantier) ; sans elle, toutes
 * les activités de service, avec leur badge.
 */
export function ListeInterventions({ activite }: { activite?: string }) {
  const { lisere } = useThemesEntite();
  const { user } = useAuth();
  const activites = useActivites();
  const ficheOuverte = peut(user, "projets");
  const [liste, setListe] = useState<Intervention[] | null>(null);
  const [terminees, setTerminees] = useState(false);
  const [du, setDu] = useState("");
  const [au, setAu] = useState("");
  const [technicienId, setTechnicienId] = useState("");
  const [projetId, setProjetId] = useState("");
  const [filtres, setFiltres] = useState<Filtres | null>(null);
  // Charge des techniciens (décidé le 2026-12-14) : à côté de chaque nom du filtre, du moins chargé au plus chargé.
  const [charges] = useCharge(peut(user, "etudes_affectation") || ((peut(user, "interventions") || peut(user, "projets")) && !limiteeAffectations(user)) ? "technicien" : null);
  const [erreur, setErreur] = useState("");
  // Filtres par colonne (décidé le 2026-12-17), sur la liste chargée, en plus de la période, du technicien et du projet.
  const colonnes = useMemo<ColonneFiltre<Intervention>[]>(() => [
    { cle: "zone", libelle: "Zone", type: "texte", valeur: (z) => z.reference },
    ...(activite ? [] : [{ cle: "activite", libelle: "Activité", type: "choix" as const, options: optionsDepuis(liste, (z) => z.activiteCode, (z) => z.activite), valeur: (z: Intervention) => z.activiteCode }]),
    { cle: "nomProjet", libelle: "Projet", type: "texte", valeur: (z) => z.projet },
    { cle: "ville", libelle: "Ville", type: "texte", valeur: (z) => z.ville },
    { cle: "emplacement", libelle: "Emplacement", type: "texte", valeur: (z) => z.emplacement },
    { cle: "equipe", libelle: "Équipe", type: "texte", valeur: (z) => z.equipe },
    { cle: "etape", libelle: "Étape en cours", type: "choix", options: optionsDepuis(liste, (z) => z.courante), valeur: (z) => z.courante },
    { cle: "avancement", libelle: "Étapes faites", type: "nombre", valeur: (z) => z.faites },
    { cle: "retard", libelle: "En retard", type: "booleen", valeur: (z) => !!z.datePrevue && z.datePrevue < aujourdhui() && !!z.courante },
    { cle: "bloque", libelle: "Projet bloqué", type: "booleen", valeur: (z) => z.bloque },
  ], [liste, activite]);
  const barre = useFiltres(colonnes);
  const lignes = useMemo(() => filtrerLignes(liste, barre), [liste, barre]);
  useEffect(() => {
    api<Filtres>(`/interventions/filtres${activite ? `?activite=${encodeURIComponent(activite)}` : ""}`).then(setFiltres).catch(() => setFiltres(null));
  }, [activite]);
  useEffect(() => {
    const p = new URLSearchParams();
    if (activite) p.set("activite", activite);
    if (terminees) p.set("terminees", "true");
    if (du) p.set("du", du);
    if (au) p.set("au", au);
    if (technicienId) p.set("technicienId", technicienId);
    if (projetId) p.set("projetId", projetId);
    api<Intervention[]>(`/interventions${p.size ? `?${p}` : ""}`).then((r) => { setListe(r); setErreur(""); })
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [terminees, du, au, technicienId, projetId, activite]);
  const jour = aujourdhui();
  const filtre = !!(du || au || technicienId || projetId) || barre.nbActifs > 0;
  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <p className="mr-auto text-[13px] text-secondaire">Zones des projets de service, par date d&apos;intervention prévue. Les zones sans date viennent en dernier.</p>
        <label className="flex cursor-pointer items-center gap-2 text-[13px] text-secondaire">
          <input type="checkbox" className="h-4 w-4 accent-marine" checked={terminees} onChange={(e) => setTerminees(e.target.checked)} />Montrer les zones terminées
        </label>
      </div>
      <BarreFiltres filtres={barre}>
      <div className="flex flex-wrap items-end gap-3 text-[13px]">
        <label className="flex flex-col gap-1 text-secondaire">Prévue du
          <Input type="date" className="w-auto" value={du} max={au || undefined} onChange={(e) => setDu(e.target.value)} />
        </label>
        <label className="flex flex-col gap-1 text-secondaire">au
          <Input type="date" className="w-auto" value={au} min={du || undefined} onChange={(e) => setAu(e.target.value)} />
        </label>
        <label className="flex flex-col gap-1 text-secondaire">Technicien
          <Select className="w-auto" value={technicienId} onChange={(e) => setTechnicienId(e.target.value)}>
            <option value="">Tous</option>
            {trierParCharge(filtres?.techniciens ?? [], charges).map((t) => <option key={t.id} value={t.id}>{t.id === technicienId ? t.nom : libelleCharge(t.nom, charges?.get(t.id))}</option>)}
          </Select>
        </label>
        <label className="flex flex-col gap-1 text-secondaire">Projet
          <Select className="w-auto max-w-[320px]" value={projetId} onChange={(e) => setProjetId(e.target.value)}>
            <option value="">Tous</option>
            {filtres?.projets.map((p) => <option key={p.id} value={p.id}>{p.nom}</option>)}
          </Select>
        </label>
        {filtre && (
          <button type="button" className="cursor-pointer pb-2 font-semibold text-marine hover:underline"
            onClick={() => { setDu(""); setAu(""); setTechnicienId(""); setProjetId(""); }}>Effacer la période, le technicien et le projet</button>
        )}
      </div>
      </BarreFiltres>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {liste && lignes.length === 0 && <p className="rounded-xl border border-bordure bg-white p-10 text-center text-secondaire">{filtre ? "Aucune intervention pour ces filtres." : "Aucune intervention à venir."}</p>}
      {liste && lignes.length > 0 && (
        <ul className="divide-y divide-bordure rounded-xl border border-bordure bg-white">
          {lignes.map((z) => {
            const retard = !!z.datePrevue && z.datePrevue < jour && !!z.courante;
            const contenu = (
              <>
                  <span className={cn("w-32 shrink-0 font-display text-[14px] font-bold", retard ? "text-rouge-texte" : z.datePrevue ? "text-texte" : "text-attenue")}>
                    {z.datePrevue ? formatDate(z.datePrevue) : "Sans date"}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="flex flex-wrap items-center gap-2">
                      <NomDalle enLigne reference={z.reference} emplacement={z.lieu} suite={z.detail} />
                      {!activite && activites.length > 0 && <BadgeActivite code={z.activiteCode} activites={activites} />}
                    </span>
                    <span className="block text-[13px] text-secondaire">{[z.projet.split(" · ").slice(1).join(" · "), z.ville].filter(Boolean).join(" · ")}</span>
                    <span className="block text-[12px] text-attenue">Équipe : {z.equipe.join(", ") || "aucun ingénieur ni technicien affecté"}</span>
                  </span>
                  <span className="flex items-center gap-2 text-[13px]">
                    <span className="font-display text-secondaire">{z.faites}/{z.total}</span>
                    {z.courante ? <Badge ton={retard ? "rouge" : "violet"}>{z.courante}</Badge> : <Badge ton="vert">Terminée</Badge>}
                    {z.bloque && <Badge ton="orange">Projet bloqué</Badge>}
                  </span>
              </>
            );
            const classe = "flex flex-col gap-1 px-4 py-3 md:flex-row md:items-center md:gap-4 md:px-5";
            return (
              <li key={z.dalleId}>
                {/* Sans le droit Projets (responsable des chantiers), la ligne se lit sans ouvrir la fiche du projet. */}
                {ficheOuverte
                  ? <Link href={`/projets/${z.projetId}?suivi=${z.dalleId}#execution`} style={lisere(z.reference)} className={cn(classe, "hover:bg-fond")}>{contenu}</Link>
                  : <div style={lisere(z.reference)} className={classe}>{contenu}</div>}
              </li>
            );
          })}
        </ul>
      )}
    </div>
  );
}
