"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { api, ApiError } from "@/lib/api";
import { cn, dansIntervalle, filtrerDecimal, formatDate, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { SuiviDalle } from "../projets/[id]/suivi";
import { useActualisation } from "@/lib/temps-reel";
import { ChoixVue, Colonnes, useVue } from "@/components/colonnes";

type Commande = {
  commandeId: string | null; numero: number; modifiee: boolean;
  dalleId: string; projetId: string; reference: string; projet: string; entite: string; demandee: string | null;
  contenu: string; validations: string; etat: string; etatLabel: string;
};
type Commandes = { compteurs: { etat: string; label: string; nb: number }[]; commandes: Commande[] };
type Article = { code: string; article: string; stockInitial: number; mouvements: number; consomme: number; restant: number; seuil: number; bas: boolean; detail?: string | null };
type Stock = { entite: string; articles: Article[]; mouvements: { date: string; article: string; sens: string; quantite: number; motif: string; par: string }[] };

/** Étape suivante du cycle d'une commande : à préparer, préparée, envoyée au chantier, reçue au chantier. */
const SUIVANT: Record<string, [string, string]> = { a_preparer: ["preparee", "Marquer préparée"], preparee: ["envoyee", "Marquer envoyée"], envoyee: ["recue", "Marquer reçue"] };
const n0 = (n: number) => n.toLocaleString("fr-FR", { maximumFractionDigits: 2 }).replace(/[  ]/g, " ");
const signe = (n: number) => `${n > 0 ? "+ " : n < 0 ? "− " : ""}${n0(Math.abs(n))}`;

export default function LogistiquePage() {
  const [onglet, setOnglet] = useState<"commandes" | "stock" | "synthese">("commandes");
  return (
    <div>
      <div className="mb-5 flex gap-6 border-b border-bordure">
        {([["commandes", "Commandes usine"], ["stock", "État de stock"], ["synthese", "Synthèse annuelle"]] as const).map(([id, label]) => (
          <button key={id} role="tab" aria-selected={onglet === id} onClick={() => setOnglet(id)}
            className={cn("-mb-px cursor-pointer border-b-2 pb-2.5 text-[14px] font-semibold", onglet === id ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {label}
          </button>
        ))}
      </div>
      {onglet === "commandes" ? <CommandesUsine /> : onglet === "stock" ? <EtatStock /> : <SyntheseAnnuelle />}
    </div>
  );
}

function CommandesUsine() {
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

  const commandesFiltrees = useMemo(
    // Une commande à créer n'a pas encore de date de demande : le filtre par date ne la masque pas.
    () => (data?.commandes ?? []).filter((c) => c.etat === "a_commander" || dansIntervalle(c.demandee, filtreDate.du, filtreDate.au)),
    [data, filtreDate],
  );
  const dateFiltreActif = !!(filtreDate.du || filtreDate.au);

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
      <div className="mb-4 flex flex-wrap items-end gap-2">
        <Field label="Demandée du"><Input type="date" className="h-9 w-40" value={filtreDate.du} onChange={(e) => setFiltreDate({ ...filtreDate, du: e.target.value })} /></Field>
        <Field label="au"><Input type="date" className="h-9 w-40" value={filtreDate.au} onChange={(e) => setFiltreDate({ ...filtreDate, au: e.target.value })} /></Field>
        {dateFiltreActif && <Button size="sm" variant="ghost" onClick={() => setFiltreDate({ du: "", au: "" })}>Réinitialiser</Button>}
        <span className="ml-auto"><ChoixVue vue={vue} onChange={setVue} /></span>
      </div>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {enColonnes && (
        <Colonnes<Commande>
          colonnes={COLONNES.map((c) => {
            const items = data ? commandesFiltrees.filter((x) => x.etat === c.cle).sort((a, b) => (b.demandee ?? "").localeCompare(a.demandee ?? "")) : null;
            return { ...c, items: items ? items.slice(0, c.max ?? 20) : null, total: items?.length ?? 0 };
          })}
          onVoirTout={(cle) => setEtat(cle)}
          carte={(c) => (
            <div key={c.commandeId ?? c.dalleId} className={cn("flex flex-col gap-1 rounded-[10px] border bg-white px-3 py-2.5", c.etat === "attente" ? "border-rouge-vif/40" : "border-bordure")}>
              <button type="button" onClick={() => ouvrir(c)} className="flex cursor-pointer flex-col gap-1 text-left">
                <span className="flex items-baseline justify-between gap-2">
                  <span className="font-display text-[15px] font-bold text-marine">{c.reference}</span>
                  {c.modifiee && <span className="rounded-full bg-orange-fond px-2 py-0.5 text-[11px] font-semibold text-orange-texte">Modifiée</span>}
                </span>
                <span className="text-[13px] font-semibold leading-snug">{c.projet}</span>
                <span className="text-[12px] text-secondaire">{c.etat !== "a_commander" && `n° ${c.numero} · `}{c.contenu}</span>
                {c.demandee && <span className="text-[12px] text-secondaire">Demandée le {formatDate(c.demandee)} · {c.entite}</span>}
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
              <tr key={c.commandeId ?? c.dalleId} tabIndex={0} role="link" aria-label={c.etat === "a_commander" ? `Créer la commande ${c.reference}` : `Détail de la commande ${c.reference}`}
                onClick={() => ouvrir(c)}
                onKeyDown={(e) => { if (e.key === "Enter") ouvrir(c); }}
                className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond focus:outline-none focus:bg-fond">
                <td className="whitespace-nowrap px-5 py-3" onClick={(e) => e.stopPropagation()}>
                  <Link href={`/projets/${c.projetId}`} className="font-display font-bold text-marine hover:underline">{c.reference}</Link>
                </td>
                <td className="px-5 py-3">{c.projet}</td>
                <td className="px-5 py-3 font-display">{c.entite}</td>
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

function EtatStock() {
  const [entite, setEntite] = useState("APT");
  const [stock, setStock] = useState<Stock | null>(null);
  const [erreur, setErreur] = useState("");
  const [mvt, setMvt] = useState<{ code: string; sens: string; quantite: string; motif: string } | null>(null);
  const [reglage, setReglage] = useState<{ code: string; article: string; initial: string; seuil: string } | null>(null);
  const [nouveau, setNouveau] = useState({ type: "ancrage", torons: "" });
  const [filtreArticle, setFiltreArticle] = useState({ recherche: "", type: "", niveau: "" });
  const [filtreMvt, setFiltreMvt] = useState({ recherche: "", sens: "", article: "", du: "", au: "" });

  // Changer d'entité repart de filtres vides.
  useEffect(() => {
    setFiltreArticle({ recherche: "", type: "", niveau: "" });
    setFiltreMvt({ recherche: "", sens: "", article: "", du: "", au: "" });
  }, [entite]);

  // La période (du/au) se filtre côté serveur : sans elle, seuls les 30 derniers mouvements sont chargés,
  // ce qui ne couvrirait pas une recherche plus ancienne dans l'historique.
  useEffect(() => {
    const params = new URLSearchParams({ entite });
    if (filtreMvt.du) params.set("du", filtreMvt.du);
    if (filtreMvt.au) params.set("au", filtreMvt.au);
    api<Stock>(`/logistique/stock?${params}`).then(setStock).catch(() => setErreur("Chargement impossible."));
  }, [entite, filtreMvt.du, filtreMvt.au]);

  async function envoyer(chemin: string, methode: string, corps: object, apres: () => void) {
    setErreur("");
    try { setStock(await api<Stock>(chemin, { method: methode, body: JSON.stringify(corps) })); apres(); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Action impossible."); }
  }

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
      (!filtreMvt.sens || m.sens === filtreMvt.sens)
      && (!filtreMvt.article || m.article === filtreMvt.article)
      && (!r || m.article.toLowerCase().includes(r) || m.motif.toLowerCase().includes(r) || m.par.toLowerCase().includes(r)));
  }, [stock, filtreMvt]);
  const articleFiltreActif = !!(filtreArticle.recherche || filtreArticle.type || filtreArticle.niveau);
  const mvtFiltreActif = !!(filtreMvt.recherche || filtreMvt.sens || filtreMvt.article || filtreMvt.du || filtreMvt.au);

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-2">
        {[["APT", "Africa PT / MK4"], ["BBR", "BECOMAR"]].map(([code, label]) => (
          <button key={code} aria-pressed={entite === code} onClick={() => setEntite(code)}
            className={cn("cursor-pointer rounded-full border px-3.5 py-1.5 text-[13px] font-semibold", entite === code ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>
            {code} · {label}
          </button>
        ))}
        <Button className="ml-auto" onClick={() => setMvt({ code: stock?.articles[0]?.code ?? "toron", sens: "entree", quantite: "", motif: "" })}>Mouvement manuel</Button>
      </div>
      {erreur && !mvt && !reglage && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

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
              <th className="px-5 py-3 text-right font-semibold">Stock initial</th>
              <th className="px-5 py-3 text-right font-semibold">Mouvements manuels</th>
              <th className="px-5 py-3 text-right font-semibold">Consommé</th>
              <th className="px-5 py-3 text-right font-semibold">Restant</th>
              <th className="px-5 py-3 text-right font-semibold">Seuil</th>
              <th className="px-5 py-3 font-semibold">Niveau</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {stock && articlesFiltres.length === 0 && (
              <tr><td colSpan={8} className="px-5 py-8 text-center text-secondaire">Aucun article ne correspond aux filtres.</td></tr>
            )}
            {articlesFiltres.map((a) => (
              <tr key={a.code} className="border-b border-bordure last:border-0">
                <td className="px-5 py-3">
                  <div className="font-semibold">{a.article}</div>
                  {a.detail && <div className="text-[12px] text-attenue">Par système : {a.detail}</div>}
                </td>
                <td className="px-5 py-3 text-right font-display">{n0(a.stockInitial)}</td>
                <td className="px-5 py-3 text-right font-display">{signe(a.mouvements)}</td>
                <td className="px-5 py-3 text-right font-display">{n0(a.consomme)}</td>
                <td className={cn("px-5 py-3 text-right font-display font-bold", a.bas && "text-rouge-texte")}>{n0(a.restant)}</td>
                <td className="px-5 py-3 text-right font-display text-secondaire">{n0(a.seuil)}</td>
                <td className="px-5 py-3"><Badge ton={a.bas ? "rouge" : "vert"}>{a.bas ? "Stock bas" : "Suffisant"}</Badge></td>
                <td className="px-3 py-3 text-right">
                  <Button size="sm" variant="ghost" onClick={() => setReglage({ code: a.code, article: a.article, initial: String(a.stockInitial).replace(".", ","), seuil: String(a.seuil).replace(".", ",") })}>Régler</Button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {stock && <div className="mt-2 text-[13px] text-secondaire">{articlesFiltres.length} article(s){articleFiltreActif && ` sur ${stock.articles.length}`}</div>}
      <p className="mt-2 text-[12px] text-attenue">
        Restant = stock initial + mouvements manuels − consommé. Le stock baisse dès qu&apos;une commande usine passe à l&apos;état « Livrée », et remonte si elle revient en arrière. Les accessoires viennent du Paramétrage.
        Le toron est le même fil quel que soit le système : son stock reste commun, mais la consommation de chaque système s&apos;affiche en dessous dès qu&apos;il y en a plusieurs.
      </p>

      <div className="mt-3 flex flex-wrap items-end gap-2">
        <span className="pb-2 text-[13px] font-semibold text-secondaire">Ajouter un article</span>
        <Select className="h-9 w-32" aria-label="Type d'article" value={nouveau.type} onChange={(e) => setNouveau({ ...nouveau, type: e.target.value })}>
          <option value="ancrage">Ancrage</option><option value="gaine">Gaine</option>
        </Select>
        <Input className="h-9 w-36" inputMode="numeric" placeholder="Système (torons)" aria-label="Système" value={nouveau.torons} onChange={(e) => setNouveau({ ...nouveau, torons: e.target.value })} />
        <Button size="sm" variant="outline" disabled={!(parseInt(nouveau.torons, 10) >= 1)}
          onClick={() => envoyer("/logistique/stock/articles", "PUT", { entite, code: `${nouveau.type}:${parseInt(nouveau.torons, 10)}`, stockInitial: 0, seuil: 0 }, () => setNouveau({ ...nouveau, torons: "" }))}>Ajouter</Button>
      </div>

      <div className="mt-6 rounded-xl border border-bordure bg-white p-6">
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <h3 className="text-[15px] font-bold">Derniers mouvements manuels</h3>
          {stock && (stock.mouvements.length > 0 || mvtFiltreActif) && (
            <div className="flex flex-wrap items-end gap-2">
              <Field label="Du"><Input type="date" className="h-9 w-36" value={filtreMvt.du} onChange={(e) => setFiltreMvt({ ...filtreMvt, du: e.target.value })} /></Field>
              <Field label="Au"><Input type="date" className="h-9 w-36" value={filtreMvt.au} onChange={(e) => setFiltreMvt({ ...filtreMvt, au: e.target.value })} /></Field>
              <Input className="h-9 w-52" placeholder="Rechercher (article, motif, auteur)" aria-label="Rechercher un mouvement"
                value={filtreMvt.recherche} onChange={(e) => setFiltreMvt({ ...filtreMvt, recherche: e.target.value })} />
              <Select className="h-9 w-36" aria-label="Sens du mouvement" value={filtreMvt.sens} onChange={(e) => setFiltreMvt({ ...filtreMvt, sens: e.target.value })}>
                <option value="">Tous les sens</option>
                <option value="entree">Entrée</option>
                <option value="sortie">Sortie</option>
                <option value="correction">Correction</option>
              </Select>
              <Select className="h-9 w-44" aria-label="Article du mouvement" value={filtreMvt.article} onChange={(e) => setFiltreMvt({ ...filtreMvt, article: e.target.value })}>
                <option value="">Tous les articles</option>
                {articlesMouvements.map((a) => <option key={a} value={a}>{a}</option>)}
              </Select>
              {mvtFiltreActif && <Button size="sm" variant="ghost" onClick={() => setFiltreMvt({ recherche: "", sens: "", article: "", du: "", au: "" })}>Réinitialiser</Button>}
            </div>
          )}
        </div>
        {stock?.mouvements.length === 0 && (
          <div className="text-[13px] text-attenue">{filtreMvt.du || filtreMvt.au ? "Aucun mouvement sur cette période." : "Aucun mouvement manuel."}</div>
        )}
        {stock && stock.mouvements.length > 0 && mouvementsFiltres.length === 0 && (
          <div className="text-[13px] text-attenue">Aucun mouvement ne correspond aux filtres.</div>
        )}
        <ul className="divide-y divide-bordure text-[13px]">
          {mouvementsFiltres.map((m, i) => (
            <li key={i} className="flex flex-wrap gap-x-4 gap-y-1 py-2">
              <span className="font-display text-secondaire">{formatDate(m.date)}</span>
              <span className="font-semibold">{m.article}</span>
              <span className="font-display">{signe(m.quantite)}</span>
              <span className="flex-1">{m.motif}{m.sens === "correction" && " (correction d'inventaire)"}</span>
              <span className="text-secondaire">{m.par}</span>
            </li>
          ))}
        </ul>
        {stock && mvtFiltreActif && mouvementsFiltres.length > 0 && (
          <div className="mt-2 text-[13px] text-secondaire">{mouvementsFiltres.length} mouvement(s) sur {stock.mouvements.length}</div>
        )}
      </div>

      <Modal open={!!mvt} onOpenChange={(o) => !o && setMvt(null)} title="Nouveau mouvement manuel" description={`Entité ${entite}`}
        footer={
          <>
            <Button variant="outline" onClick={() => setMvt(null)}>Annuler</Button>
            <Button disabled={!mvt?.motif.trim() || !lireNombre(mvt?.quantite ?? "")}
              onClick={() => mvt && envoyer("/logistique/stock/mouvements", "POST", { entite, code: mvt.code, sens: mvt.sens, quantite: lireNombre(mvt.quantite), motif: mvt.motif }, () => setMvt(null))}>Enregistrer</Button>
          </>
        }>
        {mvt && (
          <div className="space-y-3">
            <Field label="Article"><Select value={mvt.code} onChange={(e) => setMvt({ ...mvt, code: e.target.value })}>{stock?.articles.map((a) => <option key={a.code} value={a.code}>{a.article}</option>)}</Select></Field>
            <Field label="Sens">
              <Select value={mvt.sens} onChange={(e) => setMvt({ ...mvt, sens: e.target.value, quantite: filtrerDecimal(mvt.quantite, e.target.value === "correction") })}>
                <option value="entree">Entrée en stock</option><option value="sortie">Sortie de stock</option><option value="correction">Correction d&apos;inventaire</option>
              </Select>
            </Field>
            <Field label={mvt.sens === "correction" ? "Écart, positif ou négatif" : "Quantité"}>
              <Input inputMode="decimal" value={mvt.quantite} onChange={(e) => setMvt({ ...mvt, quantite: filtrerDecimal(e.target.value, mvt.sens === "correction") })} />
            </Field>
            <Field label="Motif" required><Input value={mvt.motif} onChange={(e) => setMvt({ ...mvt, motif: e.target.value })} /></Field>
            {erreur && <div role="alert" className="text-[13px] text-rouge-texte">{erreur}</div>}
          </div>
        )}
      </Modal>

      <Modal open={!!reglage} onOpenChange={(o) => !o && setReglage(null)} title={reglage?.article ?? ""} description="Stock initial et seuil d'alerte de l'article."
        footer={
          <>
            <Button variant="outline" onClick={() => setReglage(null)}>Annuler</Button>
            <Button onClick={() => reglage && envoyer("/logistique/stock/articles", "PUT", { entite, code: reglage.code, stockInitial: lireNombre(reglage.initial), seuil: lireNombre(reglage.seuil) }, () => setReglage(null))}>Enregistrer</Button>
          </>
        }>
        {reglage && (
          <div className="grid grid-cols-2 gap-3">
            <Field label="Stock initial"><Input inputMode="decimal" value={reglage.initial} onChange={(e) => setReglage({ ...reglage, initial: filtrerDecimal(e.target.value) })} /></Field>
            <Field label="Seuil d'alerte"><Input inputMode="decimal" value={reglage.seuil} onChange={(e) => setReglage({ ...reglage, seuil: filtrerDecimal(e.target.value) })} /></Field>
            {erreur && <div role="alert" className="col-span-2 text-[13px] text-rouge-texte">{erreur}</div>}
          </div>
        )}
      </Modal>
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
