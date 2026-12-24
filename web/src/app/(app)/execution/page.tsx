"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import { BarreFiltres, COLONNES_DALLES, useFiltres } from "@/components/barre-filtres";
import { useRouter } from "next/navigation";
import { ChevronLeft, ChevronRight, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { cn, formatDate, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { AttenteLignes } from "@/components/ui/attente";
import { useActualisation } from "@/lib/temps-reel";
import { Carte, ChoixVue, Colonnes, useColonnesApi, useVue } from "@/components/colonnes";
import { useThemesEntite } from "@/lib/themes-entite";
import { type Etat, type Execution as DalleExecution, FicheExecution, type Personne, type SituationBct, TON, TON_BCT } from "./fiche";

type Liste = {
  items: DalleExecution[]; total: number; page: number; pageSize: number;
  compteurs: { etat: string; label: string; nb: number }[]; dessinateurs: Personne[]; peutAffecter: boolean;
};
type Ligne = {
  jour: string; dalleId: string; projetId: string; dossierId: string | null; reference: string; projet: string; ville: string | null;
  client: string | null; bct: string | null; bet: string | null; niveauLabel: string; surface: number;
  type: "exe" | "modif"; typeLabel: string; etat: Etat; etatLabel: string; dessinateurs: string; ingenieurs: string;
  circuitBct: SituationBct | null; arretMotif: string | null; enRetard: boolean;
};
type Jours = { du: string; au: string; aujourdhui: string; jours: { jour: string; lignes: Ligne[]; surfaceExe: number; surfaceModif: number }[] };


/** Menu Exécution : les dalles à traiter par les dessinateurs, leurs dossiers EXE et MODIF, et le suivi par jour. */

export default function ExecutionPage() {
  return <Suspense fallback={null}><Execution /></Suspense>;
}

function Execution() {
  const [vue, setVue] = useState<"dalles" | "jours">("dalles");
  const [ouverte, setOuverte] = useState<string | null>(null);
  // Incrémenté à la fermeture d'une fiche : les deux vues se rechargent.
  const [maj, setMaj] = useState(0);
  const [dessinateurs, setDessinateurs] = useState<Personne[]>([]);

  return (
    <div>
      <div role="tablist" aria-label="Vue de l'exécution" className="mb-5 flex gap-6 border-b border-bordure">
        {([["dalles", "Dalles à traiter"], ["jours", "Suivi par jour"]] as const).map(([code, label]) => (
          <button key={code} role="tab" aria-selected={vue === code} onClick={() => setVue(code)}
            className={cn("-mb-px cursor-pointer border-b-2 pb-2.5 text-[14px] font-semibold",
              vue === code ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {label}
          </button>
        ))}
      </div>

      {vue === "dalles"
        ? <ListeDalles maj={maj} onOuvrir={setOuverte} onDessinateurs={setDessinateurs} />
        : <SuiviParJour maj={maj} onOuvrir={setOuverte} />}

      {ouverte && <FicheExecution dalleId={ouverte} dessinateurs={dessinateurs} onClose={() => { setOuverte(null); setMaj((m) => m + 1); }} />}
    </div>
  );
}

function ListeDalles({ maj, onOuvrir, onDessinateurs }: { maj: number; onOuvrir: (id: string) => void; onDessinateurs: (p: Personne[]) => void }) {
  const { lisere } = useThemesEntite();
  const router = useRouter();
  const { user } = useAuth();
  const [etat, setEtat] = useState("");
  const [dessinateur, setDessinateur] = useState("");
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<Liste | null>(null);
  const [erreur, setErreur] = useState("");
  // Vue en colonnes (du dessin au visa du BCT) ou liste paginée ; un état choisi dans les filtres affiche la liste.
  const [vue, setVue] = useVue("execution");
  const [rev, setRev] = useState(0);
  const enColonnes = vue === "colonnes" && !etat;
  const allerPremierePage = useCallback(() => setPage(1), []);
  const barre = useFiltres(COLONNES_DALLES, allerPremierePage);
  const { versApi } = barre;
  const filtres: Record<string, string> = { ...Object.fromEntries(versApi(new URLSearchParams())), ...(q ? { q } : {}), ...(dessinateur ? { dessinateur } : {}) };
  const tableau = useColonnesApi<DalleExecution>("/execution", ["a_affecter", "a_lancer", "en_cours", "a_envoyer", "attente_bct", "valide_bct"], filtres, `${rev}-${maj}`, enColonnes);

  useEffect(() => {
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  const charger = useCallback(async () => {
    try {
      const p = versApi(new URLSearchParams({ page: String(page) }));
      if (etat) p.set("etat", etat);
      if (q) p.set("q", q);
      if (dessinateur) p.set("dessinateur", dessinateur);
      const liste = await api<Liste>(`/execution?${p}`);
      setData(liste); onDessinateurs(liste.dessinateurs);
      setErreur("");
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Chargement impossible.");
    }
  }, [page, etat, q, dessinateur, onDessinateurs, versApi]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation(["type:AffectationExecution", "type:VersionPlan", "type:EnvoiBct", "type:Courrier", "type:EtapeDalle", "type:Dalle", "type:Projet"], () => { charger(); setRev((r) => r + 1); }, { forcer: true });

  useEffect(() => { charger(); }, [charger, maj]);

  const compteurs = data?.compteurs ?? [];
  const onglets = [{ etat: "", label: "Toutes", nb: compteurs.reduce((s, c) => s + c.nb, 0) }, ...compteurs];
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  const filtre = (v: string, set: (v: string) => void) => { set(v); setPage(1); };
  const estDessinateur = !!user && data?.dessinateurs.some((i) => i.id === user.id);

  return (
    <>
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
          <Input className="pl-9" placeholder="Code, libellé ou ville du projet" aria-label="Recherche par code, libellé ou ville du projet" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        <Select className="w-auto" value={dessinateur} onChange={(e) => filtre(e.target.value, setDessinateur)} aria-label="Dessinateur">
          <option value="">Dessinateur : tous</option>
          {estDessinateur && user && <option value={user.id}>Mes dalles</option>}
          {data?.dessinateurs.filter((i) => i.id !== user?.id).map((i) => <option key={i.id} value={i.id}>{i.nom}</option>)}
        </Select>
        <span className="ml-auto"><ChoixVue vue={vue} onChange={setVue} /></span>
      </BarreFiltres>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {enColonnes && (
        <>
          {tableau.erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{tableau.erreur}</div>}
          <Colonnes<DalleExecution>
            colonnes={[
              { cle: "a_affecter", titre: "À affecter", aide: "Dalles sans dessinateur", couleur: "#cfd4e2" },
              { cle: "a_lancer", titre: "À dessiner", aide: "Dessinateur affecté, dossier pas encore ouvert", couleur: "#f2913d" },
              { cle: "en_cours", titre: "En dessin", aide: "Dossier EXE ou MODIF ouvert", couleur: "#4c3aa8" },
              { cle: "a_envoyer", titre: "À envoyer au BCT", aide: "Dossier terminé : bordereau à établir, ou plans non validés à reprendre", couleur: "#c2410c" },
              { cle: "attente_bct", titre: "Chez le BCT", aide: "Envoi déclaré, réponse attendue", couleur: "#1b2a6b" },
              { cle: "valide_bct", titre: "Validées BCT", aide: "Visa reçu, plans figés", couleur: "#136b3a" },
            ].map((c) => ({ ...c, items: tableau.donnees[c.cle]?.items ?? null, total: tableau.donnees[c.cle]?.total ?? 0 }))}
            onVoirTout={(cle) => filtre(["a_envoyer", "attente_bct", "valide_bct"].includes(cle) ? "termine" : cle, setEtat)}
            carte={(e) => (
              <Carte key={e.dalleId} onClick={() => onOuvrir(e.dalleId)} alerte={e.enRetard} style={lisere(e.projetCode)}>
                <span className="flex items-baseline justify-between gap-2">
                  <span className="font-display text-[15px] font-bold text-marine">{e.reference}</span>
                  {e.dossier && <span className="shrink-0 text-[12px] font-semibold text-secondaire">{e.dossier.typeLabel} {e.dossier.lettre}</span>}
                </span>
                <span className="text-[13px] font-semibold leading-snug">{e.projetLibelle}</span>
                <span className="text-[12px] text-secondaire">{[e.niveauLabel, e.surface > 0 ? formatSurface(e.surface) : null].filter(Boolean).join(" · ")}</span>
                <span className={cn("text-[12px]", e.enRetard ? "font-semibold text-rouge-texte" : "text-secondaire")}>
                  {e.etat === "termine" && e.bct ? e.bct.label
                    : e.etat === "termine" ? `Terminé${e.dossier?.termineLe ? ` le ${formatDate(e.dossier.termineLe)}` : ""}`
                    : e.prevue ? `Prévue le ${formatDate(e.prevue)}${e.enRetard ? ", en retard" : ""}` : "Non planifiée"}
                </span>
                {e.dessinateurs.length > 0 && <span className="truncate text-[12px] text-secondaire">{e.dessinateurs.map((i) => i.nom).join(" + ")}</span>}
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
              <th className="px-4 py-3 font-semibold">Dessinateurs</th>
              <th className="px-4 py-3 font-semibold">Prévue le</th>
              <th className="px-4 py-3 font-semibold">Dossier</th>
              <th className="px-4 py-3 font-semibold">État, bureau de contrôle</th>
              <th className="px-4 py-3"><span className="sr-only">Affectation et dossiers</span></th>
            </tr>
          </thead>
          <tbody>
            {data?.items.map((e) => (
              <tr key={e.dalleId} tabIndex={0} onClick={() => router.push(`/projets/${e.projetId}?suivi=${e.dalleId}#execution`)} style={lisere(e.projetCode)}
                onKeyDown={(ev) => { if (ev.key === "Enter") router.push(`/projets/${e.projetId}?suivi=${e.dalleId}#execution`); }}
                className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                <td className="whitespace-nowrap px-4 py-3 font-display font-bold text-marine">{e.reference}</td>
                <td className="min-w-[220px] px-4 py-3">
                  <div className="font-semibold">{e.projetLibelle}</div>
                  {e.ville && <div className="text-[13px] text-secondaire">{e.ville}</div>}
                </td>
                <td className="whitespace-nowrap px-4 py-3 text-secondaire">{e.niveauLabel}</td>
                <td className="whitespace-nowrap px-4 py-3 text-right font-display">{e.surface > 0 ? formatSurface(e.surface) : "À renseigner"}</td>
                <td className="px-4 py-3">
                  {e.dessinateurs.length === 0 ? <span className="text-secondaire">Aucun</span> : e.dessinateurs.map((i) => i.nom).join(" + ")}
                </td>
                <td className="whitespace-nowrap px-4 py-3">
                  {e.prevue ? <span className={cn(e.enRetard && "font-semibold text-rouge-texte")}>{formatDate(e.prevue)}{e.enRetard && ", en retard"}</span> : <span className="text-secondaire">Non planifiée</span>}
                </td>
                <td className="whitespace-nowrap px-4 py-3">
                  {e.dossier ? <span className="font-semibold">{e.dossier.typeLabel} {e.dossier.lettre}</span> : <span className="text-secondaire">Aucun</span>}
                </td>
                <td className="whitespace-nowrap px-4 py-3"><span className="flex flex-col items-start gap-1"><Badge ton={TON[e.etat]}>{e.etatLabel}</Badge>{e.bct && <Badge ton={TON_BCT[e.bct.code]}>{e.bct.label}</Badge>}{e.fichiersAValider && <Badge ton="orange">Fichiers pas encore validés</Badge>}</span></td>
                <td className="whitespace-nowrap px-4 py-3 text-right" onClick={(ev) => ev.stopPropagation()} onKeyDown={(ev) => ev.stopPropagation()}>
                  <Button variant="outline" size="sm" onClick={() => onOuvrir(e.dalleId)}>Affectation et dossiers</Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && (
          <div className="px-6 py-14 text-center">
            <div className="font-display font-bold">Aucune dalle ne correspond</div>
            <div className="text-secondaire">Chaque dalle créée dans un projet apparaît ici. Modifiez la recherche ou les filtres.</div>
          </div>
        )}
        {!data && !erreur && <AttenteLignes />}
      </div>

      {data && (
        <div className="mt-4 flex items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{data.total} dalle(s)</span>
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
    </>
  );
}

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
const decale = (jour: string, n: number) => { const d = new Date(`${jour}T12:00:00`); d.setDate(d.getDate() + n); return iso(d); };
const jourLong = (jour: string) => {
  const s = new Date(`${jour}T12:00:00`).toLocaleDateString("fr-FR", { weekday: "long", day: "2-digit", month: "long", year: "numeric" });
  return s.charAt(0).toUpperCase() + s.slice(1);
};

/** Suivi par jour : les dossiers ouverts chaque jour et les dalles planifiées ce jour-là, semaine par semaine. */
function SuiviParJour({ maj, onOuvrir }: { maj: number; onOuvrir: (id: string) => void }) {
  const { lisere } = useThemesEntite();
  const router = useRouter();
  const [au, setAu] = useState(() => iso(new Date()));
  const [data, setData] = useState<Jours | null>(null);
  const [erreur, setErreur] = useState("");
  const du = decale(au, -6);

  useEffect(() => {
    api<Jours>(`/execution/jours?du=${du}&au=${au}`).then((j) => { setData(j); setErreur(""); })
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [du, au, maj]);

  const lignes = data?.jours.flatMap((j) => j.lignes) ?? [];
  const total = (type: string) => data?.jours.reduce((s, j) => s + (type === "exe" ? j.surfaceExe : j.surfaceModif), 0) ?? 0;

  return (
    <>
      <div className="mb-5 flex flex-wrap items-center gap-3">
        <Button variant="outline" size="sm" onClick={() => setAu(decale(au, -7))} aria-label="Semaine précédente"><ChevronLeft size={16} />Précédente</Button>
        <div className="font-display text-[15px] font-bold">Du {formatDate(du)} au {formatDate(au)}</div>
        <Button variant="outline" size="sm" disabled={!!data && au >= data.aujourdhui} onClick={() => setAu(decale(au, 7))} aria-label="Semaine suivante">Suivante<ChevronRight size={16} /></Button>
        <Input type="date" auLacher className="w-auto" aria-label="Dernier jour affiché" value={au} onChange={(e) => e.target.value && setAu(e.target.value)} />
        {data && lignes.length > 0 && (
          <div className="ml-auto text-[13px] text-secondaire">
            {lignes.filter((l) => l.dossierId && l.type === "exe").length} EXE, {formatSurface(total("exe"))} · {lignes.filter((l) => l.dossierId && l.type === "modif").length} MODIF, {formatSurface(total("modif"))}
          </div>
        )}
      </div>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {!data && !erreur && <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>}

      {data && data.jours.length === 0 && (
        <div className="rounded-xl border border-bordure bg-white px-6 py-14 text-center">
          <div className="font-display font-bold">Aucun dossier sur ces sept jours</div>
          <div className="text-secondaire">Un dossier apparaît le jour de son ouverture, une dalle planifiée le jour prévu. Remontez d&apos;une semaine ou planifiez une dalle.</div>
        </div>
      )}

      <div className="space-y-5">
        {data?.jours.map((j) => (
          <section key={j.jour} className="overflow-x-auto rounded-xl border border-bordure bg-white">
            <h3 className="flex flex-wrap items-baseline gap-3 border-b border-bordure bg-fond px-4 py-2.5 text-[14px] font-bold">
              {jourLong(j.jour)}
              <span className="text-[12px] font-normal text-secondaire">{j.lignes.length} ligne(s)</span>
            </h3>
            <table className="tableau-cartes w-full text-left text-[13px]">
              <thead className="whitespace-nowrap border-b border-bordure text-[12px] text-secondaire">
                <tr>
                  <th className="px-4 py-2 font-semibold">Référence</th>
                  <th className="px-4 py-2 font-semibold">Projet</th>
                  <th className="px-4 py-2 font-semibold">Client, BCT, BET</th>
                  <th className="px-4 py-2 font-semibold">Niveau</th>
                  <th className="px-4 py-2 text-right font-semibold">Surface EXE</th>
                  <th className="px-4 py-2 text-right font-semibold">Surface MODIF</th>
                  <th className="px-4 py-2 font-semibold">Dessinateurs</th>
                  <th className="px-4 py-2 font-semibold">Ingénieurs</th>
                  <th className="px-4 py-2 font-semibold">État, bureau de contrôle</th>
                  <th className="px-4 py-2"><span className="sr-only">Affectation et dossiers</span></th>
                </tr>
              </thead>
              <tbody>
                {j.lignes.map((l) => (
                  <tr key={l.dossierId ?? l.dalleId} tabIndex={0} onClick={() => router.push(`/projets/${l.projetId}?suivi=${l.dalleId}#execution`)} style={lisere(l.reference)}
                    onKeyDown={(ev) => { if (ev.key === "Enter") router.push(`/projets/${l.projetId}?suivi=${l.dalleId}#execution`); }}
                    className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                    <td className="whitespace-nowrap px-4 py-2.5 font-display font-bold text-marine">{l.reference}</td>
                    <td className="min-w-[180px] px-4 py-2.5">
                      <div className="font-semibold">{l.projet}</div>
                      {l.ville && <div className="text-secondaire">{l.ville}</div>}
                    </td>
                    <td className="min-w-[160px] px-4 py-2.5 text-secondaire">{[l.client, l.bct, l.bet].filter(Boolean).join(", ") || "Non renseignés"}</td>
                    <td className="whitespace-nowrap px-4 py-2.5 text-secondaire">{l.niveauLabel}</td>
                    <td className="whitespace-nowrap px-4 py-2.5 text-right font-display">{l.type === "exe" && l.surface > 0 ? formatSurface(l.surface) : ""}</td>
                    <td className="whitespace-nowrap px-4 py-2.5 text-right font-display">{l.type === "modif" && l.surface > 0 ? formatSurface(l.surface) : ""}</td>
                    <td className="px-4 py-2.5">{l.dessinateurs || <span className="text-secondaire">Aucun</span>}</td>
                    <td className="px-4 py-2.5">{l.ingenieurs || <span className="text-secondaire">Aucun</span>}</td>
                    <td className="whitespace-nowrap px-4 py-2.5"><span className="flex flex-col items-start gap-1">
                      {l.dossierId ? <Badge ton={TON[l.etat]}>{l.typeLabel} : {l.etatLabel.toLowerCase()}</Badge>
                        : <Badge ton={l.enRetard ? "rouge" : TON[l.etat]}>{l.enRetard ? "Planifiée, en retard" : `Planifiée, ${l.etatLabel.toLowerCase()}`}</Badge>}
                      {l.circuitBct && <Badge ton={TON_BCT[l.circuitBct.code]}>{l.circuitBct.label}</Badge>}
                    </span></td>
                    <td className="whitespace-nowrap px-4 py-2.5 text-right" onClick={(ev) => ev.stopPropagation()} onKeyDown={(ev) => ev.stopPropagation()}>
                      <Button variant="outline" size="sm" onClick={() => onOuvrir(l.dalleId)}>Affectation et dossiers</Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        ))}
      </div>
    </>
  );
}
