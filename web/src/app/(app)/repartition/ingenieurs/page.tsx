"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import Link from "next/link";
import { api, ApiError } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDate, initiales } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Bascule } from "@/components/ui/bascule";
import { BadgeDate, enregistrerIngenieurEtude, TON_ETAPE, type EtudeProjet, type Personne } from "@/components/ingenieur-projet";
import { TON_STATUT } from "../../projets/types";

type Projet = {
  id: string; code: string; libelle: string; statut: string; statutLabel: string; bloque: boolean; dalles: number; realisees: number;
  /** Ingénieur d'exécution. */
  ingenieurs: { affectationId: string; userId: string; nom: string }[];
  /** Absente une fois l'étude terminée. */
  etude: EtudeProjet | null;
};
type Vue = { peutAffecterEtude: boolean; personnes: Personne[]; projets: Projet[] };
type Cote = "etude" | "execution";
const AUCUN = "aucun";
const CLE = "progix-repartition-cote";

/** Répartition des ingénieurs : une carte par projet, sous son ingénieur d'étude ou d'exécution (2026-12-26). Un projet n'a qu'un ingénieur de chaque côté. */
export default function RepartitionIngenieurs() {
  const { user } = useAuth();
  const [cote, setCote] = useState<Cote>("execution");
  const [v, setV] = useState<Vue | null>(null);
  const [erreur, setErreur] = useState("");
  const [survol, setSurvol] = useState<string | null>(null);
  const glisse = useRef<string | null>(null);
  useEffect(() => { try { if (localStorage.getItem(CLE) === "etude") setCote("etude"); } catch { /* stockage indisponible */ } }, []);
  const choisirCote = (c: Cote) => { setCote(c); setErreur(""); try { localStorage.setItem(CLE, c); } catch { /* stockage indisponible */ } };

  const charger = useCallback(() => api<Vue>("/repartition/ingenieurs").then(setV).catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible.")), []);
  useEffect(() => { void charger(); }, [charger]);
  useActualisation(["type:Affectation", "type:Projet", "type:DevisEntete"], () => { void charger(); }, { forcer: true });

  if (!v) return erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div> : null;

  const etude = cote === "etude";
  // Exécution : l'écriture sur ce module ; étude : ceux qui affectent l'ingénieur d'étude, partout ailleurs aussi.
  const modifiable = etude ? v.peutAffecterEtude : peutEcrire(user, "repartition_ingenieurs");
  const projets = etude ? v.projets.filter((p) => p.etude) : v.projets;
  const affectes = (p: Projet): Personne[] => etude ? (p.etude?.ingenieur ? [p.etude.ingenieur] : []) : p.ingenieurs.map((x) => ({ id: x.userId, nom: x.nom }));

  /** Affecte, remplace ou retire (null) l'ingénieur du côté affiché. */
  const affecter = async (p: Projet, userId: string | null) => {
    setErreur("");
    try {
      if (etude && p.etude) await enregistrerIngenieurEtude(p.etude, userId);
      else if (userId) await api(`/projets/${p.id}/equipe`, { method: "POST", body: JSON.stringify({ fonction: "ingenieur", userId }) });
      else for (const a of p.ingenieurs) await api(`/projets/${p.id}/equipe/${a.affectationId}/retirer`, { method: "POST" });
    } catch (e) { setErreur(`${p.libelle} : ${e instanceof ApiError ? e.message : "modification impossible."}`); }
    await charger();
  };
  const deposer = (colonne: string) => {
    const p = projets.find((x) => x.id === glisse.current); glisse.current = null; setSurvol(null);
    const cible = colonne === AUCUN ? null : colonne;
    if (!modifiable || !p || (cible ? affectes(p).some((x) => x.id === cible) : affectes(p).length === 0)) return;
    void affecter(p, cible);
  };
  // Un compte désactivé garde sa colonne tant qu'il porte un projet.
  const anciens = projets.flatMap(affectes).filter((a, i, l) => !v.personnes.some((x) => x.id === a.id) && l.findIndex((x) => x.id === a.id) === i);
  const colonnes = [{ id: AUCUN, nom: "Non affectés" }, ...v.personnes, ...anciens.map((a) => ({ ...a, nom: `${a.nom} (inactif)` }))];

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-x-5 gap-y-3">
        <Bascule label="Ingénieurs" valeur={cote} onChange={choisirCote} options={[{ code: "etude", label: "Étude" }, { code: "execution", label: "Exécution" }]} />
        <p className="min-w-[260px] max-w-4xl flex-1 text-[13px] text-secondaire">
          {etude ? "Une carte par projet en étude, sous son ingénieur d'étude ; ses devis en brouillon le suivent. " : "Une carte par projet en cours, sous son ingénieur d'exécution. "}
          {modifiable ? "Glissez une carte vers une colonne, ou cliquez sur des initiales : l'ingénieur choisi remplace le précédent, qui reste dans l'historique."
            : etude ? "Consultation seule : le directeur, le chef de projet et l'ingénieur en chef affectent l'ingénieur d'étude."
            : "Consultation seule : votre fonction n'a pas l'écriture sur ce module, la répartition se règle dans les habilitations."}
        </p>
      </div>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <div className="flex gap-4 overflow-x-auto pb-4">
        {colonnes.map((c) => {
          const cartes = projets.filter((p) => (c.id === AUCUN ? affectes(p).length === 0 : affectes(p).some((x) => x.id === c.id)));
          return (
            <div key={c.id} data-colonne={c.nom} onDragOver={(e) => { e.preventDefault(); setSurvol(c.id); }} onDragLeave={() => setSurvol((s) => (s === c.id ? null : s))} onDrop={(e) => { e.preventDefault(); deposer(c.id); }}
              className={cn("w-72 shrink-0 rounded-xl border p-3", survol === c.id ? "border-marine bg-white" : "border-bordure", c.id === AUCUN ? "bg-orange-fond/60" : "bg-fond")}>
              <div className="mb-3 flex items-center justify-between gap-2 px-1">
                <span className={cn("font-display font-bold", c.id === AUCUN && "text-orange-texte")}>{c.nom}</span>
                <span className="rounded-full bg-white px-2 py-0.5 font-display text-[12px] font-bold">{cartes.length}</span>
              </div>
              <div className="space-y-2.5">
                {cartes.map((p) => (
                  <div key={p.id} data-carte={p.code} draggable={modifiable} onDragStart={(e) => { glisse.current = p.id; e.dataTransfer.setData("text/plain", p.code); }}
                    className={cn("rounded-lg border border-bordure bg-white p-3", modifiable && "cursor-grab active:cursor-grabbing")}>
                    <div className="flex items-start justify-between gap-2">
                      <Link href={`/projets/${p.id}`} className="font-display text-[13px] font-bold text-marine hover:underline">{p.code}</Link>
                      {etude && p.etude ? <Badge ton={TON_ETAPE[p.etude.etape]}>{p.etude.etapeLabel}</Badge> : <Badge ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>}
                    </div>
                    <div className="mt-1 break-words text-[13px] font-semibold">{p.libelle}</div>
                    <div className="mt-0.5 text-[12px] text-secondaire">
                      {p.dalles} dalle{p.dalles > 1 ? "s" : ""}{etude ? "" : ` · ${p.realisees} réalisée${p.realisees > 1 ? "s" : ""}`}{p.bloque ? " · projet bloqué" : ""}
                      {etude && p.etude?.date && ` · à livrer le ${formatDate(p.etude.date)}`}
                    </div>
                    {etude && p.etude && <div className="mt-1 empty:hidden"><BadgeDate etude={p.etude} /></div>}
                    <div className="bande mt-2 flex flex-wrap items-center gap-1.5">
                      <span className="text-[12px] text-attenue">Ingénieur</span>
                      {v.personnes.map((i) => {
                        const on = affectes(p).some((x) => x.id === i.id);
                        return (
                          <button key={i.id} type="button" title={i.nom} aria-pressed={on} disabled={!modifiable} aria-label={`${on ? "Retirer" : "Affecter"} ${i.nom}, projet ${p.code}`} onClick={() => void affecter(p, on ? null : i.id)}
                            className={cn("h-7 min-w-7 rounded-full border px-1.5 font-display text-[11px] font-bold max-md:h-11 max-md:min-w-11", modifiable ? "cursor-pointer" : "cursor-default", on ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white text-secondaire hover:bg-fond")}>{initiales(i.nom)}</button>
                        );
                      })}
                    </div>
                  </div>
                ))}
                {cartes.length === 0 && <div className="rounded-lg border border-dashed border-bordure-forte px-3 py-6 text-center text-[12px] text-attenue">{c.id === AUCUN ? "Tous les projets ont un ingénieur" : modifiable ? "Déposez un projet ici" : "Aucun projet"}</div>}
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}
