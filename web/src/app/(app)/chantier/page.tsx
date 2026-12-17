"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import { BarreFiltres, COLONNES_DALLES, useFiltres } from "@/components/barre-filtres";
import { useSearchParams } from "next/navigation";
import Link from "next/link";
import { aQualite, useAuth } from "@/lib/auth";
import { MapPinned, Search, Users, Wallet, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { AttenteFiche, AttenteLignes } from "@/components/ui/attente";
import { SuiviDalle } from "../projets/[id]/suivi";
import { DepensesProjet } from "../projets/[id]/depenses";
import { useActualisation } from "@/lib/temps-reel";
import { AIDE_CHARGE, libelleCharge, trierParCharge, useCharge } from "@/lib/charge";
import { ChampLancement, Lancement, aujourdhui } from "@/components/lancement";
import { ChoixVue, useVue } from "@/components/colonnes";
import { ParChantier } from "./par-chantier";
import { TitreActivite } from "@/components/badge-activite";
import { POST_TENSION } from "@/lib/activites";
import { useThemesEntite } from "@/lib/themes-entite";

type Etat = "a_affecter" | "preparation" | "a_realiser" | "commande" | "terminee";
type Ligne = {
  dalleId: string; projetId: string; projetCode: string; projetLibelle: string; ville: string | null; bloque: boolean;
  reference: string; niveauLabel: string; surface: number; etat: Etat; etatLabel: string;
  etapesFaites: number; etape: number; etapeLabel: string; attente: string | null; chefs: { userId: string; nom: string }[];
};
type Personne = { id: string; nom: string };
type Liste = {
  items: Ligne[]; total: number; page: number; pageSize: number;
  compteurs: { etat: string; label: string; nb: number }[]; chefs: Personne[] | null; peutAffecter: boolean;
};
type Chefs = {
  projetId: string; projetCode: string; projetLibelle: string; peutAffecter: boolean;
  /** `lancement` : date de lancement du chantier pour ce chef (planification, décidée le 2026-12-14). */
  chefs: { userId: string; nom: string; depuis: string; lancement: string }[]; historique: { nom: string; debut: string; fin: string | null; lancement: string }[];
};

const TON = { a_affecter: "orange", preparation: "neutre", a_realiser: "violet", commande: "neutre", terminee: "vert" } as const;

export default function ChantierPage() {
  return <Suspense><Chantier /></Suspense>;
}

/**
 * Menu Chantier, page Post-tension : les dalles à suivre sur le terrain, leur étape en cours et les chefs de chantier de leur projet.
 * Les zones des autres activités ont chacune leur page (décidé le 2026-12-14).
 */
function Chantier() {
  const { lisere } = useThemesEntite();
  const params = useSearchParams();
  const { user } = useAuth();
  const [etat, setEtat] = useState("");
  const [chef, setChef] = useState("");
  const [saisie, setSaisie] = useState(params.get("q") ?? "");
  const [q, setQ] = useState(params.get("q") ?? "");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<Liste | null>(null);
  const [erreur, setErreur] = useState("");
  // Le tableau de bord ouvre directement le suivi d'une dalle.
  const [suivi, setSuivi] = useState<{ projetId: string; dalleId: string } | null>(() =>
    params.get("projet") && params.get("dalle") ? { projetId: params.get("projet")!, dalleId: params.get("dalle")! } : null);
  const [equipe, setEquipe] = useState<string | null>(null);
  const [depenses, setDepenses] = useState<Ligne | null>(null);
  // Vue « par chantier » (un bloc par projet en cours) ou liste des dalles ; un état choisi affiche la liste.
  const [vue, setVue] = useVue("chantier");
  const [rev, setRev] = useState(0);
  const parChantier = vue === "colonnes" && !etat;
  const allerPremierePage = useCallback(() => setPage(1), []);
  const barre = useFiltres(COLONNES_DALLES, allerPremierePage);
  const { versApi } = barre;

  useEffect(() => {
    const t = setTimeout(() => { setQ((ancien) => { if (ancien !== saisie.trim()) setPage(1); return saisie.trim(); }); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  const charger = useCallback(async () => {
    try {
      const p = versApi(new URLSearchParams({ page: String(page) }));
      if (etat) p.set("etat", etat);
      if (q) p.set("q", q);
      if (chef) p.set("chef", chef);
      setData(await api<Liste>(`/chantier?${p}`));
      setErreur("");
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Chargement impossible.");
    }
  }, [page, etat, q, chef, versApi]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation(["type:EtapeDalle", "type:Affectation", "type:Dalle", "type:FicheTension", "type:FicheInjection", "type:FicheAutoControle", "type:Projet"], () => { charger(); setRev((r) => r + 1); }, { forcer: true });

  useEffect(() => { charger(); }, [charger]);

  const compteurs = data?.compteurs ?? [];
  const onglets = [{ etat: "", label: "Toutes", nb: compteurs.reduce((s, c) => s + c.nb, 0) }, ...compteurs];
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  const filtre = (v: string, set: (v: string) => void) => { set(v); setPage(1); };

  return (
    <div>
      <TitreActivite code={POST_TENSION} titre="Chantiers" aide="Les dalles de post-tension à suivre sur le terrain, en 11 étapes." />
      <div className="bande mb-4 flex flex-wrap gap-2">
        {onglets.map((o) => (
          <button key={o.etat} aria-pressed={etat === o.etat} onClick={() => filtre(o.etat, setEtat)}
            className={cn("flex min-h-9 cursor-pointer items-center gap-2 rounded-full border px-3.5 py-1.5 text-[13px] font-semibold",
              etat === o.etat ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            {o.label}
            <span className={cn("font-display text-[12px]", etat === o.etat ? "text-white/80" : "text-attenue")}>{o.nb}</span>
          </button>
        ))}
      </div>

      <BarreFiltres filtres={barre} className="mb-5">
        <div className="relative w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
          <Input type="search" className="h-11 pl-9 md:h-10" placeholder="Code, libellé ou ville du projet" aria-label="Recherche par code, libellé ou ville du projet" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        {data?.chefs && (
          <Select className="w-full md:w-auto" value={chef} onChange={(e) => filtre(e.target.value, setChef)} aria-label="Chef de chantier">
            <option value="">Chef de chantier : tous</option>
            {data.chefs.map((i) => <option key={i.id} value={i.id}>{i.nom}</option>)}
          </Select>
        )}
        {data && !data.peutAffecter && (
          <span className="text-[13px] text-secondaire">{aQualite(user, "chef_region") ? "Dalles des chantiers des chefs de chantier de votre région." : "Dalles des chantiers où vous êtes affecté."}</span>
        )}
        {data?.peutAffecter && (
          <Link href="/chantier/regions" className="inline-flex min-h-10 items-center gap-1.5 rounded-lg border border-bordure bg-white px-3 py-2 text-[13px] font-semibold hover:bg-fond md:ml-auto">
            <MapPinned size={15} />Régions
          </Link>
        )}
        <span className={cn(!data?.peutAffecter && "md:ml-auto")}><ChoixVue vue={vue} onChange={setVue} libelles={["Par chantier", "Par dalle"]} /></span>
      </BarreFiltres>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {parChantier && <ParChantier q={q} chef={chef} rev={rev} filtres={versApi(new URLSearchParams()).toString()} onSuivi={setSuivi} />}

      {!parChantier && (<>
      {/* Téléphone : une carte par dalle ; le tableau reste pour les écrans larges. */}
      <ul className="space-y-2 md:hidden">
        {data?.items.map((l) => (
          <li key={l.dalleId}>
            <div className="rounded-xl border border-bordure bg-white" style={lisere(l.projetCode)}>
              <button type="button" onClick={() => setSuivi({ projetId: l.projetId, dalleId: l.dalleId })}
                className="block w-full cursor-pointer px-4 pt-3 pb-2 text-left">
                <span className="flex items-center gap-2">
                  <span className="flex-1 font-display font-bold text-marine">{l.reference}</span>
                  <Badge ton={TON[l.etat]}>{l.etatLabel}</Badge>
                </span>
                <span className="mt-0.5 block font-semibold">{l.projetLibelle}</span>
                <span className="block text-[13px] text-secondaire">{[l.niveauLabel, l.surface > 0 ? formatSurface(l.surface) : null, l.ville].filter(Boolean).join(" · ")}</span>
                <span className="mt-2 flex items-center gap-2">
                  <Avancement faites={l.etapesFaites} large />
                  <span className="font-display text-[12px] font-bold text-secondaire">{l.etapesFaites}/11</span>
                </span>
                <span className="mt-1 block font-semibold">{l.etapesFaites >= 11 ? l.etapeLabel : `${l.etape}. ${l.etapeLabel}`}</span>
                {l.attente && <span className={cn("block text-[12px]", l.bloque ? "text-rouge-texte" : "text-secondaire")}>{l.attente}</span>}
              </button>
              <div className="flex items-center gap-1 border-t border-bordure px-2 py-1">
                <span className="min-w-0 flex-1 truncate px-2 text-[12px] text-secondaire">
                  {l.chefs.length === 0 ? "Aucun chef de chantier" : l.chefs.map((c) => c.nom).join(", ")}
                </span>
                <button type="button" aria-label={`Chefs de chantier du projet ${l.projetCode}`} onClick={() => setEquipe(l.projetId)}
                  className="flex h-11 w-11 cursor-pointer items-center justify-center rounded-lg text-secondaire hover:bg-neutre-fond"><Users size={18} /></button>
                <button type="button" aria-label={`Dépenses du chantier ${l.projetCode}`} onClick={() => setDepenses(l)}
                  className="flex h-11 w-11 cursor-pointer items-center justify-center rounded-lg text-secondaire hover:bg-neutre-fond"><Wallet size={18} /></button>
              </div>
            </div>
          </li>
        ))}
      </ul>

      <div className="max-md:hidden overflow-x-auto rounded-xl border border-bordure bg-white">
        <table className="w-full text-left">
          <thead className="whitespace-nowrap border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-4 py-3 font-semibold">Dalle</th>
              <th className="px-4 py-3 font-semibold">Projet</th>
              <th className="px-4 py-3 font-semibold">Niveau</th>
              <th className="px-4 py-3 font-semibold">Étape en cours</th>
              <th className="px-4 py-3 font-semibold">Chefs de chantier</th>
              <th className="px-4 py-3 font-semibold">État</th>
              <th className="px-4 py-3" aria-label="Actions" />
            </tr>
          </thead>
          <tbody>
            {data?.items.map((l) => (
              <tr key={l.dalleId} tabIndex={0} onClick={() => setSuivi({ projetId: l.projetId, dalleId: l.dalleId })} style={lisere(l.projetCode)}
                onKeyDown={(ev) => { if (ev.key === "Enter" && ev.target === ev.currentTarget) setSuivi({ projetId: l.projetId, dalleId: l.dalleId }); }}
                className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                <td className="whitespace-nowrap px-4 py-3 font-display font-bold text-marine">{l.reference}</td>
                <td className="min-w-[200px] px-4 py-3">
                  <div className="font-semibold">{l.projetLibelle}</div>
                  {l.ville && <div className="text-[13px] text-secondaire">{l.ville}</div>}
                </td>
                <td className="whitespace-nowrap px-4 py-3 text-secondaire">
                  {l.niveauLabel}{l.surface > 0 && <div className="text-[12px]">{formatSurface(l.surface)}</div>}
                </td>
                <td className="min-w-[220px] px-4 py-3">
                  <div className="flex items-center gap-2">
                    <Avancement faites={l.etapesFaites} />
                    <span className="font-display text-[12px] font-bold text-secondaire">{l.etapesFaites}/11</span>
                  </div>
                  <div className="mt-1 font-semibold">{l.etapesFaites >= 11 ? l.etapeLabel : `${l.etape}. ${l.etapeLabel}`}</div>
                  {l.attente && <div className={cn("text-[12px]", l.bloque ? "text-rouge-texte" : "text-secondaire")}>{l.attente}</div>}
                </td>
                <td className="px-4 py-3">{l.chefs.length === 0 ? <span className="text-secondaire">Aucun</span> : l.chefs.map((c) => c.nom).join(", ")}</td>
                <td className="whitespace-nowrap px-4 py-3"><Badge ton={TON[l.etat]}>{l.etatLabel}</Badge></td>
                <td className="whitespace-nowrap px-4 py-3 text-right">
                  <div className="flex justify-end gap-1">
                    <button type="button" title="Chefs de chantier du projet" aria-label={`Chefs de chantier du projet ${l.projetCode}`}
                      onClick={(ev) => { ev.stopPropagation(); setEquipe(l.projetId); }}
                      className="cursor-pointer rounded-lg p-2 text-secondaire hover:bg-neutre-fond hover:text-texte"><Users size={16} /></button>
                    <button type="button" title="Dépenses du chantier" aria-label={`Dépenses du chantier ${l.projetCode}`}
                      onClick={(ev) => { ev.stopPropagation(); setDepenses(l); }}
                      className="cursor-pointer rounded-lg p-2 text-secondaire hover:bg-neutre-fond hover:text-texte"><Wallet size={16} /></button>
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {!data && !erreur && <AttenteLignes />}
      </div>
      {data && data.items.length === 0 && (
          <div className="mt-2 rounded-xl border border-bordure bg-white px-6 py-14 text-center md:mt-[-1px]">
            <div className="font-display font-bold">Aucune dalle ne correspond</div>
            <div className="text-secondaire">
              {data.peutAffecter ? "Modifiez la recherche ou les filtres."
                : aQualite(user, "chef_region") ? "Aucun chantier dans votre région pour l'instant : le responsable des chantiers rattache les chefs de chantier aux régions et les affecte aux projets."
                : "Vous n'êtes affecté à aucun chantier pour l'instant : le responsable des chantiers affecte les chefs de chantier aux projets."}
            </div>
          </div>
        )}
      {!data && !erreur && <div className="md:hidden"><AttenteLignes /></div>}

      {data && (
        <div className="mt-4 flex flex-wrap items-center justify-between gap-3 text-[13px] text-secondaire">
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

      {suivi && <SuiviDalle projetId={suivi.projetId} dalleId={suivi.dalleId} onClose={() => { setSuivi(null); charger(); setRev((r) => r + 1); }} onChange={() => charger()} />}

      {equipe && <ChefsDuProjet projetId={equipe} personnes={data?.chefs ?? []} onClose={() => { setEquipe(null); charger(); }} />}

      {depenses && (
        <Sheet large open onOpenChange={(o) => !o && setDepenses(null)} title={`Dépenses du chantier ${depenses.projetCode}`} description={depenses.projetLibelle}>
          <DepensesProjet projetId={depenses.projetId} />
        </Sheet>
      )}
    </div>
  );
}

/** Onze traits, un par étape : pleins quand l'étape est faite. */
function Avancement({ faites, large }: { faites: number; large?: boolean }) {
  return (
    <span className={cn("flex items-center gap-0.5", large && "flex-1 gap-[3px]")} aria-hidden>
      {Array.from({ length: 11 }, (_, i) => <span key={i} className={cn("h-2 rounded-sm", large ? "flex-1" : "w-2.5", i < faites ? "bg-[#1e9e58]" : "bg-bordure")} />)}
    </span>
  );
}

function ChefsDuProjet({ projetId, personnes, onClose }: { projetId: string; personnes: Personne[]; onClose: () => void }) {
  const [d, setD] = useState<Chefs | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [lancement, setLancement] = useState(aujourdhui());

  useEffect(() => {
    api<Chefs>(`/chantier/projets/${projetId}/chefs`).then(setD).catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [projetId]);

  // Charge des chefs de chantier proposés (décidé le 2026-12-14), lue quand on peut affecter.
  const [charges, rechargerCharges] = useCharge(d?.peutAffecter ? "chef_chantier" : null);

  async function agir(chemin: string, corps?: object, method = "POST") {
    setEnvoi(true); setErreur("");
    try { setD(await api<Chefs>(`/chantier/projets/${projetId}/${chemin}`, { method, body: JSON.stringify(corps ?? {}) })); rechargerCharges(); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Action impossible."); }
    finally { setEnvoi(false); }
  }

  const libres = d ? trierParCharge(personnes.filter((i) => !d.chefs.some((x) => x.userId === i.id)), charges) : [];

  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title={d ? `Chefs de chantier du projet ${d.projetCode}` : "Chefs de chantier du projet"}
      description={d ? `${d.projetLibelle}. Un chef de chantier affecté suit toutes les dalles du projet.` : undefined}
      footer={<Button variant="outline" onClick={onClose}>Fermer</Button>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {!d ? (!erreur && <AttenteFiche className="border-0 p-0" />) : (
        <div className="space-y-5">
          {d.chefs.length === 0 ? (
            <p className="text-[13px] text-secondaire">
              Aucun chef de chantier n&apos;est affecté. {d.peutAffecter ? "Choisissez-en un ci-dessous." : "Le responsable des chantiers, le chef de projet ou le directeur affecte les chefs de chantier."}
            </p>
          ) : (
            <ul className="flex flex-wrap gap-2">
              {d.chefs.map((i) => (
                <li key={i.userId} className="flex items-center gap-1.5 rounded-full border border-bordure-forte bg-fond py-1 pl-3 pr-1.5 text-[13px] font-semibold">
                  {i.nom}
                  <span className="font-normal text-secondaire">depuis le {formatDate(i.depuis)} ·{" "}
                    <Lancement date={i.lancement} modifiable={d.peutAffecter} onEnregistrer={(date) => agir(`chefs/${i.userId}/lancement`, { date }, "PUT")} />
                  </span>
                  {d.peutAffecter ? (
                    <button type="button" disabled={envoi} aria-label={`Retirer ${i.nom} du chantier`} title="Retirer du chantier"
                      onClick={() => agir(`chefs/${i.userId}/retirer`)}
                      className="cursor-pointer rounded-full p-1 text-secondaire hover:bg-rouge-fond hover:text-rouge-texte"><X size={14} /></button>
                  ) : <span className="w-1.5" />}
                </li>
              ))}
            </ul>
          )}
          {d.peutAffecter && libres.length > 0 && (
            <div>
              <ChampLancement className="mb-2" valeur={lancement} onChange={setLancement} />
              <Select className="w-full max-w-full sm:w-auto" value="" disabled={envoi} aria-label="Affecter un chef de chantier"
                onChange={(ev) => { if (ev.target.value) agir("chefs", { userId: ev.target.value, lancement }); }}>
                <option value="">Affecter un chef de chantier</option>
                {libres.map((i) => <option key={i.id} value={i.id}>{libelleCharge(i.nom, charges?.get(i.id))}</option>)}
              </Select>
              {charges && <p className="mt-1 text-[12px] text-attenue">{AIDE_CHARGE}</p>}
            </div>
          )}
          {d.historique.some((h) => h.fin) && (
            <div>
              <h3 className="text-[14px] font-bold">Historique</h3>
              <ul className="mt-1 divide-y divide-bordure text-[13px]">
                {d.historique.map((h, i) => (
                  <li key={i} className="py-1.5">
                    <span className="font-semibold">{h.nom}</span>, du {formatDate(h.debut)} {h.fin ? `au ${formatDate(h.fin)}` : "à aujourd'hui"}, lancé le {formatDate(h.lancement)}
                  </li>
                ))}
              </ul>
            </div>
          )}
        </div>
      )}
    </Modal>
  );
}
