"use client";

import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { Plus, Search } from "lucide-react";
import { api } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { ENTITES, TYPES_MOUVEMENT, formatQuantite } from "@/lib/negoce";
import { filtrerDecimal, formatDate, formatDH, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Alerte, TABLE_BOITE, TD, TH, THEAD, Vide, messageErreur } from "@/components/negoce/commun";
import { BadgeEntite } from "@/components/badge-entite";

type StockEntite = { entite: string; stock: number; seuilAlerte: number; sousSeuil: boolean; coutMoyen: number | null; valeur: number | null };
/** Ligne de l'état du stock : seuil et coût moyen n'existent que pour une entité choisie ; le détail par entité est dans `entites`. */
type LigneStock = {
  id: string; code: string; designation: string; categorie: string | null; unite: string | null; origine: string; stock: number; seuilAlerte: number | null; sousSeuil: boolean;
  kgParMetre: number | null; coutMoyen: number | null; valeur: number | null; entites: StockEntite[];
};
type Resume = { articles: LigneStock[]; sousSeuil: number; valeurTotale: number | null };
type Mouvement = { id: string; entite: string; code: string; designation: string; type: string; quantite: number; coutUnitaire: number | null; date: string; motif: string | null; piece: string | null; par: string };

/** L'adresse porte les filtres par colonne. */
export default function StockPage() {
  return <Suspense fallback={null}><Stock /></Suspense>;
}

/** Filtres par colonne (décidé le 2026-12-17), sur les listes chargées, en plus de l'entité, de la recherche et du seuil. */
const COLONNES_STOCK: ColonneFiltre<LigneStock>[] = [
  { cle: "article", libelle: "Article", type: "texte", valeur: (a) => `${a.designation} ${a.code}` },
  { cle: "stockQte", libelle: "Stock", type: "nombre", valeur: (a) => a.stock },
  { cle: "seuil", libelle: "Seuil", type: "nombre", valeur: (a) => a.seuilAlerte },
  { cle: "coutMoyen", libelle: "Coût moyen", type: "nombre", valeur: (a) => a.coutMoyen },
  { cle: "valeur", libelle: "Valeur", type: "nombre", valeur: (a) => a.valeur },
];
const COLONNES_MOUVEMENTS: ColonneFiltre<Mouvement>[] = [
  { cle: "mvtDate", libelle: "Date", type: "date", valeur: (m) => m.date },
  { cle: "article", libelle: "Article", type: "texte", valeur: (m) => `${m.designation} ${m.code}` },
  { cle: "mvtType", libelle: "Type", type: "choix", options: Object.entries(TYPES_MOUVEMENT).map(([valeur, libelle]) => ({ valeur, libelle })), valeur: (m) => m.type },
  { cle: "mvtQuantite", libelle: "Quantité", type: "nombre", valeur: (m) => m.quantite },
  { cle: "mvtOrigine", libelle: "Origine", type: "texte", valeur: (m) => [m.piece, m.motif, m.par] },
];

function Stock() {
  const { user } = useAuth();
  const ecrit = peutEcrire(user, "negoce_stock");
  const [vue, setVue] = useState<"stock" | "mouvements">("stock");
  const [r, setR] = useState<Resume | null>(null);
  const [mouvements, setMouvements] = useState<Mouvement[] | null>(null);
  const [recherche, setRecherche] = useState("");
  const [sousSeuil, setSousSeuil] = useState(false);
  const [articleFiltre, setArticleFiltre] = useState<string>("");
  // Un stock par entité : vide pour voir toutes les entités, chaque article gardant alors son détail par entité.
  const [entite, setEntite] = useState("");
  const [erreur, setErreur] = useState("");
  const [saisie, setSaisie] = useState<LigneStock | "nouveau" | null>(null);
  const filtresStock = useFiltres(COLONNES_STOCK);
  const filtresMouvements = useFiltres(COLONNES_MOUVEMENTS);
  const articles = useMemo(() => filtrerLignes(r?.articles, filtresStock), [r, filtresStock]);
  const mouvementsVus = useMemo(() => filtrerLignes(mouvements, filtresMouvements), [mouvements, filtresMouvements]);

  const charger = useCallback(() => {
    const p = new URLSearchParams();
    if (recherche.trim()) p.set("recherche", recherche.trim());
    if (sousSeuil) p.set("sousSeuil", "true");
    if (entite) p.set("entite", entite);
    api<Resume>(`/negoce/stock?${p}`).then((x) => { setR(x); setErreur(""); }).catch((e) => setErreur(messageErreur(e, "Chargement impossible.")));
    const m = new URLSearchParams();
    if (articleFiltre) m.set("articleId", articleFiltre);
    if (entite) m.set("entite", entite);
    api<Mouvement[]>(`/negoce/mouvements?${m}`).then(setMouvements).catch(() => undefined);
  }, [recherche, sousSeuil, articleFiltre, entite]);
  useEffect(() => { const t = setTimeout(charger, 250); return () => clearTimeout(t); }, [charger]);

  const voitValeur = r?.valeurTotale !== null && r?.valeurTotale !== undefined;

  return (
    <div>
      <BarreFiltres filtres={vue === "stock" ? filtresStock : filtresMouvements} className="mb-5">
        <div className="flex gap-1.5" role="group" aria-label="Vue">
          {(["stock", "mouvements"] as const).map((v) => (
            <Button key={v} size="sm" variant={vue === v ? "default" : "outline"} onClick={() => setVue(v)}>{v === "stock" ? "État du stock" : "Mouvements"}</Button>
          ))}
        </div>
        <Select className="w-auto" aria-label="Entité" value={entite} onChange={(e) => setEntite(e.target.value)}>
          <option value="">Toutes les entités</option>
          {Object.entries(ENTITES).map(([code, label]) => <option key={code} value={code}>{label}</option>)}
        </Select>
        {vue === "stock" && (
          <>
            <div className="relative w-full max-w-xs">
              <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
              <Input className="pl-9" placeholder="Code ou désignation" aria-label="Recherche par code ou désignation" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
            </div>
            <label className="flex items-center gap-2 text-[14px]"><input type="checkbox" checked={sousSeuil} onChange={(e) => setSousSeuil(e.target.checked)} />Sous le seuil d&apos;alerte{r && r.sousSeuil > 0 ? ` (${r.sousSeuil})` : ""}</label>
          </>
        )}
        {vue === "mouvements" && articleFiltre && <Button size="sm" variant="ghost" onClick={() => setArticleFiltre("")}>Tous les articles</Button>}
        {ecrit && <Button className="ml-auto" onClick={() => setSaisie("nouveau")}><Plus size={16} />Nouveau mouvement</Button>}
      </BarreFiltres>
      <Alerte message={erreur} />

      {vue === "stock" && (
        <>
          {voitValeur && <p className="mb-3 text-[14px] text-secondaire">Valeur du stock{entite ? ` ${ENTITES[entite]}` : " des deux entités"} au coût moyen pondéré : <span className="font-display font-bold text-marine">{formatDH(r!.valeurTotale!)}</span></p>}
          {r && articles.length === 0 ? <Vide texte={r.articles.length > 0 ? "Aucun article ne correspond aux filtres." : "Aucun article en stock."} /> : (
            <div className={TABLE_BOITE}>
              <table className="w-full text-left">
                <thead className={THEAD}><tr><th className={TH}>Article</th><th className={`${TH} text-right`}>Stock</th>{entite && <th className={`${TH} text-right`}>Seuil</th>}{voitValeur && <>{entite && <th className={`${TH} text-right`}>Coût moyen</th>}<th className={`${TH} text-right`}>Valeur</th></>}<th className={TH}></th></tr></thead>
                <tbody>
                  {articles.map((a) => (
                    <tr key={a.id} className="border-b border-bordure last:border-0">
                      <td className={TD}><div className="font-semibold">{a.designation}</div><div className="font-display text-[12px] text-attenue">{a.code}{a.categorie ? ` · ${a.categorie}` : ""}</div></td>
                      <td className={`${TD} text-right`}>
                        <div className={`font-display font-bold ${entite && a.sousSeuil ? "text-rouge-texte" : ""}`}>{formatQuantite(a.stock)} {a.unite}</div>
                        {!entite && (
                          <div className="text-[12px] text-attenue">
                            {a.entites.map((e) => <span key={e.entite} className={`ml-2 whitespace-nowrap ${e.sousSeuil ? "text-rouge-texte" : ""}`}>{ENTITES[e.entite] ?? e.entite} {formatQuantite(e.stock)}</span>)}
                          </div>
                        )}
                      </td>
                      {entite && <td className={`${TD} text-right font-display text-secondaire`}>{a.seuilAlerte ? formatQuantite(a.seuilAlerte) : "-"}</td>}
                      {voitValeur && <>{entite && <td className={`${TD} text-right font-display`}>{formatDH(a.coutMoyen ?? 0)}</td>}<td className={`${TD} text-right font-display`}>{formatDH(a.valeur ?? 0)}</td></>}
                      <td className={`${TD} text-right`}>
                        {a.sousSeuil && <Badge ton="rouge">Sous le seuil</Badge>}{" "}
                        <Button variant="ghost" size="sm" onClick={() => { setArticleFiltre(a.id); setVue("mouvements"); }}>Historique</Button>
                        {ecrit && <Button variant="ghost" size="sm" onClick={() => setSaisie(a)}>Mouvement</Button>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}

      {vue === "mouvements" && (
        mouvements && mouvementsVus.length === 0 ? <Vide texte={mouvements.length > 0 ? "Aucun mouvement ne correspond aux filtres." : "Aucun mouvement de stock."} /> : (
          <div className={TABLE_BOITE}>
            <table className="w-full text-left">
              <thead className={THEAD}><tr><th className={TH}>Date</th><th className={TH}>Article</th>{!entite && <th className={TH}>Entité</th>}<th className={TH}>Type</th><th className={`${TH} text-right`}>Quantité</th><th className={TH}>Origine</th></tr></thead>
              <tbody>
                {mouvementsVus.map((m) => (
                  <tr key={m.id} className="border-b border-bordure last:border-0">
                    <td className={TD}>{formatDate(m.date)}</td>
                    <td className={TD}><div className="font-semibold">{m.designation}</div><div className="font-display text-[12px] text-attenue">{m.code}</div></td>
                    {!entite && <td className={TD}><BadgeEntite entite={m.entite} long /></td>}
                    <td className={TD}>{TYPES_MOUVEMENT[m.type] ?? m.type}</td>
                    <td className={`${TD} text-right font-display font-bold ${m.quantite < 0 ? "text-rouge-texte" : "text-vert-texte"}`}>{m.quantite > 0 ? "+" : ""}{formatQuantite(m.quantite)}</td>
                    <td className={TD}><div>{m.piece ?? m.motif ?? "-"}</div><div className="text-[12px] text-attenue">{m.par}{m.piece && m.motif ? ` · ${m.motif}` : ""}</div></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )
      )}

      {saisie && <FormMouvement depart={saisie === "nouveau" ? null : saisie} entiteDepart={entite} articles={r?.articles ?? []} onFermer={() => setSaisie(null)} onFait={() => { setSaisie(null); charger(); }} />}
    </div>
  );
}

function FormMouvement({ depart, entiteDepart, articles, onFermer, onFait }: { depart: LigneStock | null; entiteDepart: string; articles: LigneStock[]; onFermer: () => void; onFait: () => void }) {
  const { user } = useAuth();
  const modifieCout = peutEcrire(user, "negoce_prix_achat");
  const [articleId, setArticleId] = useState(depart?.id ?? "");
  const [entite, setEntite] = useState(entiteDepart);
  const [type, setType] = useState("entree");
  const [quantite, setQuantite] = useState("");
  const [enMetres, setEnMetres] = useState(false);
  const [cout, setCout] = useState("");
  const [date, setDate] = useState(new Date().toISOString().slice(0, 10));
  const [motif, setMotif] = useState("");
  const [erreur, setErreur] = useState("");
  const article = articles.find((a) => a.id === articleId);
  const peutMetres = !!article?.kgParMetre;
  const types = Object.entries(TYPES_MOUVEMENT).filter(([k]) => k !== "production" || article?.origine === "produit");
  const motifObligatoire = type === "inventaire" || type === "correction" || type === "sortie";
  const libelleQuantite = type === "inventaire" ? "Quantité comptée" : type === "correction" ? "Écart (négatif pour retirer)" : "Quantité";

  const valider = async () => {
    setErreur("");
    try {
      const n = lireNombre(quantite);
      const corps: Record<string, unknown> = { articleId, entite, type, date, motif };
      if (enMetres && peutMetres) corps.metres = n; else corps.quantite = n;
      if (modifieCout && cout && (type === "entree" || type === "production")) corps.coutUnitaire = lireNombre(cout);
      await api("/negoce/mouvements", { method: "POST", body: JSON.stringify(corps) });
      onFait();
    } catch (e) { setErreur(messageErreur(e)); }
  };

  return (
    <Modal open onOpenChange={(o) => !o && onFermer()} title="Mouvement de stock" description="Un mouvement enregistré ne se modifie pas : corrigez-le par un autre mouvement."
      footer={<><Button variant="outline" onClick={onFermer}>Annuler</Button><Button disabled={!articleId || !entite || !quantite || (motifObligatoire && !motif.trim())} onClick={valider}>Enregistrer</Button></>}>
      <Alerte message={erreur} />
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Article" required className="sm:col-span-2">
          <Select value={articleId} onChange={(e) => { setArticleId(e.target.value); setEnMetres(false); }}>
            <option value="">Choisir un article</option>{articles.map((a) => <option key={a.id} value={a.id}>{a.code} · {a.designation}</option>)}
          </Select>
        </Field>
        <Field label="Stock de l'entité" required className="sm:col-span-2">
          <Select value={entite} onChange={(e) => setEntite(e.target.value)}>
            <option value="">Choisir l&apos;entité</option>
            {Object.entries(ENTITES).map(([code, label]) => {
              const s = article?.entites.find((x) => x.entite === code);
              return <option key={code} value={code}>{label}{s ? ` (${formatQuantite(s.stock)} ${article?.unite ?? ""} en stock)` : ""}</option>;
            })}
          </Select>
        </Field>
        <div className="sm:col-span-2">
          <div className="mb-1.5 text-[13px] font-semibold">Type</div>
          <div className="flex flex-wrap gap-1.5" role="group" aria-label="Type de mouvement">
            {types.map(([k, v]) => <Button key={k} type="button" size="sm" variant={type === k ? "default" : "outline"} onClick={() => setType(k)}>{v}</Button>)}
          </div>
        </div>
        <Field label={enMetres ? "Longueur en mètres" : `${libelleQuantite}${article?.unite ? ` (${article.unite})` : ""}`} required>
          <Input inputMode="decimal" value={quantite} onChange={(e) => setQuantite(filtrerDecimal(e.target.value, type === "correction"))} />
        </Field>
        <Field label="Date"><Input type="date" value={date} onChange={(e) => setDate(e.target.value)} /></Field>
        {peutMetres && <label className="flex items-center gap-2 text-[14px] sm:col-span-2"><input type="checkbox" checked={enMetres} onChange={(e) => setEnMetres(e.target.checked)} />Saisir en mètres (converti en tonnes à {String(article!.kgParMetre).replace(".", ",")} kg le mètre)</label>}
        {modifieCout && (type === "entree" || type === "production") && (
          <Field label="Coût de revient unitaire (facultatif)" className="sm:col-span-2">
            <Input inputMode="decimal" value={cout} onChange={(e) => setCout(filtrerDecimal(e.target.value))} />
            <p className="mt-1 text-[12px] text-attenue">Sans coût, l&apos;entrée se fait au coût moyen en cours. Avec un coût, le coût moyen pondéré est recalculé.</p>
          </Field>
        )}
        <Field label={motifObligatoire ? "Motif" : "Motif (facultatif)"} required={motifObligatoire} className="sm:col-span-2"><Input value={motif} onChange={(e) => setMotif(e.target.value)} /></Field>
      </div>
    </Modal>
  );
}
