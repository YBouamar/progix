"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import { BarreFiltres, COLONNES_DALLES, useFiltres } from "@/components/barre-filtres";
import { useRouter } from "next/navigation";
import { Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { cn, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { AttenteLignes } from "@/components/ui/attente";
import { TON_ETUDE as TON, type Etude, type Personne } from "./etude-dalle";
import { useActualisation } from "@/lib/temps-reel";
import { Carte, ChoixVue, Colonnes, useColonnesApi, useVue } from "@/components/colonnes";
import { useThemesEntite } from "@/lib/themes-entite";

type Liste = {
  items: Etude[]; total: number; page: number; pageSize: number;
  compteurs: { etat: string; label: string; nb: number }[]; ingenieurs: Personne[]; peutAffecter: boolean;
};

/** Fiche du projet ouverte sur sa section Devis, où se règlent les études de ses dalles (décidé le 2026-12-14). */
const dossier = (e: Etude) => `/projets/${e.projetId}#devis`;

/** Ingénieurs du projet dans ses deux rôles, sous le libellé du projet. */
function RolesProjet({ e }: { e: Etude }) {
  return (
    <div className="text-[12px] text-secondaire">
      Devis : {e.ingenieurDevis ?? "non affecté"} · Pré-exécution et exécution : {e.ingenieurExecution ?? "non affecté"}
    </div>
  );
}

/** Menu Étude : une étude par dalle de projet, ses ingénieurs, ses pièces et son état. */

export default function EtudesPage() {
  return <Suspense fallback={null}><Etudes /></Suspense>;
}

function Etudes() {
  const { lisere } = useThemesEntite();
  const router = useRouter();
  const { user } = useAuth();
  const [etat, setEtat] = useState("");
  const [ingenieur, setIngenieur] = useState("");
  // Rôle filtré avec l'ingénieur (décidé le 2026-12-14) : étude de la dalle, ingénieur du devis, ou de pré-exécution et d'exécution.
  const [role, setRole] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<Liste | null>(null);
  const [erreur, setErreur] = useState("");
  // Vue en colonnes (par état) ou liste paginée ; un état choisi dans les filtres affiche toujours la liste.
  const [vue, setVue] = useVue("etudes");
  const [rev, setRev] = useState(0);
  const enColonnes = vue === "colonnes" && !etat;
  const allerPremierePage = useCallback(() => setPage(1), []);
  const barre = useFiltres(COLONNES_DALLES, allerPremierePage);
  const { versApi } = barre;
  const filtres: Record<string, string> = { ...Object.fromEntries(versApi(new URLSearchParams())), ...(q ? { q } : {}), ...(ingenieur ? { ingenieur } : {}), ...(ingenieur && role ? { role } : {}) };
  const tableau = useColonnesApi<Etude>("/etudes", ["a_affecter", "en_cours", "terminee"], filtres, rev, enColonnes);

  useEffect(() => {
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  const charger = useCallback(async () => {
    try {
      const p = versApi(new URLSearchParams({ page: String(page) }));
      if (etat) p.set("etat", etat);
      if (q) p.set("q", q);
      if (ingenieur) p.set("ingenieur", ingenieur);
      if (ingenieur && role) p.set("role", role);
      setData(await api<Liste>(`/etudes?${p}`));
      setErreur("");
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Chargement impossible.");
    }
  }, [page, etat, q, ingenieur, role, versApi]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation(["type:AffectationEtude", "type:Affectation", "type:EtapeDalle", "type:Dalle", "type:VersionPlan", "type:Projet"], () => { charger(); setRev((r) => r + 1); }, { forcer: true });

  useEffect(() => { charger(); }, [charger]);

  const compteurs = data?.compteurs ?? [];
  const onglets = [{ etat: "", label: "Toutes", nb: compteurs.reduce((s, c) => s + c.nb, 0) }, ...compteurs];
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  const filtre = (v: string, set: (v: string) => void) => { set(v); setPage(1); };
  const estIngenieur = !!user && data?.ingenieurs.some((i) => i.id === user.id);

  return (
    <div>
      <div className="bande mb-4 flex flex-wrap gap-2">
        {onglets.map((o) => (
          <button key={o.etat} aria-pressed={etat === o.etat} onClick={() => filtre(o.etat, setEtat)}
            className={cn("flex cursor-pointer items-center gap-2 rounded-full border px-3.5 py-1.5 text-[13px] font-semibold",
              etat === o.etat ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            {o.label}
            <span className={cn("font-display text-[12px]", etat === o.etat ? "text-white/80" : "text-attenue")}>{o.nb}</span>
          </button>
        ))}
      </div>

      <BarreFiltres filtres={barre} className="mb-5">
        <div className="relative w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
          <Input className="pl-9" placeholder="Code, libellé ou ville du projet" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        <Select className="w-auto" value={ingenieur} onChange={(e) => filtre(e.target.value, setIngenieur)} aria-label="Ingénieur">
          <option value="">Ingénieur : tous</option>
          {estIngenieur && user && <option value={user.id}>Mes études</option>}
          {data?.ingenieurs.filter((i) => i.id !== user?.id).map((i) => <option key={i.id} value={i.id}>{i.nom}</option>)}
        </Select>
        {ingenieur && (
          <Select className="w-auto" value={role} onChange={(e) => filtre(e.target.value, setRole)} aria-label="Rôle de l'ingénieur">
            <option value="">Dans tous ses rôles</option>
            <option value="etude">Étude de la dalle</option>
            <option value="ingenieur_devis">Ingénieur du devis</option>
            <option value="ingenieur">Ingénieur de pré-exécution et d&apos;exécution</option>
          </Select>
        )}
        <span className="ml-auto"><ChoixVue vue={vue} onChange={setVue} /></span>
      </BarreFiltres>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {enColonnes && data && (
        <>
          {tableau.erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{tableau.erreur}</div>}
          <Colonnes<Etude>
            colonnes={[
              { cle: "a_affecter", titre: "À affecter", aide: "Dalles sans ingénieur d'étude", couleur: "#f2913d" },
              { cle: "en_cours", titre: "En étude", aide: "Modèle ADAPT et pièces en cours", couleur: "#4c3aa8" },
              { cle: "terminee", titre: "Terminées", aide: "Étude déclarée terminée, prête pour le devis", couleur: "#136b3a" },
            ].map((c) => ({ ...c, items: tableau.donnees[c.cle]?.items ?? null, total: tableau.donnees[c.cle]?.total ?? 0 }))}
            onVoirTout={(cle) => filtre(cle, setEtat)}
            carte={(e) => (
              <Carte key={e.dalleId} onClick={() => router.push(dossier(e))} style={lisere(e.reference)}>
                <span className="font-display text-[15px] font-bold text-marine">{e.reference}</span>
                <span className="text-[13px] font-semibold leading-snug">{e.projetLibelle}</span>
                <span className="text-[12px] text-secondaire">{[e.niveauLabel, e.surface > 0 ? formatSurface(e.surface) : null, e.ville].filter(Boolean).join(" · ")}</span>
                <span className="mt-1 truncate text-[12px] text-secondaire">Étude : {e.ingenieurs.length ? e.ingenieurs.map((i) => i.nom).join(", ") : "aucun ingénieur"}</span>
                <RolesProjet e={e} />
              </Carte>
            )} />
        </>
      )}

      {!enColonnes && (<>
      <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full text-left">
          <thead className="whitespace-nowrap border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-4 py-3 font-semibold">Dalle</th>
              <th className="px-4 py-3 font-semibold">Projet</th>
              <th className="px-4 py-3 font-semibold">Niveau</th>
              <th className="px-4 py-3 text-right font-semibold">Surface</th>
              <th className="px-4 py-3 font-semibold">Ingénieurs de l&apos;étude</th>
              <th className="px-4 py-3 font-semibold">État</th>
              <th className="px-4 py-3"><span className="sr-only">Fiche du projet</span></th>
            </tr>
          </thead>
          <tbody>
            {data?.items.map((e) => (
              <tr key={e.dalleId} tabIndex={0} onClick={() => router.push(dossier(e))} style={lisere(e.reference)}
                onKeyDown={(ev) => { if (ev.key === "Enter") router.push(dossier(e)); }}
                className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                <td className="whitespace-nowrap px-4 py-3 font-display font-bold text-marine">{e.reference}</td>
                <td className="min-w-[220px] px-4 py-3">
                  <div className="font-semibold">{e.projetLibelle}</div>
                  {e.ville && <div className="text-[13px] text-secondaire">{e.ville}</div>}
                  <RolesProjet e={e} />
                </td>
                <td className="whitespace-nowrap px-4 py-3 text-secondaire">{e.niveauLabel}</td>
                <td className="whitespace-nowrap px-4 py-3 text-right font-display">{e.surface > 0 ? formatSurface(e.surface) : "À renseigner"}</td>
                <td className="px-4 py-3">
                  {e.ingenieurs.length === 0 ? <span className="text-secondaire">Aucun</span> : e.ingenieurs.map((i) => i.nom).join(", ")}
                </td>
                <td className="whitespace-nowrap px-4 py-3"><Badge ton={TON[e.etat]}>{e.etatLabel}</Badge></td>
                <td className="whitespace-nowrap px-4 py-3 text-right">
                  <span className="text-[13px] font-semibold text-marine">Fiche du projet</span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && (
          <div className="px-6 py-14 text-center">
            <div className="font-display font-bold">Aucune étude ne correspond</div>
            <div className="text-secondaire">Chaque dalle créée dans un projet apparaît ici. Modifiez la recherche ou les filtres.</div>
          </div>
        )}
        {!data && !erreur && <AttenteLignes />}
      </div>

      {data && (
        <div className="mt-4 flex items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{data.total} étude(s)</span>
          {data.total > data.pageSize && (
            <span className="flex items-center gap-3">
              Page {page} sur {pages}
              <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
              <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
            </span>
          )}
        </div>
      )}
      </>)}

    </div>
  );
}
