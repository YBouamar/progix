"use client";

import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, OPTIONS_SOCIETES, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { api, ApiError } from "@/lib/api";
import { cn, dansIntervalle, filtrerDecimal, formatDate, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { SuiviDalle } from "../projets/[id]/suivi";
import { useActualisation } from "@/lib/temps-reel";
import { ChoixVue, Colonnes, useVue } from "@/components/colonnes";
import { peut, useAuth } from "@/lib/auth";
import { TYPES_MOUVEMENT } from "@/lib/negoce";
import { useThemesEntite } from "@/lib/themes-entite";
import { BadgeEntite } from "@/components/badge-entite";
import { Receptions, useReceptions } from "./receptions";
import { citerDalle, NomDalle } from "@/components/dalle";

type Commande = {
  commandeId: string | null; numero: number; modifiee: boolean;
  dalleId: string; projetId: string; reference: string; emplacement: string; projet: string; entite: string; demandee: string | null;
  contenu: string; validations: string; etat: string; etatLabel: string;
};
type Commandes = { compteurs: { etat: string; label: string; nb: number }[]; commandes: Commande[] };
/** Article du stock unique de post-tension : quantité dans l'unité du stock (tonnes pour le toron, avec l'équivalent en mètres). */
type Article = { code: string; article: string; unite: string; restant: number; metres: number | null; seuil: number; bas: boolean };
type MouvementStock = { date: string; jour: string; article: string; type: string; quantite: number; unite: string; piece: string | null; motif: string | null; par: string };
type Stock = { entite: string; articles: Article[]; mouvements: MouvementStock[] };

/** Étape suivante du cycle d'une commande : à préparer, préparée, envoyée au chantier, reçue au chantier. */
const SUIVANT: Record<string, [string, string]> = { a_preparer: ["preparee", "Marquer préparée"], preparee: ["envoyee", "Marquer envoyée"], envoyee: ["recue", "Marquer reçue"] };
const n0 = (n: number) => n.toLocaleString("fr-FR", { maximumFractionDigits: 2 }).replace(/[  ]/g, " ");
const signe = (n: number) => `${n > 0 ? "+ " : n < 0 ? "− " : ""}${n0(Math.abs(n))}`;

/** L'adresse porte les filtres par colonne des commandes. */
export default function LogistiquePage() {
  return <Suspense fallback={null}><Logistique /></Suspense>;
}

/** Filtres par colonne des commandes usine (décidé le 2026-12-17), sur la liste chargée, en plus de la période de demande. */
const COLONNES_COMMANDES: ColonneFiltre<Commande>[] = [
  { cle: "dalle", libelle: "Dalle", type: "texte", valeur: (c) => c.reference },
  { cle: "nomProjet", libelle: "Projet", type: "texte", valeur: (c) => c.projet },
  { cle: "societe", libelle: "Entité", type: "choix", options: OPTIONS_SOCIETES, valeur: (c) => c.entite },
  { cle: "numero", libelle: "Numéro de commande", type: "nombre", valeur: (c) => (c.etat === "a_commander" ? null : c.numero) },
  { cle: "contenu", libelle: "Contenu", type: "texte", valeur: (c) => c.contenu },
  { cle: "validations", libelle: "Validations", type: "texte", valeur: (c) => c.validations },
  { cle: "modifiee", libelle: "Modifiée", type: "booleen", valeur: (c) => c.modifiee },
];

function Logistique() {
  const [onglet, setOnglet] = useState<"receptions" | "commandes" | "stock" | "synthese">("commandes");
  // Coffrages à réceptionner : l'onglet n'existe que pour les fonctions qui les réceptionnent (2026-12-25).
  const { vue: receptions, charger } = useReceptions();
  // Avis de la cloche, tableau de bord : la réception de cette dalle s'ouvre d'office.
  const router = useRouter(), chemin = usePathname();
  const params = useSearchParams();
  const demandee = params.get("reception"), arrivee = !!demandee || params.get("onglet") === "receptions";
  useEffect(() => { if (arrivee) setOnglet("receptions"); }, [arrivee, demandee]);
  const onglets = [["commandes", "Commandes usine"], ["stock", "État de stock"], ["synthese", "Synthèse annuelle"]] as [typeof onglet, string][];
  if (receptions?.voit) onglets.unshift(["receptions", "Réceptions de coffrage"]);
  return (
    <div>
      <div className="bande mb-5 flex gap-6 border-b border-bordure">
        {onglets.map(([id, label]) => (
          <button key={id} role="tab" aria-selected={onglet === id} onClick={() => setOnglet(id)}
            className={cn("-mb-px cursor-pointer whitespace-nowrap border-b-2 pb-2.5 text-[14px] font-semibold", onglet === id ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {label}{id === "receptions" && receptions!.dalles.length > 0 && <span className="ml-1.5 rounded-full bg-gaine px-1.5 py-0.5 font-display text-[11px] font-bold text-marine">{receptions!.dalles.length}</span>}
          </button>
        ))}
      </div>
      {onglet === "receptions" ? receptions && <Receptions vue={receptions} demandee={demandee} onFermer={() => { if (demandee) router.replace(chemin); }} onChange={charger} />
        : onglet === "commandes" ? <CommandesUsine /> : onglet === "stock" ? <EtatStock /> : <SyntheseAnnuelle />}
    </div>
  );
}

function CommandesUsine() {
  const { lisere } = useThemesEntite();
  const router = useRouter();
  const [etat, setEtat] = useState("");
  const [data, setData] = useState<Commandes | null>(null);
  const [erreur, setErreur] = useState("");
  const [filtreDate, setFiltreDate] = useState({ du: "", au: "" });
  // Dalle dont on crée la commande : le suivi de la dalle s'ouvre ici, sans passer par la fiche du projet.
  const [suivi, setSuivi] = useState<Commande | null>(null);
  const ouvrir = (c: Commande) => (c.etat === "a_commander" || !c.commandeId ? setSuivi(c) : router.push(`/logistique/${c.commandeId}`));

  const charger = useCallback(() => {
    api<Commandes>(`/logistique/commandes${etat ? `?etat=${etat}` : ""}`).then((r) => { setData(r); setErreur(""); })
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [etat]);
  // Mises à jour en direct : la liste se relit quand une donnée qu'elle affiche est enregistrée, ici ou ailleurs.
  useActualisation(["type:CommandeUsine", "type:ArticleStock", "type:MouvementStock", "type:EtapeDalle", "type:Accessoire"], () => { charger(); }, { forcer: true });
  useEffect(() => { charger(); }, [charger]);

  const barre = useFiltres(COLONNES_COMMANDES);
  const commandesFiltrees = useMemo(
    // Une commande à créer n'a pas encore de date de demande : le filtre par date ne la masque pas.
    () => filtrerLignes(data?.commandes, barre).filter((c) => c.etat === "a_commander" || dansIntervalle(c.demandee, filtreDate.du, filtreDate.au)),
    [data, filtreDate, barre],
  );
  const dateFiltreActif = !!(filtreDate.du || filtreDate.au) || barre.nbActifs > 0;

  async function changer(c: Commande, etat: string) {
    try {
      await api(`/logistique/commandes/${c.commandeId}/etat`, { method: "POST", body: JSON.stringify({ etat }) });
      charger();
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Action impossible.");
    }
  }

  const compteurs = data?.compteurs ?? [];
  const onglets = [{ etat: "", label: "Toutes", nb: compteurs.reduce((s, c) => s + c.nb, 0) }, ...compteurs];
  // Vue en colonnes : une colonne par étape du cycle d'une commande ; un état choisi affiche la liste.
  const [vue, setVue] = useVue("logistique");
  const enColonnes = vue === "colonnes" && !etat;
  const COLONNES: { cle: string; titre: string; aide: string; couleur: string; max?: number }[] = [
    { cle: "a_commander", titre: "À créer", aide: "Commande usine à saisir", couleur: "#4c3aa8" },
    { cle: "attente", titre: "En validation", aide: "Validations attendues avant préparation", couleur: "#d93636" },
    { cle: "a_preparer", titre: "À préparer", aide: "À préparer à l'usine", couleur: "#f2913d" },
    { cle: "preparee", titre: "Préparée", aide: "Prête à partir", couleur: "#8f9bd0" },
    { cle: "envoyee", titre: "Envoyée", aide: "En route ou livrée, réception à déclarer", couleur: "#1b2a6b" },
    { cle: "recue", titre: "Reçue", aide: "Réceptionnée au chantier (les plus récentes)", couleur: "#136b3a", max: 8 },
  ];

  return (
    <div>
      <div className="bande mb-4 flex flex-wrap gap-2">
        {onglets.map((o) => (
          <button key={o.etat} aria-pressed={etat === o.etat} onClick={() => setEtat(o.etat)}
            className={cn("flex cursor-pointer items-center gap-2 rounded-full border px-3.5 py-1.5 text-[13px] font-semibold",
              etat === o.etat ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            {o.label}<span className={cn("font-display text-[12px]", etat === o.etat ? "text-white/80" : "text-attenue")}>{o.nb}</span>
          </button>
        ))}
      </div>
      <BarreFiltres filtres={barre}>
      <div className="flex flex-wrap items-end gap-2 max-md:w-full">
        <Field label="Demandée du"><Input type="date" className="h-9 w-40" value={filtreDate.du} onChange={(e) => setFiltreDate({ ...filtreDate, du: e.target.value })} /></Field>
        <Field label="au"><Input type="date" className="h-9 w-40" value={filtreDate.au} onChange={(e) => setFiltreDate({ ...filtreDate, au: e.target.value })} /></Field>
        {(filtreDate.du || filtreDate.au) && <Button size="sm" variant="ghost" onClick={() => setFiltreDate({ du: "", au: "" })}>Réinitialiser</Button>}
      </div>
        <span className="ml-auto"><ChoixVue vue={vue} onChange={setVue} /></span>
      </BarreFiltres>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {enColonnes && (
        <Colonnes<Commande>
          colonnes={COLONNES.map((c) => {
            const items = data ? commandesFiltrees.filter((x) => x.etat === c.cle).sort((a, b) => (b.demandee ?? "").localeCompare(a.demandee ?? "")) : null;
            return { ...c, items: items ? items.slice(0, c.max ?? 20) : null, total: items?.length ?? 0 };
          })}
          onVoirTout={(cle) => setEtat(cle)}
          carte={(c) => (
            <div key={c.commandeId ?? c.dalleId} style={lisere(c.entite)} className={cn("flex flex-col gap-1 rounded-[10px] border bg-white px-3 py-2.5", c.etat === "attente" ? "border-rouge-vif/40" : "border-bordure")}>
              <button type="button" onClick={() => ouvrir(c)} className="flex cursor-pointer flex-col gap-1 text-left">
                <span className="flex items-baseline justify-between gap-2">
                  <NomDalle reference={c.reference} emplacement={c.emplacement} />
                  {c.modifiee && <span className="rounded-full bg-orange-fond px-2 py-0.5 text-[11px] font-semibold text-orange-texte">Modifiée</span>}
                </span>
                <span className="text-[13px] font-semibold leading-snug">{c.projet}</span>
                <span className="text-[12px] text-secondaire">{c.etat !== "a_commander" && `n° ${c.numero} · `}{c.contenu}</span>
                <span className="flex flex-wrap items-center gap-2 text-[12px] text-secondaire"><BadgeEntite entite={c.entite} />{c.demandee && <>Demandée le {formatDate(c.demandee)}</>}</span>
                {c.etat === "attente" && <span className="text-[12px] font-semibold text-rouge-texte">{c.validations}</span>}
              </button>
              {c.etat === "a_commander" && <Button size="sm" className="mt-1" onClick={() => setSuivi(c)}>{c.contenu === "Commande à créer" ? "Créer la commande" : "Continuer la saisie"}</Button>}
              {SUIVANT[c.etat] && <Button size="sm" variant="outline" className="mt-1" onClick={() => changer(c, SUIVANT[c.etat][0])}>{SUIVANT[c.etat][1]}</Button>}
            </div>
          )} />
      )}
      {!enColonnes && (<>
      <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full text-left">
          <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-5 py-3 font-semibold">Dalle</th>
              <th className="px-5 py-3 font-semibold">Projet</th>
              <th className="px-5 py-3 font-semibold">Entité</th>
              <th className="px-5 py-3 font-semibold">Demandée</th>
              <th className="px-5 py-3 font-semibold">Contenu</th>
              <th className="px-5 py-3 font-semibold">Validations</th>
              <th className="px-5 py-3 font-semibold">État</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {data && data.commandes.length > 0 && commandesFiltrees.length === 0 && (
              <tr><td colSpan={8} className="px-5 py-8 text-center text-secondaire">Aucune commande ne correspond aux filtres.</td></tr>
            )}
            {commandesFiltrees.map((c) => (
              <tr key={c.commandeId ?? c.dalleId} tabIndex={0} role="link" aria-label={c.etat === "a_commander" ? `Créer la commande ${citerDalle(c)}` : `Détail de la commande ${citerDalle(c)}`}
                onClick={() => ouvrir(c)} style={lisere(c.entite)}
                onKeyDown={(e) => { if (e.key === "Enter") ouvrir(c); }}
                className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond focus:outline-none focus:bg-fond">
                <td className="px-5 py-3 md:min-w-[180px]" onClick={(e) => e.stopPropagation()}>
                  <NomDalle href={`/projets/${c.projetId}?suivi=${c.dalleId}`} reference={c.reference} emplacement={c.emplacement} />
                </td>
                <td className="px-5 py-3">{c.projet}</td>
                <td className="whitespace-nowrap px-5 py-3"><BadgeEntite entite={c.entite} /></td>
                <td className="whitespace-nowrap px-5 py-3 font-display text-secondaire">{c.demandee ? formatDate(c.demandee) : ""}</td>
                <td className="px-5 py-3 text-secondaire">{c.etat !== "a_commander" && <span className="mr-1.5 font-display font-bold text-texte">n° {c.numero}</span>}{c.contenu}{c.modifiee && <span className="ml-2 rounded-full bg-orange-fond px-2 py-0.5 text-[12px] text-orange-texte">Modifiée</span>}</td>
                <td className={cn("px-5 py-3 text-[13px]", c.etat === "attente" ? "font-semibold text-rouge-texte" : "text-secondaire")}>{c.validations}</td>
                <td className="whitespace-nowrap px-5 py-3"><Badge ton={c.etat === "recue" ? "vert" : c.etat === "attente" || c.etat === "annulee" ? "neutre" : c.etat === "a_commander" ? "violet" : "orange"}>{c.etatLabel}</Badge></td>
                <td className="whitespace-nowrap px-3 py-3 text-right" onClick={(e) => e.stopPropagation()}>
                  {c.etat === "a_commander" && <Button size="sm" onClick={() => setSuivi(c)}>{c.contenu === "Commande à créer" ? "Créer la commande" : "Continuer la saisie"}</Button>}
                  {SUIVANT[c.etat] && <Button size="sm" variant="outline" onClick={() => changer(c, SUIVANT[c.etat][0])}>{SUIVANT[c.etat][1]}</Button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {data && data.commandes.length === 0 && (
          <div className="px-6 py-14 text-center">
            <div className="font-display font-bold">Aucune commande usine</div>
            <div className="text-secondaire">Une dalle apparaît ici dès que sa commande usine est à créer, à l&apos;étape 4 de son suivi.</div>
          </div>
        )}
      </div>
      {data && <div className="mt-3 text-[13px] text-secondaire">{commandesFiltrees.length} commande(s){dateFiltreActif && ` sur ${data.commandes.length}`}</div>}
      </>)}
      {suivi && <SuiviDalle projetId={suivi.projetId} dalleId={suivi.dalleId} onClose={() => { setSuivi(null); charger(); }} onChange={() => charger()} />}
    </div>
  );
}

const TYPES_ARTICLE: [string, string][] = [["ancrage", "Ancrages"], ["gaine", "Gaines"], ["toron", "Toron"], ["accessoire", "Accessoires"]];
const typeArticle = (code: string) => code.startsWith("ancrage") ? "ancrage" : code.startsWith("gaine") ? "gaine" : code.startsWith("accessoire") ? "accessoire" : "toron";

/**
 * Stock unique (décidé le 2026-12-12) : l'onglet montre le stock de post-tension tenu par le négoce, par entité. Une commande usine
 * envoyée au chantier en sort (envoi refusé si le stock ne suffit pas) ; mouvements et seuils se saisissent dans le négoce.
 */
function EtatStock() {
  const { user } = useAuth();
  const [entite, setEntite] = useState("APT");
  const [stock, setStock] = useState<Stock | null>(null);
  const [erreur, setErreur] = useState("");
  const [filtreArticle, setFiltreArticle] = useState({ recherche: "", type: "", niveau: "" });
  const [filtreMvt, setFiltreMvt] = useState({ recherche: "", type: "", article: "", du: "", au: "" });

  // Changer d'entité repart de filtres vides.
  useEffect(() => {
    setFiltreArticle({ recherche: "", type: "", niveau: "" });
    setFiltreMvt({ recherche: "", type: "", article: "", du: "", au: "" });
  }, [entite]);

  // La période (du/au) se filtre côté serveur : sans elle, seuls les 30 derniers mouvements sont chargés.
  const charger = useCallback(() => {
    const params = new URLSearchParams({ entite });
    if (filtreMvt.du) params.set("du", filtreMvt.du);
    if (filtreMvt.au) params.set("au", filtreMvt.au);
    api<Stock>(`/logistique/stock?${params}`).then((s) => { setStock(s); setErreur(""); }).catch(() => setErreur("Chargement impossible."));
  }, [entite, filtreMvt.du, filtreMvt.au]);
  useEffect(() => { charger(); }, [charger]);
  useActualisation(["type:MouvementStock", "type:SituationStock", "type:CommandeUsine"], () => { charger(); });

  const articlesFiltres = useMemo(() => {
    const r = filtreArticle.recherche.trim().toLowerCase();
    return (stock?.articles ?? []).filter((a) =>
      (!filtreArticle.type || typeArticle(a.code) === filtreArticle.type)
      && (!filtreArticle.niveau || (filtreArticle.niveau === "bas" ? a.bas : !a.bas))
      && (!r || a.article.toLowerCase().includes(r)));
  }, [stock, filtreArticle]);
  const articlesMouvements = useMemo(
    () => Array.from(new Set((stock?.mouvements ?? []).map((m) => m.article))).sort((a, b) => a.localeCompare(b, "fr")),
    [stock],
  );
  const mouvementsFiltres = useMemo(() => {
    const r = filtreMvt.recherche.trim().toLowerCase();
    return (stock?.mouvements ?? []).filter((m) =>
      (!filtreMvt.type || m.type === filtreMvt.type)
      && (!filtreMvt.article || m.article === filtreMvt.article)
      && (!r || [m.article, m.motif ?? "", m.piece ?? "", m.par].some((x) => x.toLowerCase().includes(r))));
  }, [stock, filtreMvt]);
  const articleFiltreActif = !!(filtreArticle.recherche || filtreArticle.type || filtreArticle.niveau);
  const mvtFiltreActif = !!(filtreMvt.recherche || filtreMvt.type || filtreMvt.article || filtreMvt.du || filtreMvt.au);
  const saisitMouvements = peut(user, "negoce_stock", 2);
  const regleSeuils = peut(user, "negoce_articles", 2);

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-2">
        {[["APT", "Africa PT / MK4"], ["BBR", "BECOMAR"]].map(([code, label]) => (
          <button key={code} aria-pressed={entite === code} onClick={() => setEntite(code)}
            className={cn("cursor-pointer rounded-full border px-3.5 py-1.5 text-[13px] font-semibold", entite === code ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            {code} · {label}
          </button>
        ))}
        <div className="ml-auto flex flex-wrap gap-2">
          {regleSeuils && <Link href="/achats-stock/articles" className="inline-flex h-9 items-center rounded-lg border border-bordure-forte bg-white px-3 text-[13px] font-semibold hover:bg-fond">Régler les seuils</Link>}
          {saisitMouvements && <Link href="/achats-stock/stock" className="inline-flex h-9 items-center rounded-lg bg-marine px-3 text-[13px] font-semibold text-white hover:opacity-90">Saisir un mouvement</Link>}
        </div>
      </div>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {peut(user, "negoce_prix_achat", 2) && <RepriseAncienStock onFaite={charger} />}

      <div className="mb-3 flex flex-wrap items-center gap-2">
        <Input className="h-9 w-56" placeholder="Rechercher un article" aria-label="Rechercher un article"
          value={filtreArticle.recherche} onChange={(e) => setFiltreArticle({ ...filtreArticle, recherche: e.target.value })} />
        <Select className="h-9 w-36" aria-label="Type d'article" value={filtreArticle.type} onChange={(e) => setFiltreArticle({ ...filtreArticle, type: e.target.value })}>
          <option value="">Tous les types</option>
          {TYPES_ARTICLE.map(([code, label]) => <option key={code} value={code}>{label}</option>)}
        </Select>
        <Select className="h-9 w-36" aria-label="Niveau de stock" value={filtreArticle.niveau} onChange={(e) => setFiltreArticle({ ...filtreArticle, niveau: e.target.value })}>
          <option value="">Tous les niveaux</option>
          <option value="bas">Stock bas</option>
          <option value="suffisant">Suffisant</option>
        </Select>
        {articleFiltreActif && <Button size="sm" variant="ghost" onClick={() => setFiltreArticle({ recherche: "", type: "", niveau: "" })}>Réinitialiser</Button>}
      </div>

      <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full text-left">
          <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-5 py-3 font-semibold">Article</th>
              <th className="px-5 py-3 text-right font-semibold">En stock</th>
              <th className="px-5 py-3 text-right font-semibold">Seuil</th>
              <th className="px-5 py-3 font-semibold">Niveau</th>
            </tr>
          </thead>
          <tbody>
            {stock && articlesFiltres.length === 0 && (
              <tr><td colSpan={4} className="px-5 py-8 text-center text-secondaire">Aucun article ne correspond aux filtres.</td></tr>
            )}
            {articlesFiltres.map((a) => (
              <tr key={a.code} className="border-b border-bordure last:border-0">
                <td className="px-5 py-3 font-semibold">{a.article}</td>
                <td className={cn("px-5 py-3 text-right font-display font-bold", a.bas && "text-rouge-texte")}>
                  {n0(a.restant)} <span className="text-[12px] font-normal text-attenue">{a.unite}</span>
                  {a.metres !== null && <div className="text-[12px] font-normal text-attenue">soit {n0(a.metres)} m de toron</div>}
                </td>
                <td className="px-5 py-3 text-right font-display text-secondaire">{a.seuil > 0 ? n0(a.seuil) : "-"}</td>
                <td className="px-5 py-3"><Badge ton={a.bas ? "rouge" : "vert"}>{a.bas ? "Stock bas" : "Suffisant"}</Badge></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {stock && <div className="mt-2 text-[13px] text-secondaire">{articlesFiltres.length} article(s){articleFiltreActif && ` sur ${stock.articles.length}`}</div>}
      <p className="mt-2 text-[12px] text-attenue">
        Stock unique de l&apos;entreprise, tenu par entité. Une commande usine en sort quand elle est envoyée au chantier ; l&apos;envoi est refusé si le stock ne suffit pas.
        Une modification, une annulation ou un retour à « À préparer » corrige le stock. Le toron se compte en tonnes (1,18 kg le mètre).
      </p>

      <div className="mt-6 rounded-xl border border-bordure bg-white p-6">
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <h3 className="text-[15px] font-bold">Derniers mouvements</h3>
          {stock && (stock.mouvements.length > 0 || mvtFiltreActif) && (
            <div className="flex flex-wrap items-end gap-2">
              <Field label="Du"><Input type="date" className="h-9 w-36" value={filtreMvt.du} onChange={(e) => setFiltreMvt({ ...filtreMvt, du: e.target.value })} /></Field>
              <Field label="Au"><Input type="date" className="h-9 w-36" value={filtreMvt.au} onChange={(e) => setFiltreMvt({ ...filtreMvt, au: e.target.value })} /></Field>
              <Input className="h-9 w-52" placeholder="Rechercher (article, pièce, motif)" aria-label="Rechercher un mouvement"
                value={filtreMvt.recherche} onChange={(e) => setFiltreMvt({ ...filtreMvt, recherche: e.target.value })} />
              <Select className="h-9 w-36" aria-label="Type de mouvement" value={filtreMvt.type} onChange={(e) => setFiltreMvt({ ...filtreMvt, type: e.target.value })}>
                <option value="">Tous les types</option>
                {Object.entries(TYPES_MOUVEMENT).map(([code, label]) => <option key={code} value={code}>{label}</option>)}
              </Select>
              <Select className="h-9 w-44" aria-label="Article du mouvement" value={filtreMvt.article} onChange={(e) => setFiltreMvt({ ...filtreMvt, article: e.target.value })}>
                <option value="">Tous les articles</option>
                {articlesMouvements.map((a) => <option key={a} value={a}>{a}</option>)}
              </Select>
              {mvtFiltreActif && <Button size="sm" variant="ghost" onClick={() => setFiltreMvt({ recherche: "", type: "", article: "", du: "", au: "" })}>Réinitialiser</Button>}
            </div>
          )}
        </div>
        {stock?.mouvements.length === 0 && (
          <div className="text-[13px] text-attenue">{filtreMvt.du || filtreMvt.au ? "Aucun mouvement sur cette période." : "Aucun mouvement."}</div>
        )}
        {stock && stock.mouvements.length > 0 && mouvementsFiltres.length === 0 && (
          <div className="text-[13px] text-attenue">Aucun mouvement ne correspond aux filtres.</div>
        )}
        <ul className="divide-y divide-bordure text-[13px]">
          {mouvementsFiltres.map((m, i) => (
            <li key={i} className="flex flex-wrap gap-x-4 gap-y-1 py-2">
              <span className="font-display text-secondaire">{formatDate(m.jour)}</span>
              <span className="font-semibold">{m.article}</span>
              <span className="font-display">{signe(m.quantite)} {m.unite}</span>
              <span className="text-secondaire">{TYPES_MOUVEMENT[m.type] ?? m.type}</span>
              <span className="flex-1">{m.piece ?? m.motif ?? ""}{m.piece && m.motif ? ` (${m.motif})` : ""}</span>
              <span className="text-secondaire">{m.par}</span>
            </li>
          ))}
        </ul>
        {stock && mvtFiltreActif && mouvementsFiltres.length > 0 && (
          <div className="mt-2 text-[13px] text-secondaire">{mouvementsFiltres.length} mouvement(s) sur {stock.mouvements.length}</div>
        )}
      </div>
    </div>
  );
}

type LigneSynthese = { libelle: string; commandes: number; surface: number; ancrages: number; gaine: number; torons: number; tonnes: number };
type Synthese = { annee: number; kgParMetre: number; total: LigneSynthese; entites: LigneSynthese[]; mois: LigneSynthese[] };

/** Matière livrée dans l'année : par entité et par mois, avec le tonnage de torons. */
function SyntheseAnnuelle() {
  const courante = new Date().getFullYear();
  const [annee, setAnnee] = useState(courante);
  const [s, setS] = useState<Synthese | null>(null);
  useEffect(() => { api<Synthese>(`/logistique/synthese?annee=${annee}`).then(setS).catch(() => setS(null)); }, [annee]);
  const nb = (v: number, d = 0) => v.toLocaleString("fr-FR", { minimumFractionDigits: d, maximumFractionDigits: d });
  const ligne = (l: LigneSynthese, gras?: boolean) => (
    <tr key={l.libelle} className={cn("border-b border-bordure last:border-0", gras && "bg-fond font-bold")}>
      <td className="px-5 py-2.5 capitalize">{l.libelle}</td><td className="px-5 py-2.5 text-right font-display">{nb(l.commandes)}</td>
      <td className="px-5 py-2.5 text-right font-display">{nb(l.surface, 2)}</td><td className="px-5 py-2.5 text-right font-display">{nb(l.ancrages)}</td>
      <td className="px-5 py-2.5 text-right font-display">{nb(l.gaine, 1)}</td><td className="px-5 py-2.5 text-right font-display">{nb(l.torons, 1)}</td>
      <td className="px-5 py-2.5 text-right font-display font-bold">{nb(l.tonnes, 3)}</td>
    </tr>
  );
  const entete = (titre: string) => (
    <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
      <tr><th className="px-5 py-2.5 font-semibold">{titre}</th><th className="px-5 py-2.5 text-right font-semibold">Commandes livrées</th><th className="px-5 py-2.5 text-right font-semibold">Surface m²</th>
        <th className="px-5 py-2.5 text-right font-semibold">Ancrages</th><th className="px-5 py-2.5 text-right font-semibold">Gaine m</th><th className="px-5 py-2.5 text-right font-semibold">Torons m</th><th className="px-5 py-2.5 text-right font-semibold">Torons, tonnes</th></tr>
    </thead>
  );
  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <select aria-label="Année" className="h-10 rounded-lg border border-bordure-forte bg-white px-3" value={annee} onChange={(e) => setAnnee(Number(e.target.value))}>
          {[courante, courante - 1, courante - 2].map((a) => <option key={a} value={a}>{a}</option>)}
        </select>
        <span className="text-[13px] text-secondaire">Commandes usine livrées dans l&apos;année. Tonnage calculé à {s ? nb(s.kgParMetre, 2) : "1,18"} kg par mètre de toron T15,7.</span>
      </div>
      {s && (
        <>
          <div className="mb-5 overflow-x-auto rounded-xl border border-bordure bg-white">
            <table className="tableau-cartes w-full text-left text-[13px]">{entete("Entité")}<tbody>{s.entites.map((l) => ligne(l))}{ligne({ ...s.total, libelle: `Total ${s.annee}` }, true)}</tbody></table>
          </div>
          <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
            <table className="tableau-cartes w-full text-left text-[13px]">{entete("Mois")}<tbody>{s.mois.map((l) => ligne(l))}</tbody></table>
          </div>
        </>
      )}
    </div>
  );
}

type LigneReprise = { code: string; article: string; unite: string; initial: number; mouvements: number; consomme: number; restant: number; seuil: number; supprime: boolean };
type Reprise = { faite: boolean; aReprendre: boolean; commandesEnvoyees: number; entites: { entite: string; libelle: string; lignes: LigneReprise[] }[] };

/**
 * Reprise de l'ancien stock de la logistique dans le stock unique (décidée le 2026-12-12), une seule fois. Proposée à qui fixe les prix
 * d'achat : il saisit le coût unitaire de chaque article, puisque l'ancien stock n'en avait pas.
 */
function RepriseAncienStock({ onFaite }: { onFaite: () => void }) {
  const [reprise, setReprise] = useState<Reprise | null>(null);
  const [ouverte, setOuverte] = useState(false);
  const [couts, setCouts] = useState<Record<string, string>>({});
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const charger = useCallback(() => { api<Reprise>("/logistique/reprise-stock").then(setReprise).catch(() => setReprise(null)); }, []);
  useEffect(() => { charger(); }, [charger]);
  if (!reprise?.aReprendre) return null;

  // Un coût par article, commun aux deux entités, dans l'unité du stock : la tonne pour le toron.
  const articles = Array.from(new Map(reprise.entites.flatMap((e) => e.lignes).filter((l) => !l.supprime).map((l) => [l.code, l])).values());
  // Coût obligatoire pour chaque article qui entre en stock : restant positif ou consommation de commandes envoyées, dans une entité au moins.
  const entre = new Set(reprise.entites.flatMap((e) => e.lignes).filter((l) => !l.supprime && Math.max(l.restant, 0) + l.consomme > 0).map((l) => l.code));
  const manquants = articles.filter((l) => entre.has(l.code) && !(couts[l.code] ?? "").trim());
  const uniteStock = (l: LigneReprise) => (l.code === "toron" ? "t" : l.unite);

  async function reprendre() {
    setEnvoi(true); setErreur("");
    try {
      const corps = Object.fromEntries(Object.entries(couts).filter(([, v]) => v.trim()).map(([k, v]) => [k, lireNombre(v)]));
      await api("/logistique/reprise-stock", { method: "POST", body: JSON.stringify({ couts: corps }) });
      setOuverte(false); charger(); onFaite();
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Reprise impossible."); }
    finally { setEnvoi(false); }
  }

  return (
    <div className="mb-4 flex flex-wrap items-center gap-3 rounded-xl border border-orange-texte/30 bg-orange-fond px-4 py-3">
      <div className="flex-1 text-[13px]">
        <div className="font-semibold">L&apos;ancien stock de la logistique n&apos;est pas encore repris.</div>
        <div className="text-secondaire">Tant qu&apos;il ne l&apos;est pas, le stock de post-tension est vide et les envois au chantier sont refusés.</div>
      </div>
      <Button onClick={() => setOuverte(true)}>Préparer la reprise</Button>
      <Modal large open={ouverte} onOpenChange={(o) => !o && !envoi && setOuverte(false)} title="Reprise de l'ancien stock"
        description={`Une seule fois : chaque entité reçoit son restant, et la consommation des ${reprise.commandesEnvoyees} commande(s) déjà envoyée(s) leur est rattachée.`}
        footer={<><Button variant="outline" disabled={envoi} onClick={() => setOuverte(false)}>Annuler</Button><Button disabled={envoi || manquants.length > 0} onClick={reprendre}>Reprendre le stock</Button></>}>
        {erreur && <div role="alert" className="mb-3 rounded-lg bg-rouge-fond px-3 py-2 text-[13px] text-rouge-texte">{erreur}</div>}
        {reprise.entites.map((e) => (
          <div key={e.entite} className="mb-4">
            <div className="mb-1.5 text-[13px] font-semibold">{e.libelle}</div>
            <div className="overflow-x-auto rounded-lg border border-bordure">
              <table className="w-full text-left text-[13px]">
                <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
                  <tr><th className="px-3 py-2 font-semibold">Article</th><th className="px-3 py-2 text-right font-semibold">Ancien restant</th><th className="px-3 py-2 text-right font-semibold">Repris</th><th className="px-3 py-2 text-right font-semibold">Seuil</th></tr>
                </thead>
                <tbody>
                  {e.lignes.length === 0 && <tr><td colSpan={4} className="px-3 py-3 text-attenue">Rien à reprendre.</td></tr>}
                  {e.lignes.map((l) => (
                    <tr key={l.code} className="border-b border-bordure last:border-0">
                      <td className="px-3 py-2">{l.article}{l.supprime && <span className="text-attenue"> (supprimé du paramétrage, non repris)</span>}</td>
                      <td className={cn("px-3 py-2 text-right font-display", l.restant < 0 && "text-rouge-texte")}>{n0(l.restant)} {l.unite}</td>
                      <td className="px-3 py-2 text-right font-display">{l.supprime ? "-" : `${n0(Math.max(l.restant, 0))} ${l.unite}`}{l.restant < 0 && !l.supprime && <div className="text-[11px] text-attenue">négatif, ramené à 0</div>}</td>
                      <td className="px-3 py-2 text-right font-display text-secondaire">{l.seuil > 0 ? `${n0(l.seuil)} ${l.unite}` : "-"}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        ))}
        <div className="mb-1.5 text-[13px] font-semibold">Coût unitaire du stock repris (DH)</div>
        <p className="mb-2 text-[12px] text-attenue">L&apos;ancien stock n&apos;avait pas de coût : saisissez celui de chaque article qui entre en stock (0 accepté s&apos;il est voulu).</p>
        <div className="grid gap-2 sm:grid-cols-2">
          {articles.map((l) => (
            <label key={l.code} className="flex items-center gap-2 text-[13px]">
              <span className="flex-1">{l.article} <span className="text-attenue">(DH / {uniteStock(l)})</span>{entre.has(l.code) && <span className="text-rouge-texte"> *</span>}</span>
              <Input className="h-9 w-28" inputMode="decimal" aria-label={`Coût unitaire, ${l.article}`} value={couts[l.code] ?? ""} onChange={(ev) => setCouts({ ...couts, [l.code]: filtrerDecimal(ev.target.value) })} />
            </label>
          ))}
        </div>
        {manquants.length > 0 && <p className="mt-2 text-[12px] text-secondaire">Coûts à saisir : {manquants.map((l) => l.article).join(", ")}.</p>}
      </Modal>
    </div>
  );
}
