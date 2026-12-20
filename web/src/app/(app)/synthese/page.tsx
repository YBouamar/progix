"use client";

import { Suspense, useCallback, useEffect, useMemo, useRef, useState } from "react";
import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { ArrowDown, ArrowUp, BarChart3, ChevronDown, Eye, FileSpreadsheet, Printer, Search } from "lucide-react";
import { AttenteLignes } from "@/components/ui/attente";
import { Input, Select } from "@/components/ui/input";
import { BadgeEntite } from "@/components/badge-entite";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { useThemesEntite } from "@/lib/themes-entite";
import { cn, formatNombre } from "@/lib/utils";
import {
  CLES_FILTRES, cheminEtat, filtresActifs, formatIndicateur, formatValeur, lireCatalogue, NUMERIQUES, simple, trier,
  type Catalogue, type CleFiltre, type DefinitionEtat, type Etat, type Filtres, type Ligne, type References, type Section,
} from "@/lib/synthese";

export default function SynthesePage() {
  return <Suspense fallback={<AttenteLignes />}><CentreInfos /></Suspense>;
}

type Vue = "apercu" | "stat";

/**
 * Synthèse : « Centre d'infos, édition et interrogation des données » (2026-12-20), sur le modèle de l'ancien logiciel de l'entreprise.
 * À gauche la liste des états ; à droite un panneau de critères commun à tous les états, où seuls les critères de l'état choisi (en rouge)
 * sont pris en compte ; actions Aperçu, Imprimer (PDF), Excel et Statistique. L'état, les critères et la vue restent dans l'adresse.
 * Réservée au droit « synthese » (réglé par fonction, contrôlé par l'API) ; un compte limité à une société ne voit que la sienne.
 */
function CentreInfos() {
  const { user } = useAuth();
  const router = useRouter();
  const pathname = usePathname();
  const adresse = useSearchParams();
  const [catalogue, setCatalogue] = useState<Catalogue | null>(null);
  const [refs, setRefs] = useState<References | null>(null);
  const [donnees, setDonnees] = useState<Etat | null>(null);
  const [erreur, setErreur] = useState("");
  const [chargement, setChargement] = useState(false);
  const [relance, setRelance] = useState(0);
  const [listeOuverte, setListeOuverte] = useState(false);
  const resultat = useRef<HTMLDivElement>(null);

  useEffect(() => {
    lireCatalogue().then(setCatalogue).catch((e) => setErreur(e instanceof ApiError ? e.message : "Les états n'ont pas pu être chargés."));
    api<References>("/synthese/references").then(setRefs).catch(() => setRefs(null));
  }, []);

  const etats = useMemo(() => catalogue?.themes.flatMap((t) => t.etats) ?? [], [catalogue]);
  const codeAdresse = adresse.get("etat");
  const code = codeAdresse ? (catalogue?.remplaces[codeAdresse] ?? codeAdresse) : etats[0]?.code ?? null;
  const def = etats.find((e) => e.code === code) ?? null;
  const vue = (adresse.get("vue") as Vue | null) ?? null;
  const tri = { cle: adresse.get("tri"), desc: adresse.get("sens") === "desc" };

  const filtres = useMemo(() => {
    const f: Filtres = {};
    for (const k of CLES_FILTRES) { const v = adresse.get(k); if (v) f[k] = v; }
    return f;
  }, [adresse]);
  const actifs = useMemo(() => (def ? filtresActifs(def, filtres) : {}), [def, filtres]);
  const cleActifs = JSON.stringify(actifs);
  const manque = !!def?.requis && !actifs[def.requis as CleFiltre];

  /** Met à jour l'adresse (sans recharger ni faire défiler la page). */
  const modifier = useCallback((valeurs: Record<string, string | null>) => {
    const q = new URLSearchParams(adresse.toString());
    for (const [k, v] of Object.entries(valeurs)) { if (v) q.set(k, v); else q.delete(k); }
    router.replace(`${pathname}${q.toString() ? `?${q}` : ""}`, { scroll: false });
  }, [adresse, pathname, router]);
  const changer = useCallback((cle: CleFiltre, valeur: string) => modifier({ [cle]: valeur || null }), [modifier]);

  // Calcul de l'état affiché (aperçu ou statistique), relancé à chaque changement des critères qu'il prend en compte.
  useEffect(() => {
    if (!def || !vue || manque) { setDonnees(null); return; }
    let annule = false;
    setChargement(true); setErreur("");
    api<Etat>(cheminEtat(def.code, JSON.parse(cleActifs) as Filtres, "", tri))
      .then((e) => { if (!annule) setDonnees(e); })
      .catch((e) => { if (!annule) { setDonnees(null); setErreur(e instanceof ApiError ? e.message : "L'état n'a pas pu être calculé."); } })
      .finally(() => { if (!annule) setChargement(false); });
    return () => { annule = true; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [def, vue, manque, cleActifs, tri.cle, tri.desc, relance]);

  const montrer = (v: Vue) => {
    if (v === vue) setRelance((n) => n + 1); else modifier({ vue: v });
    setListeOuverte(false);
    setTimeout(() => resultat.current?.scrollIntoView({ behavior: "smooth", block: "start" }), 50);
  };

  const choisir = (e: DefinitionEtat) => {
    // Le tri d'un état ne vaut pas pour un autre ; la vue ouverte suit le nouvel état.
    modifier({ etat: e.code, tri: null, sens: null });
    setListeOuverte(false);
  };

  if (!catalogue) return erreur ? <Erreur message={erreur} /> : <AttenteLignes />;

  const pdf = def ? `/api${cheminEtat(def.code, actifs, "/pdf", tri)}` : "";
  const excel = def ? `/api${cheminEtat(def.code, actifs, "/excel", tri)}` : "";

  return (
    <div className="mx-auto max-w-[1500px]">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h1 className="font-display text-2xl font-bold">Synthèse</h1>
          <p className="mt-0.5 text-[13px] text-secondaire">Centre d&apos;infos : édition et interrogation des données</p>
        </div>
      </div>

      <div className="mt-4 grid grid-cols-1 gap-4 lg:grid-cols-[320px_minmax(0,1fr)]">
        {/* Liste des états et actions */}
        <aside className="flex flex-col gap-3">
          <ListeEtats catalogue={catalogue} code={code} onChoisir={choisir} ouverte={listeOuverte} onOuvrir={() => setListeOuverte(true)} />
          <Actions className="hidden lg:flex lg:flex-col" vue={vue} pret={!!def && !manque} pdf={pdf} excel={excel} onVue={montrer} />
        </aside>

        {/* Critères communs */}
        <section aria-labelledby="titre-criteres" className="rounded-xl border border-bordure bg-white">
          {def && (
            <div className="border-b border-bordure px-4 py-3">
              <h2 id="titre-criteres" className="font-display text-[16px] font-bold text-marine">{def.titre}</h2>
              <p className="mt-0.5 text-[12.5px] leading-snug text-secondaire">
                {def.description}{def.periode && <> Les dates « Date du / Au » portent sur la {def.periode}.</>}
              </p>
            </div>
          )}
          {def && <Criteres def={def} filtres={filtres} refs={refs} changer={changer} entiteImposee={user?.entite ?? refs?.entiteImposee ?? null} />}
          <p className="border-t border-bordure px-4 py-2.5 text-[12px] text-rouge-texte">
            * Uniquement les éléments en rouge sont pris en compte pour l&apos;état en cours.
          </p>
        </section>
      </div>

      {/* Actions sur téléphone et tablette : sous les critères, au doigt. */}
      <Actions className="mt-3 grid grid-cols-2 gap-2 sm:grid-cols-4 lg:hidden" vue={vue} pret={!!def && !manque} pdf={pdf} excel={excel} onVue={montrer} />

      <div ref={resultat} className="scroll-mt-4">
        <Erreur message={erreur} />
        {def && manque && vue && (
          <p className="mt-5 rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">
            Choisissez un {def.requis} dans les critères pour établir cet état.
          </p>
        )}
        {vue && chargement && !donnees && <AttenteLignes className="mt-5" />}
        {!vue && def && (
          <p className="mt-5 rounded-xl border border-dashed border-bordure-forte px-4 py-6 text-center text-[13px] text-secondaire">
            Réglez les critères en rouge puis cliquez sur <strong>Aperçu</strong> pour afficher l&apos;état, ou sur <strong>Imprimer</strong> pour le PDF.
          </p>
        )}
        {vue && donnees && def && (
          <div className={cn("mt-5", chargement && "opacity-60")}>
            <div className="mb-3 flex flex-wrap items-baseline justify-between gap-2">
              <h2 className="font-display text-lg font-bold">{donnees.titre}</h2>
              <div className="inline-flex rounded-lg border border-bordure bg-white p-0.5 text-[13px]" role="group" aria-label="Vue">
                {([["apercu", "Aperçu"], ["stat", "Statistique"]] as const).map(([v, l]) => (
                  <button key={v} type="button" onClick={() => montrer(v)} aria-pressed={vue === v}
                    className={cn("h-8 cursor-pointer rounded-md px-3 font-semibold", vue === v ? "bg-marine text-white" : "text-secondaire hover:text-texte")}>{l}</button>
                ))}
              </div>
            </div>
            {donnees.filtres.length > 0 && (
              <p className="mb-3 text-[12px] leading-relaxed text-attenue">{donnees.filtres.filter((x) => !/: ?$/.test(x.trim()) && !/: +Au : *$/.test(x)).join(" · ")}</p>
            )}
            {vue === "apercu" ? <Apercu etat={donnees} tri={tri} onTri={(cle) => modifier({ tri: cle, sens: tri.cle === cle && !tri.desc ? "desc" : null })} />
              : <Statistique etat={donnees} />}
          </div>
        )}
      </div>
    </div>
  );
}

function Erreur({ message }: { message: string }) {
  return message ? <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{message}</div> : null;
}

// ------------------------------------------------------------------ Liste des états

function ListeEtats({ catalogue, code, onChoisir, ouverte, onOuvrir }: {
  catalogue: Catalogue; code: string | null; onChoisir: (e: DefinitionEtat) => void; ouverte: boolean; onOuvrir: () => void;
}) {
  const [texte, setTexte] = useState("");
  const courant = catalogue.themes.flatMap((t) => t.etats).find((e) => e.code === code);
  const themes = useMemo(() => {
    const mots = simple(texte).split(/\s+/).filter(Boolean);
    return catalogue.themes.map((t) => ({ ...t, etats: t.etats.filter((e) => mots.every((m) => simple(`${e.titre} ${e.description}`).includes(m))) }))
      .filter((t) => t.etats.length > 0);
  }, [catalogue, texte]);

  return (
    <div className="rounded-xl border border-bordure bg-white">
      <div className="flex items-center justify-between gap-2 border-b border-bordure px-3 py-2.5">
        <h2 className="font-display text-[14px] font-bold underline decoration-bordure-forte underline-offset-4">Liste des états</h2>
      </div>
      {/* Téléphone : l'état choisi, la liste s'ouvre à la demande. */}
      {!ouverte && courant && (
        <button type="button" onClick={onOuvrir}
          className="flex min-h-12 w-full cursor-pointer items-center justify-between gap-2 px-3 py-2 text-left lg:hidden">
          <span><span className="block text-[11.5px] text-attenue">État choisi</span><span className="font-semibold text-marine">{courant.titre}</span></span>
          <span className="inline-flex items-center gap-1 text-[13px] font-semibold text-secondaire">Changer<ChevronDown size={16} aria-hidden /></span>
        </button>
      )}
      <div className={cn(!ouverte && courant ? "hidden lg:block" : "block")}>
        <label className="relative block px-3 pt-2.5">
          <span className="sr-only">Rechercher un état</span>
          <Search size={15} aria-hidden className="pointer-events-none absolute left-6 top-1/2 mt-1 -translate-y-1/2 text-attenue" />
          <Input value={texte} onChange={(e) => setTexte(e.target.value)} placeholder="Rechercher un état" className="h-9 pl-9" />
        </label>
        <div className="max-h-[60vh] overflow-y-auto px-1.5 py-2 lg:max-h-[min(540px,calc(100vh-280px))]">
          {themes.length === 0 && <p className="px-2 py-4 text-center text-[13px] text-secondaire">Aucun état ne correspond.</p>}
          {themes.map((t, i) => (
            <div key={t.titre} className={cn(i > 0 && "mt-2 border-t border-bordure pt-2")}>
              {i > 0 && <p className="px-2 pb-1 text-[11px] font-semibold uppercase tracking-wide text-attenue">{t.titre}</p>}
              <ul role="listbox" aria-label={t.titre}>
                {t.etats.map((e) => {
                  const choisi = e.code === code;
                  return (
                    <li key={e.code} role="option" aria-selected={choisi}>
                      <button type="button" onClick={() => onChoisir(e)} title={e.description}
                        className={cn("flex min-h-10 w-full cursor-pointer items-center rounded-md px-2.5 py-1.5 text-left text-[13.5px] lg:min-h-0",
                          choisi ? "bg-marine font-semibold text-white" : "text-texte hover:bg-fond")}>
                        {e.titre}
                      </button>
                    </li>
                  );
                })}
              </ul>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Actions

function Actions({ className, vue, pret, pdf, excel, onVue }: {
  className?: string; vue: Vue | null; pret: boolean; pdf: string; excel: string; onVue: (v: Vue) => void;
}) {
  const base = "inline-flex h-11 items-center justify-center gap-2 rounded-lg px-4 text-sm font-semibold lg:justify-start";
  const inactif = "pointer-events-none opacity-50";
  return (
    <div className={cn("gap-2", className)}>
      <button type="button" onClick={() => onVue("apercu")} className={cn(base, "cursor-pointer bg-marine text-white hover:bg-marine-fonce", vue === "apercu" && "ring-2 ring-marine/30")}>
        <Eye size={17} aria-hidden />Aperçu
      </button>
      <a href={pdf} target="_blank" rel="noreferrer" aria-disabled={!pret} className={cn(base, "border border-bordure-forte bg-white hover:bg-fond", !pret && inactif)}>
        <Printer size={17} aria-hidden />Imprimer
      </a>
      <a href={excel} aria-disabled={!pret} className={cn(base, "border border-bordure-forte bg-white hover:bg-fond", !pret && inactif)}>
        <FileSpreadsheet size={17} aria-hidden />Excel
      </a>
      <button type="button" onClick={() => onVue("stat")} className={cn(base, "cursor-pointer border border-bordure-forte bg-white hover:bg-fond", vue === "stat" && "border-marine text-marine")}>
        <BarChart3 size={17} aria-hidden />Statistique
      </button>
    </div>
  );
}

// ------------------------------------------------------------------ Critères

/** Ligne du panneau : libellé à gauche (en rouge si le critère est pris en compte), champ à droite ; un critère inactif est grisé et masqué sur téléphone. */
function Rangee({ label, actif, children, className }: { label: string; actif: boolean; children: React.ReactNode; className?: string }) {
  return (
    <div className={cn("flex flex-col gap-1 md:grid md:grid-cols-[132px_minmax(0,1fr)] md:items-center md:gap-2", !actif && "hidden md:grid", className)}>
      <span className={cn("text-[13px]", actif ? "font-semibold text-rouge-texte" : "text-attenue")}>{label}</span>
      <div className={cn("min-w-0", !actif && "opacity-55")}>{children}</div>
    </div>
  );
}

function Case({ label, actif, coche, onChange }: { label: string; actif: boolean; coche: boolean; onChange: (v: boolean) => void }) {
  return (
    <label className={cn("inline-flex min-h-10 items-center gap-2 text-[13px]", actif ? "cursor-pointer font-semibold text-rouge-texte" : "hidden text-attenue md:inline-flex")}>
      <input type="checkbox" className="h-[18px] w-[18px] accent-[var(--color-marine)]" disabled={!actif} checked={actif && coche} onChange={(e) => onChange(e.target.checked)} />
      {label}
    </label>
  );
}

/** Saisie libre (produit, facture, montant) : l'adresse n'est mise à jour qu'après une courte pause, à la sortie du champ ou sur Entrée. */
function Saisie({ valeur, onValider, ...props }: { valeur?: string; onValider: (v: string) => void } & Omit<React.InputHTMLAttributes<HTMLInputElement>, "value" | "onChange">) {
  const [texte, setTexte] = useState(valeur ?? "");
  useEffect(() => setTexte(valeur ?? ""), [valeur]);
  useEffect(() => {
    if (texte === (valeur ?? "")) return;
    const t = setTimeout(() => onValider(texte.trim()), 600);
    return () => clearTimeout(t);
  }, [texte, valeur, onValider]);
  return <Input {...props} value={texte} onChange={(e) => setTexte(e.target.value)} onBlur={() => texte !== (valeur ?? "") && onValider(texte.trim())}
    onKeyDown={(e) => { if (e.key === "Enter") onValider(texte.trim()); }} className={cn("h-9", props.className)} />;
}

/** Choix dans une longue liste (clients, projets) : saisie avec suggestions, valable sur ordinateur et téléphone. */
function Choix({ id, valeur, options, onChange, disabled }: { id: string; valeur?: string; options: { id: string; libelle: string }[]; onChange: (id: string) => void; disabled: boolean }) {
  const courant = options.find((o) => o.id === valeur)?.libelle ?? "";
  const [texte, setTexte] = useState(courant);
  useEffect(() => setTexte(courant), [courant]);
  return (
    <>
      <Input list={id} value={texte} placeholder="Tous" disabled={disabled} className="h-9" onChange={(e) => {
        const t = e.target.value;
        setTexte(t);
        const o = options.find((x) => x.libelle === t);
        if (o) onChange(o.id); else if (!t) onChange("");
      }} />
      <datalist id={id}>{options.map((o) => <option key={o.id} value={o.libelle} />)}</datalist>
    </>
  );
}

const PETIT = "h-9";
/** Champ de date : il se partage la largeur sur téléphone, garde une taille fixe sur ordinateur. */
const DATE = "min-w-0 flex-1 md:max-w-[180px]";

function Criteres({ def, filtres, refs, changer, entiteImposee }: {
  def: DefinitionEtat; filtres: Filtres; refs: References | null; changer: (cle: CleFiltre, valeur: string) => void; entiteImposee: string | null;
}) {
  const a = (c: string) => def.criteres.includes(c);
  const v = (k: CleFiltre) => (filtres[k] ?? "");
  const coche = (k: CleFiltre) => filtres[k] === "1";
  const basculer = (k: CleFiltre) => (b: boolean) => changer(k, b ? "1" : "");
  const projets = (refs?.projets ?? []).filter((p) => !filtres.client || p.clientId === filtres.client);
  const intervalle = (cle: "periode" | "livraison", du: CleFiltre, au: CleFiltre, label: string) => (
    <Rangee label={label} actif={a(cle)} className="xl:col-span-2">
      <div className="flex items-center gap-2">
        <Input type="date" aria-label={`${label} : début`} className={cn(PETIT, DATE)} disabled={!a(cle)} value={v(du)} max={v(au) || undefined} onChange={(e) => changer(du, e.target.value)} />
        <span className="shrink-0 text-[13px] text-secondaire">Au</span>
        <Input type="date" aria-label={`${label} : fin`} className={cn(PETIT, DATE)} disabled={!a(cle)} value={v(au)} min={v(du) || undefined} onChange={(e) => changer(au, e.target.value)} />
      </div>
    </Rangee>
  );

  return (
    <div className="px-4 py-3">
      <div className="flex flex-wrap gap-x-6 gap-y-0">
        <Case label="Avec détail" actif={a("detail")} coche={coche("detail")} onChange={basculer("detail")} />
        <Case label="Avec tri sur date livraison" actif={a("triLivraison")} coche={coche("triLiv")} onChange={basculer("triLiv")} />
        <Case label="Groupage par client" actif={a("groupage")} coche={coche("groupage")} onChange={basculer("groupage")} />
        <Case label="Liste groupée par produit" actif={a("groupeProduit")} coche={coche("parProduit")} onChange={basculer("parProduit")} />
      </div>
      <div className="mt-2 grid grid-cols-1 gap-x-6 gap-y-2.5 xl:grid-cols-2">
        {intervalle("periode", "du", "au", "Date du")}
        {intervalle("livraison", "livDu", "livAu", "Livraison du")}
        <Rangee label="Société" actif={a("entite")}>
          {/* Compte limité à une société : elle est imposée par l'API, le choix ne s'affiche pas. */}
          {entiteImposee ? <div className="flex h-9 items-center"><BadgeEntite entite={entiteImposee} long /></div> : (
            <Select className={PETIT} disabled={!a("entite")} value={v("entite")} onChange={(e) => changer("entite", e.target.value)}>
              <option value="">Les deux sociétés</option>
              {(refs?.entites ?? []).map((x) => <option key={x.code} value={x.code}>{x.libelle}</option>)}
            </Select>
          )}
        </Rangee>
        <Rangee label={def.requis === "client" ? "Nom du client *" : "Nom du client"} actif={a("client")}>
          <Choix id="crit-client" disabled={!a("client")} valeur={filtres.client} onChange={(id) => changer("client", id)}
            options={(refs?.clients ?? []).map((c) => ({ id: c.id, libelle: c.nom }))} />
        </Rangee>
        <Rangee label={def.requis === "projet" ? "Projet attaché *" : "Projet attaché"} actif={a("projet")}>
          <Choix id="crit-projet" disabled={!a("projet")} valeur={filtres.projet} onChange={(id) => changer("projet", id)}
            options={projets.map((p) => ({ id: p.id, libelle: `${p.code} · ${p.libelle}` }))} />
        </Rangee>
        <Rangee label="Commercial(e)" actif={a("commercial")}>
          <Select className={PETIT} disabled={!a("commercial")} value={v("commercial")} onChange={(e) => changer("commercial", e.target.value)}>
            <option value="">Tous</option>
            {(refs?.commerciaux ?? []).map((x) => <option key={x.id} value={x.id}>{x.nom}</option>)}
          </Select>
        </Rangee>
        <Rangee label="Activité" actif={a("activite")}>
          <Select className={PETIT} disabled={!a("activite")} value={v("activite")} onChange={(e) => changer("activite", e.target.value)}>
            <option value="">Toutes les activités</option>
            {(refs?.activites ?? []).map((x) => <option key={x.code} value={x.code}>{x.libelle}</option>)}
          </Select>
        </Rangee>
        <Rangee label="Mode de règlement" actif={a("mode")}>
          <Select className={PETIT} disabled={!a("mode")} value={v("mode")} onChange={(e) => changer("mode", e.target.value)}>
            <option value="">Tous</option>
            {(refs?.modes ?? []).map((x) => <option key={x.code} value={x.code}>{x.libelle}</option>)}
          </Select>
        </Rangee>
        <Rangee label="État du règlement" actif={a("etatReglement")}>
          <Select className={PETIT} disabled={!a("etatReglement")} value={v("etatRgl")} onChange={(e) => changer("etatRgl", e.target.value)}>
            <option value="">Valides (ni annulés ni retournés)</option>
            {(refs?.etatsReglement ?? []).map((x) => <option key={x.code} value={x.code}>{x.libelle}</option>)}
          </Select>
        </Rangee>
        <Rangee label="Famille produit" actif={a("famille")}>
          <Select className={PETIT} disabled={!a("famille")} value={v("famille")} onChange={(e) => changer("famille", e.target.value)}>
            <option value="">Toutes (dalles, zones et articles)</option>
            {(refs?.familles ?? []).map((x) => <option key={x} value={x}>{x}</option>)}
          </Select>
        </Rangee>
        <Rangee label="Nom du produit" actif={a("produit")}>
          <Saisie disabled={!a("produit")} valeur={filtres.produit} onValider={(t) => changer("produit", t)} placeholder="Dalle, zone (référence, emplacement) ou article" />
        </Rangee>
        <Rangee label="Mesure" actif={a("mesure")}>
          <Select className={PETIT} disabled={!a("mesure")} value={v("mesure")} onChange={(e) => changer("mesure", e.target.value)}>
            <option value="">Toutes</option>
            {(refs?.mesures ?? []).map((x) => <option key={x} value={x}>{x}</option>)}
          </Select>
        </Rangee>
        <Rangee label="Montant solde >=" actif={a("solde")}>
          <Saisie disabled={!a("solde")} valeur={filtres.solde} onValider={(t) => changer("solde", t.replace(/[^\d,.-]/g, ""))} inputMode="decimal" placeholder="0,00" />
        </Rangee>
        <Rangee label="Devis confirmé" actif={a("devisConfirme")}>
          <Select className={PETIT} disabled={!a("devisConfirme")} value={v("confirme")} onChange={(e) => changer("confirme", e.target.value)}>
            <option value="">Tout</option><option value="oui">Oui (validé)</option><option value="non">Non</option>
          </Select>
        </Rangee>
        <Rangee label="Devis" actif={a("devisSurface")}>
          <Select className={PETIT} disabled={!a("devisSurface")} value={v("surface")} onChange={(e) => changer("surface", e.target.value)}>
            <option value="">Liste sans total surface</option><option value="1">Liste avec total surface</option>
          </Select>
        </Rangee>
        <Rangee label="Facture n°" actif={a("facture")}>
          <Saisie disabled={!a("facture")} valeur={filtres.facture} onValider={(t) => changer("facture", t)} placeholder="Numéro ou partie du numéro" />
        </Rangee>
        <Rangee label="Taux TVA" actif={a("tva")}>
          <Saisie disabled={!a("tva")} valeur={filtres.tva} onValider={(t) => changer("tva", t.replace(/[^\d,.]/g, ""))} inputMode="decimal" placeholder="Tous (20, 0...)" />
        </Rangee>
        {def.choix && (
          <Rangee label={def.choix.libelle} actif>
            <Select className={PETIT} value={v("choix") || def.choix.defaut || ""} onChange={(e) => changer("choix", e.target.value)}>
              {!def.choix.defaut && <option value="">Tous</option>}
              {def.choix.options.map((o) => <option key={o.code} value={o.code}>{o.libelle}</option>)}
            </Select>
          </Rangee>
        )}
        {/* Critères de l'ancien logiciel sans donnée dans PROGIX : visibles pour la ressemblance, jamais pris en compte. */}
        <Rangee label="Détail BL" actif={false}><Select className={PETIT} disabled><option>Détail normal</option></Select></Rangee>
        <Rangee label="Date de remise" actif={false}><Input className={PETIT} disabled placeholder="Non suivie dans PROGIX" /></Rangee>
        <Rangee label="Date de valeur" actif={false}><Input className={PETIT} disabled placeholder="Non suivie dans PROGIX" /></Rangee>
        <Rangee label="Camion n°" actif={false}><Input className={PETIT} disabled placeholder="Non porté par le bon" /></Rangee>
        <Rangee label="Montant non affecté" actif={false}><input type="checkbox" disabled className="h-[18px] w-[18px]" aria-label="Montant non affecté" /></Rangee>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Aperçu

function Apercu({ etat, tri, onTri }: { etat: Etat; tri: { cle: string | null; desc: boolean }; onTri: (cle: string) => void }) {
  const [triLocal, setTriLocal] = useState<Record<number, { cle: string | null; desc: boolean }>>({});
  return (
    <div className="flex flex-col gap-5">
      {etat.indicateurs.length > 0 && (
        <dl className="flex flex-wrap gap-2">
          {etat.indicateurs.map((i) => (
            <div key={i.libelle} className="rounded-lg border border-bordure bg-white px-3 py-1.5">
              <dt className="text-[11.5px] text-secondaire">{i.libelle}</dt>
              <dd className={cn("font-display text-[15px] font-bold", i.alerte && "text-rouge-texte")}>{formatIndicateur(i)}</dd>
            </div>
          ))}
        </dl>
      )}
      {etat.sections.map((s, n) => n === 0
        // Premier tableau : trié par l'API (le tri suit l'impression et l'export, et respecte les groupages).
        ? <Tableau key={`0-${s.titre}`} section={s} tri={tri} onTri={onTri} serveur />
        : <Tableau key={`${n}-${s.titre}`} section={s} tri={triLocal[n] ?? { cle: null, desc: false }}
            onTri={(cle) => setTriLocal((t) => ({ ...t, [n]: { cle, desc: t[n]?.cle === cle ? !t[n]!.desc : false } }))} />)}
    </div>
  );
}

/** Tableau dense : en-têtes triables, sous-totaux en gras, total en pied ; en cartes sur téléphone (classe tableau-cartes). */
function Tableau({ section, tri, onTri, serveur }: { section: Section; tri: { cle: string | null; desc: boolean }; onTri: (cle: string) => void; serveur?: boolean }) {
  const lignes = useMemo(() => (serveur ? section.lignes : trier(section.lignes, tri.cle, tri.desc)), [section.lignes, tri, serveur]);
  const aTotal = section.colonnes.some((c) => c.total) && section.nombre > 0;
  const triable = !section.lignes.some((l) => l.genre) || serveur;
  return (
    <section>
      {section.titre && <h3 className="mb-2 font-display text-[15px] font-bold text-marine">{section.titre} <span className="font-sans text-[12px] font-normal text-attenue">({section.nombre})</span></h3>}
      {lignes.length === 0 ? (
        <p className="rounded-xl border border-bordure bg-white px-4 py-6 text-center text-[13px] text-secondaire">{section.vide}</p>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-bordure-forte bg-white">
          <table className="tableau-cartes w-full border-collapse text-left text-[12.5px] md:min-w-[900px]">
            <thead className="bg-fond text-[11.5px] text-texte">
              <tr>
                {section.colonnes.map((c) => {
                  const actif = tri.cle === c.cle;
                  return (
                    <th key={c.cle} className={cn("border-b border-r border-bordure-forte px-2.5 py-2 text-center font-semibold last:border-r-0")}
                      aria-sort={actif ? (tri.desc ? "descending" : "ascending") : "none"}>
                      {triable ? (
                        <button type="button" onClick={() => onTri(c.cle)} className={cn("inline-flex cursor-pointer items-center gap-1 hover:text-marine", actif && "text-marine")}>
                          {c.titre}{actif && (tri.desc ? <ArrowDown size={12} aria-hidden /> : <ArrowUp size={12} aria-hidden />)}
                        </button>
                      ) : c.titre}
                    </th>
                  );
                })}
              </tr>
            </thead>
            <tbody>
              {lignes.map((l, i) => <LigneTableau key={i} ligne={l} colonnes={section.colonnes} />)}
            </tbody>
            {aTotal && (
              <tfoot className="border-t-2 border-texte bg-fond font-bold">
                <tr>
                  {section.colonnes.map((c, j) => (
                    <td key={c.cle} data-label={j === 0 || !c.total ? "" : c.titre}
                      className={cn("border-r border-bordure px-2.5 py-2 last:border-r-0", NUMERIQUES.includes(c.type) && "text-right tabular-nums md:whitespace-nowrap")}>
                      {c.total ? formatValeur(section.totaux[c.cle] ?? 0, c.type) : j === 0 ? `Total (${section.nombre})` : ""}
                    </td>
                  ))}
                </tr>
              </tfoot>
            )}
          </table>
        </div>
      )}
    </section>
  );
}

function LigneTableau({ ligne: l, colonnes }: { ligne: Ligne; colonnes: Section["colonnes"] }) {
  const { lisere } = useThemesEntite();
  const sousTotal = l.genre === "sous-total";
  return (
    <tr style={l.entite && !sousTotal ? lisere(l.entite) : undefined}
      className={cn("border-b border-bordure last:border-0", sousTotal ? "bg-neutre-fond font-bold" : "hover:bg-fond/70")}>
      {colonnes.map((c, j) => {
        const v = l.valeurs[c.cle];
        const texte = formatValeur(v, c.type);
        return (
          <td key={c.cle} data-label={c.titre}
            className={cn("border-r border-bordure px-2.5 py-1.5 align-top last:border-r-0", NUMERIQUES.includes(c.type) && "text-right tabular-nums",
              c.type === "date" && "md:text-center",
              // Colonnes courtes (numéros, dates, montants) sur une ligne ; les textes longs (client, projet, produit) se replient.
              (c.largeur < 1.8 || NUMERIQUES.includes(c.type)) && !sousTotal && "md:whitespace-nowrap", j === 0 && !sousTotal && "font-semibold")}>
            {c.type === "entite" ? <BadgeEntite entite={typeof v === "string" ? v : null} />
              : j === 0 && l.lien ? <Link href={l.lien} className="hover:text-marine hover:underline">{texte}</Link>
              : texte}
          </td>
        );
      })}
    </tr>
  );
}

// ------------------------------------------------------------------ Statistique

type Part = { cle: string; valeur: number; lignes: number };

/** Répartition des lignes ordinaires par une clé, triée par valeur (les 8 premières, le reste regroupé). */
function repartir(lignes: Ligne[], cle: (l: Ligne) => string, valeur: (l: Ligne) => number, ordre: "valeur" | "cle" = "valeur"): Part[] {
  const m = new Map<string, Part>();
  for (const l of lignes) {
    const k = cle(l) || "Sans valeur";
    const p = m.get(k) ?? { cle: k, valeur: 0, lignes: 0 };
    p.valeur += valeur(l); p.lignes += 1; m.set(k, p);
  }
  const parts = [...m.values()];
  if (ordre === "cle") return parts.sort((a, b) => a.cle.localeCompare(b.cle));
  parts.sort((a, b) => Math.abs(b.valeur) - Math.abs(a.valeur));
  if (parts.length <= 9) return parts;
  const reste = parts.slice(8);
  return [...parts.slice(0, 8), { cle: `Autres (${reste.length})`, valeur: reste.reduce((s, p) => s + p.valeur, 0), lignes: reste.reduce((s, p) => s + p.lignes, 0) }];
}

const MOIS = ["janv.", "févr.", "mars", "avr.", "mai", "juin", "juil.", "août", "sept.", "oct.", "nov.", "déc."];

/** Vue « Statistique » : totaux de l'état et répartition du montant principal par client, par mois et par commercial, selon les colonnes de l'état. */
function Statistique({ etat }: { etat: Etat }) {
  const s = etat.sections[0];
  if (!s) return null;
  const lignes = s.lignes.filter((l) => !l.genre);
  const colonne = s.colonnes.find((c) => c.cle === etat.statistique) ?? s.colonnes.filter((c) => c.total && c.type === "montant").at(-1) ?? null;
  const valeur = (l: Ligne) => (colonne ? Number(l.valeurs[colonne.cle] ?? 0) : 1);
  const date = s.colonnes.find((c) => c.type === "date");
  const axes: { titre: string; parts: Part[] }[] = [];
  if (s.colonnes.some((c) => c.cle === "client")) axes.push({ titre: "Par client", parts: repartir(lignes, (l) => String(l.valeurs.client ?? ""), valeur) });
  if (date) axes.push({
    titre: `Par mois (${date.titre.toLowerCase()})`,
    parts: repartir(lignes, (l) => String(l.valeurs[date.cle] ?? "").slice(0, 7), valeur, "cle")
      .map((p) => ({ ...p, cle: /^\d{4}-\d{2}$/.test(p.cle) ? `${MOIS[Number(p.cle.slice(5)) - 1]} ${p.cle.slice(0, 4)}` : p.cle })),
  });
  if (s.colonnes.some((c) => c.cle === "commercial")) axes.push({ titre: "Par commercial", parts: repartir(lignes, (l) => String(l.valeurs.commercial ?? ""), valeur) });
  if (s.colonnes.some((c) => c.cle === "entite")) axes.push({ titre: "Par société", parts: repartir(lignes, (l) => String(l.valeurs.entite ?? ""), valeur) });
  const totaux = s.colonnes.filter((c) => c.total && c.cle !== "lignes").slice(0, 5);

  return (
    <div className="flex flex-col gap-4">
      <dl className="grid grid-cols-2 gap-2 sm:grid-cols-3 xl:grid-cols-6">
        <div className="rounded-xl border border-bordure bg-white px-3 py-2.5">
          <dt className="text-[12px] text-secondaire">Lignes</dt><dd className="font-display text-lg font-bold">{lignes.length.toLocaleString("fr-FR")}</dd>
        </div>
        {totaux.map((c) => (
          <div key={c.cle} className="rounded-xl border border-bordure bg-white px-3 py-2.5">
            <dt className="text-[12px] text-secondaire">{c.titre}</dt>
            <dd className="font-display text-lg font-bold">{formatValeur(s.totaux[c.cle] ?? 0, c.type)}{c.type === "montant" ? " DH" : ""}</dd>
          </div>
        ))}
      </dl>
      {lignes.length === 0 ? <p className="rounded-xl border border-bordure bg-white px-4 py-6 text-center text-[13px] text-secondaire">{s.vide}</p>
        : axes.length === 0 ? <p className="text-[13px] text-secondaire">Cet état n&apos;a pas de répartition par client, mois ou commercial.</p> : (
          <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
            {axes.map((a) => <Barres key={a.titre} titre={a.titre} parts={a.parts} unite={colonne ? colonne.titre : "Lignes"} />)}
          </div>
        )}
    </div>
  );
}

/** Barres horizontales d'une répartition : une couleur, la valeur écrite au bout, la part en pour cent. */
function Barres({ titre, parts, unite }: { titre: string; parts: Part[]; unite: string }) {
  const max = Math.max(...parts.map((p) => Math.abs(p.valeur)), 1);
  const total = parts.reduce((s, p) => s + p.valeur, 0);
  return (
    <section className="rounded-xl border border-bordure bg-white px-4 py-3">
      <h3 className="font-display text-[14px] font-bold">{titre}</h3>
      <p className="text-[11.5px] text-attenue">{unite}</p>
      <ul className="mt-2 flex flex-col gap-1.5">
        {parts.map((p) => (
          <li key={p.cle} className="grid grid-cols-[minmax(0,9rem)_minmax(0,1fr)] items-center gap-2 text-[12.5px] sm:grid-cols-[minmax(0,12rem)_minmax(0,1fr)]">
            <span className="truncate" title={p.cle}>{p.cle}</span>
            <span className="flex min-w-0 items-center gap-2">
              <span className="h-3 rounded-sm bg-marine/80" style={{ width: `${Math.max(1.5, (Math.abs(p.valeur) / max) * 100) * 0.62}%` }} aria-hidden />
              <span className="shrink-0 tabular-nums">{formatNombre(p.valeur)}</span>
              {total !== 0 && <span className="shrink-0 text-[11px] text-attenue">{Math.round((p.valeur / total) * 100)} %</span>}
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}
