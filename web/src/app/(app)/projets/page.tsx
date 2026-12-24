"use client";

import Link from "next/link";
import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { Plus, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { dirigeLeDessin, peutGererProjets, peutSupprimerEngage, peutSupprimerProjet, useAuth } from "@/lib/auth";
import { cn, formatDate, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { BarreFiltres, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { AttenteLignes } from "@/components/ui/attente";
import { ProjetSheet, type PreremplissageAffaire } from "./projet-sheet";
import { SupprimerProjet } from "./suppression";
import { TON_STATUT, type ProjetDetail, type ProjetListe, type Referentiel } from "./types";
import { useActualisation } from "@/lib/temps-reel";
import { useActivites } from "@/lib/activites";
import { BadgeActivite } from "@/components/badge-activite";
import { BadgeEntite } from "@/components/badge-entite";
import { useThemesEntite } from "@/lib/themes-entite";

const PAGE = 20;
const ANNEE = new Date().getFullYear();

/** L'adresse porte le filtre de statut (lien du tableau de bord) et la demande de création (recherche globale). */
export default function ProjetsPage() {
  return <Suspense fallback={null}><Projets /></Suspense>;
}

/** Ingénieurs du projet sur une ligne par rôle : « Devis : X » puis « Exécution : Y », l'étiquette en petit texte gris. */
function Ingenieurs({ texte }: { texte: string | null }) {
  if (!texte) return <>Non assigné</>;
  return (
    <>
      {texte.split(" · ").map((part) => {
        const i = part.indexOf(" : ");
        if (i < 0) return <div key={part}>{part}</div>;
        return <div key={part}><span className="text-[11px] text-attenue">{part.slice(0, i)} : </span>{part.slice(i + 3)}</div>;
      })}
    </>
  );
}

function Projets() {
  const { user } = useAuth();
  const router = useRouter();
  const adresse = useSearchParams();
  const ecriture = peutGererProjets(user);
  const suppression = peutSupprimerProjet(user);
  const [ref, setRef] = useState<Referentiel | null>(null);
  const [statut, setStatut] = useState(adresse.get("statut") ?? "");
  const activites = useActivites();
  const { lisere } = useThemesEntite();
  // Le dessinateur en chef voit tout ce qui attend des plans, quelle que soit l'année du projet.
  const [annee, setAnnee] = useState(dirigeLeDessin(user) ? "" : String(ANNEE));
  const [supprimes, setSupprimes] = useState(false);
  const [saisie, setSaisie] = useState("");
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<ProjetListe | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
  // Filtres par colonne (décidé le 2026-12-17), gardés dans l'adresse et appliqués par l'API.
  const colonnes = useMemo<ColonneFiltre[]>(() => [
    { cle: "activite", libelle: "Type", type: "choix", options: activites.map((a) => ({ valeur: a.code, libelle: a.libelle })) },
    { cle: "code", libelle: "Code", type: "texte" },
    { cle: "libelle", libelle: "Libellé", type: "texte" },
    { cle: "client", libelle: "Client", type: "texte" },
    { cle: "ville", libelle: "Ville", type: "texte" },
    { cle: "dateCreation", libelle: "Créé le", type: "date" },
    { cle: "entite", libelle: "Entité", type: "choix", options: (ref?.entites ?? []).map((e) => ({ valeur: e.code, libelle: e.label })) },
    { cle: "type", libelle: "Construction", type: "choix", options: (ref?.types ?? []).map((t) => ({ valeur: t.code, libelle: t.label })) },
    { cle: "ingenieur", libelle: "Ingénieur", type: "texte" },
    { cle: "bloque", libelle: "Bloqué", type: "booleen" },
    { cle: "dalles", libelle: "Nombre de dalles", type: "nombre" },
    { cle: "surface", libelle: "Surface (m²)", type: "nombre" },
  ], [activites, ref]);
  const allerPremierePage = useCallback(() => setPage(1), []);
  const filtres = useFiltres(colonnes, allerPremierePage);
  const { versApi } = filtres;

  useEffect(() => { api<Referentiel>("/projets/referentiel").then(setRef).catch(() => undefined); }, []);

  // « Nouveau projet » lancé depuis la recherche globale : la fiche de création s'ouvre, puis l'adresse est nettoyée.
  // Depuis une affaire commerciale (demande d'étude, D8, « &affaire= ») : le projet est prérempli avec l'affaire, puis s'y lie à la création.
  const demandeCreation = adresse.get("nouveau") === "1";
  const affaireDemandee = adresse.get("affaire");
  const [prerempli, setPrerempli] = useState<(PreremplissageAffaire & { affaireId: string }) | null>(null);
  const [erreurAffaire, setErreurAffaire] = useState("");
  const [lienEchoue, setLienEchoue] = useState<{ projetId: string; projetCode: string; affaireId: string; affaireCode: string; message: string } | null>(null);
  useEffect(() => {
    if (!demandeCreation || !ecriture) return;
    router.replace("/projets");
    if (!affaireDemandee) { setCreation(true); return; }
    type DemandeEtude = { affaireId: string; code: string; entite: string; clientId: string | null; client: string; libelle: string; ville: string | null; adresse: string | null; commercialId: string | null };
    api<DemandeEtude>(`/commercial/affaires/${affaireDemandee}/demande-etude`)
      .then((d) => {
        if (!d.clientId) { setErreurAffaire(`Le client de l'affaire ${d.code} est encore un prospect : sa fiche doit être rattachée à un partenaire avant de créer le projet.`); return; }
        setPrerempli({ affaireId: d.affaireId, affaireCode: d.code, libelle: d.libelle, clientId: d.clientId, client: d.client, entite: d.entite, ville: d.ville, adresse: d.adresse, commercialId: d.commercialId });
        setCreation(true);
      })
      .catch((e) => setErreurAffaire(e instanceof ApiError && e.status === 404 ? "Cette affaire n'est pas accessible : le projet ne peut pas être créé depuis elle." : "L'affaire n'a pas pu être lue."));
  }, [demandeCreation, affaireDemandee, ecriture, router]);

  /** Projet créé depuis une affaire : il s'y lie ; si le lien échoue, le projet existe et l'affaire proposera de le lier (réserve L2). */
  async function projetCree(p: ProjetDetail) {
    const a = prerempli;
    if (!a) { router.push(`/projets/${p.id}`); return; }
    try {
      await api(`/commercial/affaires/${a.affaireId}/liens`, { method: "POST", body: JSON.stringify({ type: "projet", cibleId: p.id }) });
      router.push(`/projets/${p.id}`);
    } catch (e) {
      setCreation(false); setPrerempli(null);
      setLienEchoue({ projetId: p.id, projetCode: p.code, affaireId: a.affaireId, affaireCode: a.affaireCode, message: e instanceof ApiError ? e.message : "Le lien a échoué." });
      charger();
    }
  }

  useEffect(() => {
    const t = setTimeout(() => { setQ(saisie.trim()); setPage(1); }, 300);
    return () => clearTimeout(t);
  }, [saisie]);

  const charger = useCallback(async () => {
    try {
      const p = versApi(new URLSearchParams({ page: String(page), pageSize: String(PAGE), liste: "true", supprimes: String(supprimes) }));
      if (statut) p.set("statut", statut);
      if (annee) p.set("annee", annee);
      if (q) p.set("q", q);
      setData(await api<ProjetListe>(`/projets?${p}`));
      setErreur("");
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Chargement impossible.");
    }
  }, [page, statut, versApi, annee, q, supprimes]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation((s) => s.some((x) => x.startsWith("projet:") || x === "type:Dalle" || x === "type:EtapeDalle" || x === "type:VersionPlan"), () => { charger(); }, { forcer: true });

  useEffect(() => { charger(); }, [charger]);

  const compteurs = data?.compteurs ?? [];
  const onglets = [{ statut: "", label: "Tous", nb: compteurs.reduce((s, c) => s + c.nb, 0) }, ...compteurs];
  const pages = data ? Math.max(1, Math.ceil(data.total / PAGE)) : 1;
  const filtre = (v: string, set: (v: string) => void) => { set(v); setPage(1); };

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="bande flex flex-wrap gap-2 max-md:w-[calc(100%+2rem)]">
          {onglets.map((o) => (
            <button key={o.statut} aria-pressed={statut === o.statut} onClick={() => filtre(o.statut, setStatut)}
              className={cn("flex min-h-9 cursor-pointer items-center gap-2 rounded-full border px-3.5 py-1.5 text-[13px] font-semibold",
                statut === o.statut ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
              {o.label}
              <span className={cn("font-display text-[12px]", statut === o.statut ? "text-white/80" : "text-attenue")}>{o.nb}</span>
            </button>
          ))}
        </div>
        {/* Téléphone : bouton flottant au-dessus de la barre du bas. */}
        {ecriture && <Button className="ml-auto max-md:fixed max-md:bottom-[calc(72px+max(env(safe-area-inset-bottom),8px))] max-md:right-4 max-md:z-20 max-md:h-12 max-md:rounded-full max-md:px-5 max-md:shadow-lg" onClick={() => setCreation(true)}><Plus size={16} />Nouveau projet</Button>}
      </div>

      <BarreFiltres filtres={filtres} className="mb-5">
        <div className="relative w-full md:max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
          <Input type="search" className="h-11 pl-9 md:h-10" placeholder="Code, libellé, client ou ville" value={saisie} onChange={(e) => setSaisie(e.target.value)} />
        </div>
        <Select className="w-auto max-md:flex-1" value={annee} onChange={(e) => filtre(e.target.value, setAnnee)} aria-label="Période">
          <option value={ANNEE}>Période : {ANNEE}</option>
          <option value={ANNEE - 1}>{ANNEE - 1}</option>
          <option value="">Toutes</option>
        </Select>
        <label className="ml-auto flex min-h-10 cursor-pointer items-center gap-2 text-[13px] font-semibold text-secondaire">
          <input type="checkbox" className="h-4 w-4 accent-marine" checked={supprimes}
            onChange={(e) => { setSupprimes(e.target.checked); setPage(1); }} />
          Projets supprimés
        </label>
      </BarreFiltres>

      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {erreurAffaire && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreurAffaire}</div>}
      {lienEchoue && (
        <div role="alert" className="mb-4 rounded-lg border border-orange-texte/40 bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
          <p className="font-semibold">Le projet {lienEchoue.projetCode} est créé, mais il n&apos;a pas pu être lié à l&apos;affaire {lienEchoue.affaireCode} : {lienEchoue.message}</p>
          <p className="mt-1">Le commercial de l&apos;affaire le retrouvera dans « Lier une pièce existante » de l&apos;affaire.</p>
          <p className="mt-2 flex flex-wrap gap-4 font-semibold">
            <Link href={`/projets/${lienEchoue.projetId}`} className="underline">Ouvrir le projet</Link>
            <Link href={`/commercial/affaires/${lienEchoue.affaireId}`} className="underline">Ouvrir l&apos;affaire</Link>
            <button type="button" className="cursor-pointer underline" onClick={() => setLienEchoue(null)}>Fermer</button>
          </p>
        </div>
      )}

      {data?.limiteAuxPlans && (
        <p className="mb-4 rounded-lg bg-marine/5 px-4 py-3 text-[13px] text-secondaire">Seuls s&apos;affichent les projets qui attendent des plans d&apos;exécution, leur envoi au bureau de contrôle ou sa réponse. Les autres s&apos;ouvrent par la recherche générale, la loupe de l&apos;en-tête.</p>
      )}

      {/* Téléphone : une carte par projet. */}
      <ul className="space-y-2 md:hidden">
        {data?.items.map((p) => (
          <li key={p.id} className={cn("relative rounded-xl border border-bordure bg-white", p.supprime && "bg-fond")} style={lisere(p.entite)}>
            <Link href={`/projets/${p.id}`} className="block px-4 py-3">
              <span className="mb-1.5 flex flex-wrap items-center gap-1.5"><BadgeActivite code={p.activite} activites={activites} /><BadgeEntite entite={p.entite} /></span>
              <span className="flex items-center gap-2 pr-8">
                <span className={cn("flex-1 font-display text-[13px] font-bold", p.supprime ? "text-secondaire" : "text-marine")}>{p.code}</span>
                <Badge plein ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>
                {p.bloque && <Badge ton="rouge">Bloqué</Badge>}
              </span>
              <span className="mt-0.5 block font-semibold">{p.libelle}</span>
              <span className="block text-[13px] text-secondaire">{[p.supprime ? p.suppressionInfo : p.client, p.ville].filter(Boolean).join(" · ")}</span>
              <span className="mt-2 flex items-center gap-2 text-[12px] text-secondaire">
                {p.nbDalles > 0 && (
                  <span className="h-1.5 flex-1 overflow-hidden rounded-full bg-neutre-fond" aria-hidden>
                    <span className={cn("block h-full rounded-full", p.dallesRealisees >= p.nbDalles ? "bg-vert-texte" : "bg-marine")}
                      style={{ width: `${Math.min(100, p.dallesRealisees / p.nbDalles * 100)}%` }} />
                  </span>
                )}
                <span className={p.nbDalles > 0 ? "" : "flex-1"}>{p.dallesRealisees} sur {p.nbDalles} dalle{p.nbDalles > 1 ? "s" : ""} · {formatSurface(p.surface)}</span>
              </span>
              <span className="mt-1 block text-[12px] text-secondaire">{[p.typeLabel, p.ingenieurs || "Ingénieurs non assignés"].filter(Boolean).join(" · ")}</span>
            </Link>
            {suppression && !p.supprime && <span className="absolute right-2 top-2"><SupprimerProjet projet={p} direction={peutSupprimerEngage(user)} onSupprime={charger} /></span>}
          </li>
        ))}
      </ul>

      <div className={cn("overflow-x-auto rounded-xl border border-bordure bg-white", data && data.items.length > 0 && "max-md:hidden")}>
        <table className="w-full text-left max-md:hidden">
          <thead className="whitespace-nowrap border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-2.5 py-3 font-semibold">Type</th>
              <th className="px-2.5 py-3 font-semibold">Code</th>
              <th className="px-2.5 py-3 font-semibold">Libellé et client</th>
              <th className="px-2.5 py-3 font-semibold">Ville</th>
              <th className="hidden px-2.5 py-3 font-semibold min-[1280px]:table-cell">Créé le</th>
              <th className="px-2.5 py-3 font-semibold">Entité</th>
              <th className="hidden px-2.5 py-3 font-semibold min-[1280px]:table-cell">Construction</th>
              <th className="px-2.5 py-3 font-semibold">Ingénieurs</th>
              <th className="px-2.5 py-3 font-semibold">Statut</th>
              <th className="px-2.5 py-3 text-right font-semibold">Dalles</th>
              <th className="px-2.5 py-3 text-right font-semibold">Surface</th>
              {suppression && <th className="w-10" aria-label="Actions" />}
            </tr>
          </thead>
          <tbody>
            {data?.items.map((p) => (
              <tr key={p.id} onClick={() => router.push(`/projets/${p.id}`)} style={lisere(p.entite)}
                className={cn("cursor-pointer border-b border-bordure last:border-0 hover:bg-fond", p.supprime && "bg-fond text-secondaire")}>
                <td className="whitespace-nowrap px-2.5 py-3"><BadgeActivite code={p.activite} activites={activites} /></td>
                <td className={cn("whitespace-nowrap px-2.5 py-3 font-display font-bold", p.supprime ? "text-secondaire" : "text-marine")}>{p.code}</td>
                <td className="min-w-[150px] px-2.5 py-3">
                  <div className="font-semibold">{p.libelle}</div>
                  <div className="text-[13px] text-secondaire">{p.supprime ? p.suppressionInfo : p.client}</div>
                </td>
                <td className="max-w-[110px] px-2.5 py-3 text-secondaire">{p.ville}</td>
                <td className="hidden whitespace-nowrap px-2.5 py-3 font-display text-secondaire min-[1280px]:table-cell">{formatDate(p.dateCreation)}</td>
                <td className="whitespace-nowrap px-2.5 py-3"><BadgeEntite entite={p.entite} /></td>
                <td className="hidden max-w-[120px] px-2.5 py-3 text-secondaire min-[1280px]:table-cell">{p.typeLabel}</td>
                <td className="px-2.5 py-3 text-[13px] text-secondaire"><Ingenieurs texte={p.ingenieurs} /></td>
                <td className="whitespace-nowrap px-2.5 py-3">
                  <Badge plein ton={TON_STATUT[p.statut] ?? "neutre"}>{p.statutLabel}</Badge>
                  {p.bloque && <Badge ton="rouge" className="ml-1.5">Bloqué</Badge>}
                </td>
                <td className="whitespace-nowrap px-2.5 py-3 text-right font-display">
                  {p.dallesRealisees} sur {p.nbDalles}
                  {/* Part des dalles réalisées : lisible d'un coup d'oeil dans la liste. */}
                  {p.nbDalles > 0 && (
                    <span className="ml-auto mt-1.5 block h-1 w-20 overflow-hidden rounded-full bg-neutre-fond" aria-hidden>
                      <span className={cn("block h-full rounded-full", p.dallesRealisees >= p.nbDalles ? "bg-vert-texte" : "bg-marine")}
                        style={{ width: `${Math.min(100, p.dallesRealisees / p.nbDalles * 100)}%` }} />
                    </span>
                  )}
                </td>
                <td className="whitespace-nowrap px-2.5 py-3 text-right font-display">{formatSurface(p.surface)}</td>
                {suppression && <td className="w-10 py-3 pr-2.5">{!p.supprime && <SupprimerProjet projet={p} direction={peutSupprimerEngage(user)} onSupprime={charger} />}</td>}
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.items.length === 0 && (
          <div className="px-6 py-14 text-center">
            <div className="font-display font-bold">Aucun projet ne correspond</div>
            <div className="text-secondaire">Modifiez la recherche ou les filtres.</div>
          </div>
        )}
        {!data && !erreur && <AttenteLignes />}
      </div>

      {data && (
        <div className="mt-4 flex items-center justify-between gap-3 text-[13px] text-secondaire">
          <span>{data.total} {supprimes ? "projet(s) supprimé(s), en lecture seule" : "projet(s)"}</span>
          {data.total > PAGE && (
            <span className="flex items-center gap-3">
              Page {page} sur {pages}
              <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
              <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
            </span>
          )}
        </div>
      )}

      {creation && ref && (
        <ProjetSheet projet={null} referentiel={ref} prerempli={prerempli} onClose={() => { setCreation(false); setPrerempli(null); }}
          onSaved={projetCree} />
      )}
    </div>
  );
}
