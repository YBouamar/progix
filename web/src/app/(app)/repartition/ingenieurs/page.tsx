"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import Link from "next/link";
import { api, ApiError } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { cn, initiales } from "@/lib/utils";
import { libelleCharge, texteCharge, trierParCharge, useCharge } from "@/lib/charge";
import { Badge } from "@/components/ui/badge";
import { TON_STATUT } from "../../projets/types";
import { useThemesEntite } from "@/lib/themes-entite";

type Personne = { id: string; nom: string };
type Aff = { affectationId: string; userId: string };
type Projet = {
  id: string; code: string; libelle: string; statut: string; statutLabel: string; bloque: boolean; dalles: number; realisees: number;
  /** Ingénieur de pré-exécution et d'exécution, et ingénieur du devis (deux rôles, décidé le 2026-12-14). */
  ingenieurs: Aff[]; ingenieursDevis: Aff[];
};
type Role = "devis" | "execution";
const ROLES: { code: Role; label: string; fonction: "ingenieur_devis" | "ingenieur"; cle: "ingenieursDevis" | "ingenieurs" }[] = [
  { code: "devis", label: "Devis", fonction: "ingenieur_devis", cle: "ingenieursDevis" },
  { code: "execution", label: "Pré-exécution et exécution", fonction: "ingenieur", cle: "ingenieurs" },
];
type Vue = { personnes: Personne[]; projets: Projet[] };

export default function RepartitionIngenieurs() {
  const { lisere } = useThemesEntite();
  const { user } = useAuth();
  // Répartir (affecter ou retirer un ingénieur) demande l'écriture sur le module ; en lecture, le tableau se consulte seulement.
  const modifiable = peutEcrire(user, "repartition_ingenieurs");
  const [v, setV] = useState<Vue | null>(null);
  const [erreur, setErreur] = useState("");
  const [survol, setSurvol] = useState<string | null>(null);
  // Rôle réparti : le tableau montre les ingénieurs du devis ou ceux de la pré-exécution et de l'exécution.
  const [roleCode, setRoleCode] = useState<Role>("execution");
  const role = ROLES.find((r) => r.code === roleCode)!;
  const autre = ROLES.find((r) => r.code !== roleCode)!;
  const affs = (p: Projet) => p[role.cle] ?? [];
  const glisse = useRef<{ projetId: string; depuis: string } | null>(null);
  // Charge de chaque ingénieur pour le rôle choisi (décidé le 2026-12-14) : colonnes du moins chargé au plus chargé.
  const [charges, rechargerCharges] = useCharge(role.fonction);

  const charger = useCallback(() => api<Vue>("/repartition/ingenieurs").then(setV).catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible.")), []);
  useEffect(() => { charger(); }, [charger]);

  const agir = async (f: () => Promise<unknown>) => {
    setErreur("");
    try { await f(); } catch (e) { setErreur(e instanceof ApiError ? e.message : "Modification impossible."); }
    await charger();
    rechargerCharges();
  };
  const ajouter = (p: Projet, userId: string) => api(`/projets/${p.id}/equipe`, { method: "POST", body: JSON.stringify({ fonction: role.fonction, userId }) });
  const retirer = (p: Projet, userId: string) => {
    const a = affs(p).find((x) => x.userId === userId);
    return a ? api(`/projets/${p.id}/equipe/${a.affectationId}/retirer`, { method: "POST" }) : Promise.resolve();
  };
  const basculer = (p: Projet, userId: string) => agir(() => (affs(p).some((x) => x.userId === userId) ? retirer(p, userId) : ajouter(p, userId)));
  // Déposer une carte : vers un ingénieur, il s'ajoute (et remplace celui de la colonne d'origine) ; vers « Non assignés », tous sont retirés.
  const deposer = (colonne: string) => {
    const g = glisse.current; glisse.current = null; setSurvol(null);
    if (!modifiable) return;
    const p = v?.projets.find((x) => x.id === g?.projetId);
    if (!g || !p || g.depuis === colonne) return;
    agir(async () => {
      if (colonne === "aucun") { for (const a of affs(p)) await retirer(p, a.userId); return; }
      if (!affs(p).some((x) => x.userId === colonne)) await ajouter(p, colonne);
      if (g.depuis !== "aucun") await retirer(p, g.depuis);
    });
  };

  if (!v) return erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div> : null;
  const personnes = trierParCharge(v.personnes, charges);
  const colonnes = [{ id: "aucun", nom: "Non assignés" }, ...personnes];

  return (
    <div>
      <div className="bande mb-3 flex flex-wrap items-center gap-2" role="group" aria-label="Rôle réparti">
        <span className="text-[13px] font-semibold text-secondaire">Rôle</span>
        {ROLES.map((r) => (
          <button key={r.code} aria-pressed={roleCode === r.code} onClick={() => setRoleCode(r.code)}
            className={cn("cursor-pointer rounded-full border px-3.5 py-1.5 text-[13px] font-semibold",
              roleCode === r.code ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            Ingénieur {r.code === "devis" ? "du devis" : "de pré-exécution et d'exécution"}
          </button>
        ))}
      </div>
      <p className="mb-4 max-w-4xl text-[13px] text-secondaire">
        Une carte par projet en cours, rangée sous son ingénieur pour le rôle choisi ({role.label.toLowerCase()}). Chaque rôle a un ingénieur à la fois ; le même ingénieur peut tenir les deux. Sous chaque nom : dossiers en cours et délai moyen de remise sur 6 mois ; les colonnes vont du moins chargé au plus chargé. 
        {modifiable
          ? "Glissez une carte vers une colonne, ou utilisez les initiales sur la carte pour ajouter et retirer. Chaque changement est enregistré dans l'historique de l'équipe du projet."
          : "Consultation seule : votre fonction n'a pas l'écriture sur ce module, la répartition se règle dans les habilitations."}
      </p>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <div className="flex gap-4 overflow-x-auto pb-4">
        {colonnes.map((c) => {
          const cartes = v.projets.filter((p) => (c.id === "aucun" ? affs(p).length === 0 : affs(p).some((x) => x.userId === c.id)));
          return (
            <div key={c.id} onDragOver={(e) => { e.preventDefault(); setSurvol(c.id); }} onDragLeave={() => setSurvol((s) => (s === c.id ? null : s))} onDrop={(e) => { e.preventDefault(); deposer(c.id); }}
              className={cn("w-72 shrink-0 rounded-xl border p-3", survol === c.id ? "border-marine bg-white" : "border-bordure", c.id === "aucun" ? "bg-orange-fond/60" : "bg-fond")}>
              <div className="mb-3 flex items-center justify-between gap-2 px-1">
                <span className={cn("font-display font-bold", c.id === "aucun" && "text-orange-texte")}>{c.nom}</span>
                <span className="rounded-full bg-white px-2 py-0.5 font-display text-[12px] font-bold">{cartes.length}</span>
              </div>
              {c.id !== "aucun" && charges?.get(c.id) && <div className="-mt-2 mb-3 px-1 text-[12px] text-secondaire">{texteCharge(charges.get(c.id)!)}</div>}
              <div className="space-y-2.5">
                {cartes.map((p) => (
                  <div key={p.id} draggable={modifiable} style={lisere(p.code)} onDragStart={(e) => { glisse.current = { projetId: p.id, depuis: c.id }; e.dataTransfer.setData("text/plain", p.code); }}
                    className={cn("rounded-lg border border-bordure bg-white p-3", modifiable && "cursor-grab active:cursor-grabbing")}>
                    <div className="flex items-start justify-between gap-2">
                      <Link href={`/projets/${p.id}`} className="font-display text-[13px] font-bold text-marine hover:underline">{p.code}</Link>
                      <Badge plein ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>
                    </div>
                    <div className="mt-1 text-[13px] font-semibold">{p.libelle}</div>
                    <div className="mt-0.5 text-[12px] text-secondaire">{p.dalles} dalle(s) · {p.realisees} réalisée(s){p.bloque ? " · projet bloqué" : ""}</div>
                    <div className="bande mt-2 flex flex-wrap items-center gap-1.5">
                      <span className="text-[12px] text-attenue">{role.label}</span>
                      {personnes.map((i) => {
                        const on = affs(p).some((x) => x.userId === i.id);
                        return (
                          <button key={i.id} title={libelleCharge(i.nom, charges?.get(i.id))} aria-pressed={on} disabled={!modifiable} aria-label={`${on ? "Retirer" : "Ajouter"} ${i.nom} du projet ${p.code}`} onClick={() => basculer(p, i.id)}
                            className={cn("h-7 min-w-7 rounded-full border px-1.5 font-display text-[11px] font-bold", modifiable ? "cursor-pointer" : "cursor-default", on ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white text-secondaire hover:bg-fond")}>{initiales(i.nom)}</button>
                        );
                      })}
                    </div>
                    <div className="mt-1.5 text-[12px] text-secondaire">
                      {autre.label} : {(p[autre.cle] ?? []).map((a) => v.personnes.find((x) => x.id === a.userId)?.nom).filter(Boolean).join(", ") || "non affecté"}
                    </div>
                  </div>
                ))}
                {cartes.length === 0 && <div className="rounded-lg border border-dashed border-bordure-forte px-3 py-6 text-center text-[12px] text-attenue">{c.id === "aucun" ? "Tous les projets ont un ingénieur pour ce rôle" : "Déposez un projet ici"}</div>}
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}
