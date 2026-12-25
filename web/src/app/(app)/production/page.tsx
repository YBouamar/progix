"use client";

import Link from "next/link";
import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, optionsDepuis, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { Plus, Search } from "lucide-react";
import { api } from "@/lib/api";
import { peut, peutEcrire, useAuth } from "@/lib/auth";
import { formatQuantite } from "@/lib/negoce";
import { cn, filtrerDecimal, formatDate, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { Alerte, TABLE_BOITE, TD, TH, THEAD, Vide, messageErreur, useArticles } from "@/components/negoce/commun";
import { Annulation } from "@/components/negoce/annulation";
import { LienPdf } from "@/components/lien-pdf";
import { EditeurFabrication, type Article, type Zone } from "../projets/[id]/zones";
import { niveauDalle, NomDalle } from "@/components/dalle";

type Ligne = { id: string; nom: string; actif: boolean; declarations: number };
type Declaration = {
  id: string; numero: string; date: string; ligne: string; designation: string; code: string; unite: string; quantiteBonne: number; quantiteRebut: number;
  taux: number | null; numeroLot: string; notes: string | null; par: string; annule: boolean; motifAnnulation: string | null;
  statutLot: string; statutLotLabel: string; essais: number;
};
type TypeEssai = {
  id: string; nom: string; unite: string | null; ageJours: number | null; minimum: number | null; maximum: number | null; actif: boolean;
  categorieIds: string[]; categories: string[]; utilise: boolean;
};
type Essai = {
  id: string; typeEssaiId: string; type: string; unite: string | null; minimum: number | null; maximum: number | null; date: string; ageJours: number;
  valeur: number | null; conforme: boolean; notes: string | null; par: string; annule: boolean; motifAnnulation: string | null;
};
type FicheLot = { declaration: Declaration; categorieId: string | null; essais: Essai[]; rattachements: { projetId: string; zone: string; quantite: number }[] };
type Categorie = { id: string; libelle: string };
type Taux = { articleId: string; code: string; designation: string; unite: string; annee: number; mois: number; bonne: number; rebut: number; taux: number | null };
type Rebut = { annee: number; lignes: Taux[]; tauxAnnuel: number | null };

const MOIS = ["janv.", "févr.", "mars", "avr.", "mai", "juin", "juil.", "août", "sept.", "oct.", "nov.", "déc."];
const pourcent = (t: number | null) => (t === null ? "-" : `${t.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} %`);
const aujourdhui = () => new Date().toLocaleDateString("fr-CA");
const TON_LOT: Record<string, "vert" | "rouge" | "neutre"> = { conforme: "vert", non_conforme: "rouge", sans_essai: "neutre" };
const nombre = (n: number) => n.toLocaleString("fr-FR", { maximumFractionDigits: 3 });
/** Bornes de conformité lisibles : « ≥ 25 MPa », « ≤ 10 % », « entre -5 et 5 mm ». */
function bornes(min: number | null, max: number | null, unite: string | null) {
  const u = unite ? ` ${unite}` : "";
  if (min !== null && max !== null) return `entre ${nombre(min)} et ${nombre(max)}${u}`;
  if (min !== null) return `≥ ${nombre(min)}${u}`;
  if (max !== null) return `≤ ${nombre(max)}${u}`;
  return "appréciation du laboratoire";
}

/** Production de l'usine BECOMAR : déclarations par jour, ligne et article, taux de rebut, lignes de production. */

export default function ProductionPage() {
  return <Suspense fallback={null}><Production /></Suspense>;
}

function Production() {
  const { user } = useAuth();
  const lignesEcrit = peutEcrire(user, "production_lignes");
  const typesEcrit = peutEcrire(user, "production_types_essais");
  const [onglet, setOnglet] = useState<"declarations" | "zones" | "rebut" | "lignes" | "types">("declarations");
  const onglets = [["declarations", "Déclarations et lots"], ...(peut(user, "production_declarations") ? [["zones", "Zones à fabriquer"]] : []), ["rebut", "Taux de rebut"], ...(lignesEcrit ? [["lignes", "Lignes de production"]] : []),
    ...(typesEcrit ? [["types", "Types d'essais"]] : [])] as [typeof onglet, string][];
  return (
    <div>
      <div className="mb-5 flex gap-6 border-b border-bordure">
        {onglets.map(([id, label]) => (
          <button key={id} role="tab" aria-selected={onglet === id} onClick={() => setOnglet(id)}
            className={cn("-mb-px cursor-pointer border-b-2 pb-2.5 text-[14px] font-semibold", onglet === id ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {label}
          </button>
        ))}
      </div>
      {onglet === "declarations" ? <Declarations /> : onglet === "zones" ? <ZonesAFabriquer /> : onglet === "rebut" ? <TauxRebut /> : onglet === "lignes" ? <Lignes /> : <TypesEssais />}
    </div>
  );
}

function Declarations() {
  const { user } = useAuth();
  const ecrit = peutEcrire(user, "production_declarations");
  const annule = peut(user, "production_annulation");
  const [liste, setListe] = useState<Declaration[] | null>(null);
  const [recherche, setRecherche] = useState("");
  const [erreur, setErreur] = useState("");
  const [nouvelle, setNouvelle] = useState(false);
  const [annulation, setAnnulation] = useState<Declaration | null>(null);
  const [lot, setLot] = useState<string | null>(null);
  // Filtres par colonne (décidé le 2026-12-17), sur la liste chargée, en plus de la recherche.
  const colonnes = useMemo<ColonneFiltre<Declaration>[]>(() => [
    { cle: "declDate", libelle: "Date", type: "date", valeur: (d) => d.date },
    { cle: "declNumero", libelle: "Déclaration", type: "texte", valeur: (d) => d.numero },
    { cle: "declArticle", libelle: "Article", type: "texte", valeur: (d) => `${d.designation} ${d.code}` },
    { cle: "declLot", libelle: "Lot", type: "texte", valeur: (d) => d.numeroLot },
    { cle: "declLigne", libelle: "Ligne", type: "choix", options: optionsDepuis(liste, (d) => d.ligne), valeur: (d) => d.ligne },
    { cle: "declBonne", libelle: "Quantité bonne", type: "nombre", valeur: (d) => d.quantiteBonne },
    { cle: "declRebut", libelle: "Rebut", type: "nombre", valeur: (d) => d.quantiteRebut },
    { cle: "declTaux", libelle: "Taux de rebut (%)", type: "nombre", valeur: (d) => d.taux },
    { cle: "declEssais", libelle: "Essais", type: "choix", options: optionsDepuis(liste, (d) => d.statutLot, (d) => d.statutLotLabel), valeur: (d) => d.statutLot },
    { cle: "declPar", libelle: "Déclarée par", type: "texte", valeur: (d) => d.par },
    { cle: "declAnnulee", libelle: "Annulée", type: "booleen", valeur: (d) => d.annule },
  ], [liste]);
  const barre = useFiltres(colonnes);
  const lignesVues = useMemo(() => filtrerLignes(liste, barre), [liste, barre]);

  const charger = useCallback(() => {
    const p = new URLSearchParams();
    if (recherche.trim()) p.set("recherche", recherche.trim());
    api<Declaration[]>(`/negoce/production/declarations?${p}`).then((r) => { setListe(r); setErreur(""); }).catch((e) => setErreur(messageErreur(e, "Chargement impossible.")));
  }, [recherche]);
  useEffect(() => { const t = setTimeout(charger, 250); return () => clearTimeout(t); }, [charger]);

  return (
    <div>
      <BarreFiltres filtres={barre} className="mb-5">
        <div className="relative w-full max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
          <Input className="pl-9" placeholder="Numéro, lot ou article" aria-label="Recherche par numéro, lot ou article" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
        </div>
        {ecrit && <Button className="ml-auto" onClick={() => setNouvelle(true)}><Plus size={16} />Déclarer une production</Button>}
      </BarreFiltres>
      <Alerte message={erreur} />
      {liste && liste.length > 0 && lignesVues.length === 0 && <Vide texte="Aucune déclaration ne correspond aux filtres." />}
      {liste && liste.length === 0 ? <Vide texte="Aucune production déclarée. Chaque déclaration fait entrer la quantité bonne dans le stock de BECOMAR." /> : (
        <div className={TABLE_BOITE}>
          <table className="w-full text-left">
            <thead className={THEAD}><tr><th className={TH}>Déclaration</th><th className={TH}>Article et lot</th><th className={TH}>Ligne</th><th className={`${TH} text-right`}>Bonne</th><th className={`${TH} text-right`}>Rebut</th><th className={TH}>Essais</th><th className={TH}></th></tr></thead>
            <tbody>
              {lignesVues.map((d) => (
                <tr key={d.id} onClick={() => setLot(d.id)} className={cn("cursor-pointer border-b border-bordure last:border-0 hover:bg-fond", d.annule && "opacity-60")}>
                  <td className={TD}><div className="font-display font-bold text-marine">{d.numero}</div><div className="text-[12px] text-attenue">{formatDate(d.date)} · {d.par}</div></td>
                  <td className={TD}><div className="font-semibold">{d.designation}</div><div className="font-display text-[12px] text-secondaire">Lot {d.numeroLot}</div></td>
                  <td className={`${TD} text-secondaire`}>{d.ligne}</td>
                  <td className={`${TD} text-right font-display`}>{formatQuantite(d.quantiteBonne)} {d.unite}</td>
                  <td className={`${TD} text-right font-display`}>{formatQuantite(d.quantiteRebut)}<div className="text-[12px] text-attenue">{pourcent(d.taux)}</div></td>
                  <td className={TD}>{!d.annule && <Badge ton={TON_LOT[d.statutLot]}>{d.statutLotLabel}</Badge>}{d.essais > 0 && <div className="mt-0.5 text-[12px] text-attenue">{d.essais} essai{d.essais > 1 ? "s" : ""}</div>}</td>
                  <td className={`${TD} text-right`} onClick={(e) => e.stopPropagation()}>
                    {d.annule ? <span title={d.motifAnnulation ?? undefined}><Badge>Annulée</Badge></span>
                      : annule && <Button variant="ghost" size="sm" className="text-rouge-texte" onClick={() => setAnnulation(d)}>Annuler</Button>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {lot && <FicheLotProduction id={lot} onFermer={() => setLot(null)} onChange={charger} />}
      {nouvelle && <NouvelleDeclaration onFermer={() => setNouvelle(false)} onFait={() => { setNouvelle(false); charger(); }} />}
      {annulation && <Annulation chemin={`/negoce/production/declarations/${annulation.id}/annuler`} titre={`Annuler la déclaration ${annulation.numero}`}
        onFermer={() => setAnnulation(null)} onFait={() => { setAnnulation(null); charger(); }} />}
    </div>
  );
}

function NouvelleDeclaration({ onFermer, onFait }: { onFermer: () => void; onFait: () => void }) {
  const articles = useArticles().filter((a) => a.origine === "produit");
  const [lignes, setLignes] = useState<Ligne[]>([]);
  const [f, setF] = useState({ date: aujourdhui(), ligneId: "", articleId: "", bonne: "", rebut: "", notes: "" });
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  useEffect(() => { api<Ligne[]>("/negoce/production/lignes").then((r) => setLignes(r.filter((l) => l.actif))).catch(() => setLignes([])); }, []);
  const maj = (p: Partial<typeof f>) => setF((x) => ({ ...x, ...p }));
  const unite = articles.find((a) => a.id === f.articleId)?.uniteSymbole ?? "";
  const pret = f.ligneId && f.articleId && lireNombre(f.bonne || "0") + lireNombre(f.rebut || "0") > 0;
  const valider = async () => {
    setErreur(""); setEnvoi(true);
    try {
      await api("/negoce/production/declarations", { method: "POST", body: JSON.stringify({
        date: f.date, ligneId: f.ligneId, articleId: f.articleId, quantiteBonne: lireNombre(f.bonne || "0"), quantiteRebut: lireNombre(f.rebut || "0"), notes: f.notes,
      }) });
      onFait();
    } catch (e) { setErreur(messageErreur(e)); } finally { setEnvoi(false); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onFermer()} title="Déclarer une production"
      description="Une déclaration par jour, par ligne et par article. Le numéro de lot est attribué automatiquement. La quantité bonne entre dans le stock de BECOMAR au coût moyen de l'article ; le rebut reste hors stock."
      footer={<><Button variant="outline" onClick={onFermer}>Annuler</Button><Button disabled={!pret || envoi} onClick={valider}>Enregistrer la déclaration</Button></>}>
      <Alerte message={erreur} />
      {lignes.length === 0 && <p className="mb-4 rounded-lg bg-orange-fond px-4 py-3 text-orange-texte">Aucune ligne de production active : créez-en une dans l&apos;onglet « Lignes de production ».</p>}
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Date de production" required><Input type="date" max={aujourdhui()} value={f.date} onChange={(e) => maj({ date: e.target.value })} /></Field>
        <Field label="Ligne de production" required>
          <Select value={f.ligneId} onChange={(e) => maj({ ligneId: e.target.value })}>
            <option value="">Choisir</option>{lignes.map((l) => <option key={l.id} value={l.id}>{l.nom}</option>)}
          </Select>
        </Field>
        <Field label="Article produit" required className="sm:col-span-2">
          <Select value={f.articleId} onChange={(e) => maj({ articleId: e.target.value })}>
            <option value="">Choisir</option>{articles.map((a) => <option key={a.id} value={a.id}>{a.designation} ({a.code})</option>)}
          </Select>
        </Field>
        <Field label={`Quantité bonne${unite ? ` (${unite})` : ""}`}><Input inputMode="decimal" value={f.bonne} onChange={(e) => maj({ bonne: filtrerDecimal(e.target.value) })} /></Field>
        <Field label={`Quantité rebutée${unite ? ` (${unite})` : ""}`}><Input inputMode="decimal" value={f.rebut} onChange={(e) => maj({ rebut: filtrerDecimal(e.target.value) })} /></Field>
        <Field label="Notes" className="sm:col-span-2"><Input value={f.notes} onChange={(e) => maj({ notes: e.target.value })} /></Field>
      </div>
    </Modal>
  );
}

function TauxRebut() {
  const [annee, setAnnee] = useState(new Date().getFullYear());
  const [r, setR] = useState<Rebut | null>(null);
  const [erreur, setErreur] = useState("");
  useEffect(() => { api<Rebut>(`/negoce/production/rebut?annee=${annee}`).then((x) => { setR(x); setErreur(""); }).catch((e) => setErreur(messageErreur(e, "Chargement impossible."))); }, [annee]);
  return (
    <div>
      <div className="mb-5 flex flex-wrap items-center gap-3">
        <Select className="w-auto" aria-label="Année" value={annee} onChange={(e) => setAnnee(Number(e.target.value))}>
          {[0, 1, 2].map((i) => new Date().getFullYear() - i).map((a) => <option key={a} value={a}>{a}</option>)}
        </Select>
        {r && <span className="text-secondaire">Taux de rebut de l&apos;année : <strong className="font-display text-texte">{pourcent(r.tauxAnnuel)}</strong></span>}
      </div>
      <Alerte message={erreur} />
      {r && r.lignes.length === 0 ? <Vide texte="Aucune production déclarée cette année." /> : (
        <div className={TABLE_BOITE}>
          <table className="w-full text-left">
            <thead className={THEAD}><tr><th className={TH}>Article</th><th className={TH}>Mois</th><th className={`${TH} text-right`}>Bonne</th><th className={`${TH} text-right`}>Rebut</th><th className={`${TH} text-right`}>Taux de rebut</th></tr></thead>
            <tbody>
              {(r?.lignes ?? []).map((t) => (
                <tr key={`${t.articleId}-${t.mois}`} className="border-b border-bordure last:border-0">
                  <td className={TD}><span className="font-semibold">{t.designation}</span> <span className="font-display text-[12px] text-attenue">{t.code}</span></td>
                  <td className={`${TD} text-secondaire`}>{MOIS[t.mois - 1]} {t.annee}</td>
                  <td className={`${TD} text-right font-display`}>{formatQuantite(t.bonne)} {t.unite}</td>
                  <td className={`${TD} text-right font-display`}>{formatQuantite(t.rebut)}</td>
                  <td className={`${TD} text-right font-display font-bold`}>{pourcent(t.taux)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

function Lignes() {
  const [liste, setListe] = useState<Ligne[] | null>(null);
  const [nom, setNom] = useState("");
  const [erreur, setErreur] = useState("");
  const charger = useCallback(() => { api<Ligne[]>("/negoce/production/lignes").then(setListe).catch((e) => setErreur(messageErreur(e, "Chargement impossible."))); }, []);
  useEffect(() => { charger(); }, [charger]);
  const agir = async (appel: () => Promise<unknown>) => { setErreur(""); try { await appel(); charger(); } catch (e) { setErreur(messageErreur(e)); } };
  return (
    <div className="max-w-2xl">
      <Alerte message={erreur} />
      <div className="mb-4 flex gap-2">
        <Input aria-label="Nom de la nouvelle ligne" placeholder="Nom de la ligne ou de l'atelier" value={nom} onChange={(e) => setNom(e.target.value)} />
        <Button variant="outline" disabled={!nom.trim()} onClick={() => agir(async () => { await api("/negoce/production/lignes", { method: "POST", body: JSON.stringify({ nom }) }); setNom(""); })}>Ajouter</Button>
      </div>
      {liste && liste.length === 0 ? <Vide texte="Aucune ligne de production." /> : (
        <ul className="divide-y divide-bordure rounded-xl border border-bordure bg-white">
          {(liste ?? []).map((l) => (
            <li key={l.id} className="flex items-center justify-between gap-3 px-5 py-3">
              <span><span className={cn("font-semibold", !l.actif && "text-attenue")}>{l.nom}</span>{!l.actif && <Badge className="ml-2">Désactivée</Badge>}<span className="ml-2 text-[13px] text-attenue">{l.declarations} déclaration{l.declarations > 1 ? "s" : ""}</span></span>
              <span className="flex gap-1">
                <Button variant="ghost" size="sm" onClick={() => agir(() => api(`/negoce/production/lignes/${l.id}`, { method: "PUT", body: JSON.stringify({ nom: l.nom, actif: !l.actif }) }))}>{l.actif ? "Désactiver" : "Réactiver"}</Button>
                {l.declarations === 0 && <Button variant="ghost" size="sm" className="text-rouge-texte" onClick={() => agir(() => api(`/negoce/production/lignes/${l.id}`, { method: "DELETE" }))}>Supprimer</Button>}
              </span>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

/** Fiche d'un lot : sa déclaration et les essais du laboratoire, saisis et annulés par qui en a le droit. */
function FicheLotProduction({ id, onFermer, onChange }: { id: string; onFermer: () => void; onChange: () => void }) {
  const { user } = useAuth();
  const saisit = peutEcrire(user, "production_essais");
  const annuleEssai = peut(user, "production_essais", 3);
  const [f, setF] = useState<FicheLot | null>(null);
  const [types, setTypes] = useState<TypeEssai[]>([]);
  const [erreur, setErreur] = useState("");
  const [annulation, setAnnulation] = useState<Essai | null>(null);
  const charger = useCallback(() => {
    api<FicheLot>(`/negoce/production/declarations/${id}`).then((r) => { setF(r); setErreur(""); }).catch((e) => setErreur(messageErreur(e, "Chargement impossible.")));
  }, [id]);
  useEffect(() => { charger(); }, [charger]);
  useEffect(() => { if (saisit) api<TypeEssai[]>("/negoce/production/types-essais").then(setTypes).catch(() => setTypes([])); }, [saisit]);
  const apres = () => { charger(); onChange(); };
  if (!f) return <Sheet open onOpenChange={(o) => !o && onFermer()} title="Lot" description=""><Alerte message={erreur} /></Sheet>;
  const d = f.declaration;
  const applicables = types.filter((t) => t.actif && (t.categorieIds.length === 0 || (f.categorieId !== null && t.categorieIds.includes(f.categorieId))));
  return (
    <Sheet open onOpenChange={(o) => !o && onFermer()} large title={`Lot ${d.numeroLot}`} description={`${d.designation} · ${formatDate(d.date)} · ${d.ligne} · ${d.numero}`}
      footer={<><LienPdf chemin={`/negoce/production/declarations/${d.id}/pdf`} className="mr-auto">Ordre de fabrication</LienPdf><Button variant="outline" onClick={onFermer}>Fermer</Button></>}>
      <Alerte message={erreur} />
      <div className="mb-5 flex flex-wrap items-center gap-3">
        {d.annule ? <Badge>Déclaration annulée</Badge> : <Badge ton={TON_LOT[d.statutLot]}>{d.statutLotLabel}</Badge>}
        <span className="text-[14px] text-secondaire">{formatQuantite(d.quantiteBonne)} {d.unite} bons · {formatQuantite(d.quantiteRebut)} rebutés ({pourcent(d.taux)})</span>
        {d.notes && <span className="text-[13px] text-attenue">{d.notes}</span>}
      </div>
      {f.rattachements.length > 0 && (
        <p className="mb-5 text-[13px] text-secondaire">
          Rattaché aux zones : {f.rattachements.map((r, i) => (
            <span key={i}>{i > 0 && ", "}<Link href={`/projets/${r.projetId}`} className="font-semibold text-marine hover:underline">{r.zone}</Link> ({formatQuantite(r.quantite)} {d.unite})</span>
          ))}. Un essai non conforme ne peut plus y être saisi.
        </p>
      )}
      <section className="mb-6">
        <h3 className="mb-2 font-display text-[15px] font-bold">Essais du laboratoire</h3>
        {f.essais.length === 0 ? <p className="text-secondaire">Aucun essai sur ce lot.</p> : (
          <ul className="divide-y divide-bordure rounded-lg border border-bordure">
            {f.essais.map((e) => (
              <li key={e.id} className={cn("flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-[14px]", e.annule && "opacity-60")}>
                <div>
                  <div className="font-semibold">{e.type}</div>
                  <div className="text-[13px] text-secondaire">
                    {formatDate(e.date)}, à {e.ageJours} jour{e.ageJours > 1 ? "s" : ""} · attendu {bornes(e.minimum, e.maximum, e.unite)} · {e.par}{e.notes ? ` · ${e.notes}` : ""}
                  </div>
                  {e.annule && e.motifAnnulation && <div className="text-[13px] text-rouge-texte">Annulé : {e.motifAnnulation}</div>}
                </div>
                <span className="flex items-center gap-3">
                  {e.valeur !== null && <span className="font-display font-bold">{nombre(e.valeur)}{e.unite ? ` ${e.unite}` : ""}</span>}
                  {e.annule ? <Badge>Annulé</Badge> : <Badge ton={e.conforme ? "vert" : "rouge"}>{e.conforme ? "Conforme" : "Non conforme"}</Badge>}
                  {!e.annule && annuleEssai && <Button variant="ghost" size="sm" className="text-rouge-texte" onClick={() => setAnnulation(e)}>Annuler</Button>}
                </span>
              </li>
            ))}
          </ul>
        )}
      </section>
      {saisit && !d.annule && <NouvelEssai lot={d} types={applicables} onFait={apres} />}
      {annulation && <Annulation chemin={`/negoce/production/essais/${annulation.id}/annuler`} titre={`Annuler l'essai « ${annulation.type} »`}
        onFermer={() => setAnnulation(null)} onFait={() => { setAnnulation(null); apres(); }} />}
    </Sheet>
  );
}

function NouvelEssai({ lot, types, onFait }: { lot: Declaration; types: TypeEssai[]; onFait: () => void }) {
  const [typeId, setTypeId] = useState("");
  const [date, setDate] = useState(aujourdhui());
  const [valeur, setValeur] = useState("");
  const [conforme, setConforme] = useState<"" | "oui" | "non">("");
  const [notes, setNotes] = useState("");
  const [erreur, setErreur] = useState("");
  const type = types.find((t) => t.id === typeId);
  const avecBornes = !!type && (type.minimum !== null || type.maximum !== null);
  // Date proposée : celle de l'âge habituel du type, sans dépasser aujourd'hui.
  const choisir = (id: string) => {
    setTypeId(id); setValeur(""); setConforme("");
    const t = types.find((x) => x.id === id);
    if (t?.ageJours != null) {
      const j = new Date(lot.date + "T00:00:00"); j.setDate(j.getDate() + t.ageJours);
      const proposee = j.toLocaleDateString("fr-CA");
      setDate(proposee > aujourdhui() ? aujourdhui() : proposee);
    }
  };
  const pret = !!type && (avecBornes ? valeur.trim() !== "" : conforme !== "");
  const enregistrer = async () => {
    setErreur("");
    try {
      await api(`/negoce/production/declarations/${lot.id}/essais`, { method: "POST", body: JSON.stringify({
        typeEssaiId: typeId, date, valeur: valeur.trim() ? lireNombre(valeur) : null, conforme: avecBornes ? null : conforme === "oui", notes,
      }) });
      setTypeId(""); setValeur(""); setConforme(""); setNotes(""); onFait();
    } catch (e) { setErreur(messageErreur(e)); }
  };
  return (
    <section className="rounded-lg border border-bordure p-4">
      <h3 className="mb-3 font-display text-[15px] font-bold">Saisir un essai</h3>
      <Alerte message={erreur} />
      {types.length === 0 ? <p className="text-secondaire">Aucun type d&apos;essai actif ne s&apos;applique à cet article : réglez-les dans l&apos;onglet « Types d&apos;essais ».</p> : (
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Type d'essai" required className="sm:col-span-2">
            <Select value={typeId} onChange={(e) => choisir(e.target.value)}>
              <option value="">Choisir</option>{types.map((t) => <option key={t.id} value={t.id}>{t.nom}</option>)}
            </Select>
          </Field>
          {type && <p className="-mt-2 text-[13px] text-secondaire sm:col-span-2">Attendu : {bornes(type.minimum, type.maximum, type.unite)}{type.ageJours != null ? `, à ${type.ageJours} jour${type.ageJours > 1 ? "s" : ""}` : ""}.</p>}
          <Field label="Date de l'essai" required><Input type="date" min={lot.date} max={aujourdhui()} value={date} onChange={(e) => setDate(e.target.value)} /></Field>
          <Field label={`Valeur mesurée${type?.unite ? ` (${type.unite})` : ""}`} required={avecBornes}>
            <Input inputMode="decimal" value={valeur} onChange={(e) => setValeur(filtrerDecimal(e.target.value, true))} />
          </Field>
          {type && !avecBornes && (
            <Field label="Résultat" required>
              <Select value={conforme} onChange={(e) => setConforme(e.target.value as "" | "oui" | "non")}>
                <option value="">Choisir</option><option value="oui">Conforme</option><option value="non">Non conforme</option>
              </Select>
            </Field>
          )}
          <Field label="Notes" className={type && !avecBornes ? "" : "sm:col-span-2"}><Input value={notes} onChange={(e) => setNotes(e.target.value)} /></Field>
          <div className="sm:col-span-2"><Button disabled={!pret} onClick={enregistrer}>Enregistrer l&apos;essai</Button>{avecBornes && <span className="ml-3 text-[13px] text-attenue">La conformité se calcule avec les bornes du type.</span>}</div>
        </div>
      )}
    </section>
  );
}

/** Configuration des types d'essais : nom, unité, âge habituel, bornes de conformité et catégories d'articles concernées. */
function TypesEssais() {
  const [liste, setListe] = useState<TypeEssai[] | null>(null);
  const [categories, setCategories] = useState<Categorie[]>([]);
  const [erreur, setErreur] = useState("");
  const [edition, setEdition] = useState<TypeEssai | "nouveau" | null>(null);
  const charger = useCallback(() => { api<TypeEssai[]>("/negoce/production/types-essais").then(setListe).catch((e) => setErreur(messageErreur(e, "Chargement impossible."))); }, []);
  useEffect(() => { charger(); api<Categorie[]>("/negoce/categories").then(setCategories).catch(() => setCategories([])); }, [charger]);
  const supprimer = async (t: TypeEssai) => { setErreur(""); try { await api(`/negoce/production/types-essais/${t.id}`, { method: "DELETE" }); charger(); } catch (e) { setErreur(messageErreur(e)); } };
  return (
    <div>
      <div className="mb-5 flex flex-wrap items-center gap-3">
        <p className="max-w-2xl text-[14px] text-secondaire">Les essais proposés sur chaque lot. Modifier un type ne change pas les essais déjà saisis : chacun garde les bornes de son jour.</p>
        <Button className="ml-auto" onClick={() => setEdition("nouveau")}><Plus size={16} />Nouveau type d&apos;essai</Button>
      </div>
      <Alerte message={erreur} />
      {liste && liste.length === 0 ? <Vide texte="Aucun type d'essai." /> : (
        <div className={TABLE_BOITE}>
          <table className="w-full text-left">
            <thead className={THEAD}><tr><th className={TH}>Essai</th><th className={TH}>Conformité</th><th className={TH}>Âge</th><th className={TH}>Articles</th><th className={TH}></th></tr></thead>
            <tbody>
              {(liste ?? []).map((t) => (
                <tr key={t.id} className={cn("border-b border-bordure last:border-0", !t.actif && "opacity-60")}>
                  <td className={TD}><span className="font-semibold">{t.nom}</span>{!t.actif && <Badge className="ml-2">Désactivé</Badge>}</td>
                  <td className={`${TD} text-secondaire`}>{bornes(t.minimum, t.maximum, t.unite)}</td>
                  <td className={`${TD} text-secondaire`}>{t.ageJours != null ? `${t.ageJours} j` : "-"}</td>
                  <td className={`${TD} text-secondaire`}>{t.categories.length ? t.categories.join(", ") : "Tous les articles"}</td>
                  <td className={`${TD} whitespace-nowrap text-right`}>
                    <Button variant="ghost" size="sm" onClick={() => setEdition(t)}>Modifier</Button>
                    {!t.utilise && <Button variant="ghost" size="sm" className="text-rouge-texte" onClick={() => supprimer(t)}>Supprimer</Button>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {edition && <EditionType type={edition === "nouveau" ? null : edition} categories={categories} onFermer={() => setEdition(null)} onFait={() => { setEdition(null); charger(); }} />}
    </div>
  );
}

function EditionType({ type, categories, onFermer, onFait }: { type: TypeEssai | null; categories: Categorie[]; onFermer: () => void; onFait: () => void }) {
  const txt = (n: number | null) => (n === null ? "" : String(n).replace(".", ","));
  const [f, setF] = useState({
    nom: type?.nom ?? "", unite: type?.unite ?? "", age: txt(type?.ageJours ?? null), min: txt(type?.minimum ?? null), max: txt(type?.maximum ?? null),
    categorieIds: type?.categorieIds ?? [], actif: type?.actif ?? true,
  });
  const [erreur, setErreur] = useState("");
  const maj = (p: Partial<typeof f>) => setF((x) => ({ ...x, ...p }));
  const n = (s: string) => (s.trim() === "" ? null : lireNombre(s));
  const enregistrer = async () => {
    setErreur("");
    try {
      const corps = JSON.stringify({ nom: f.nom, unite: f.unite, ageJours: f.age.trim() === "" ? null : Math.round(lireNombre(f.age)), minimum: n(f.min), maximum: n(f.max), categorieIds: f.categorieIds, actif: f.actif });
      await api(type ? `/negoce/production/types-essais/${type.id}` : "/negoce/production/types-essais", { method: type ? "PUT" : "POST", body: corps });
      onFait();
    } catch (e) { setErreur(messageErreur(e)); }
  };
  return (
    <Modal open onOpenChange={(o) => !o && onFermer()} title={type ? "Modifier le type d'essai" : "Nouveau type d'essai"}
      description="Sans borne, le laboratoire indique lui-même si le résultat est conforme. Sans catégorie, l'essai vaut pour tous les articles produits."
      footer={<><Button variant="outline" onClick={onFermer}>Annuler</Button><Button disabled={!f.nom.trim()} onClick={enregistrer}>Enregistrer</Button></>}>
      <Alerte message={erreur} />
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Nom de l'essai" required className="sm:col-span-2"><Input value={f.nom} onChange={(e) => maj({ nom: e.target.value })} /></Field>
        <Field label="Unité"><Input placeholder="MPa, kN, mm, %" value={f.unite} onChange={(e) => maj({ unite: e.target.value })} /></Field>
        <Field label="Âge habituel (jours)"><Input inputMode="numeric" value={f.age} onChange={(e) => maj({ age: filtrerDecimal(e.target.value) })} /></Field>
        <Field label="Minimum conforme"><Input inputMode="decimal" value={f.min} onChange={(e) => maj({ min: filtrerDecimal(e.target.value, true) })} /></Field>
        <Field label="Maximum conforme"><Input inputMode="decimal" value={f.max} onChange={(e) => maj({ max: filtrerDecimal(e.target.value, true) })} /></Field>
        <fieldset className="sm:col-span-2">
          <legend className="mb-2 text-[13px] font-semibold">Catégories d&apos;articles concernées</legend>
          <div className="flex flex-wrap gap-x-5 gap-y-2">
            {categories.map((c) => (
              <label key={c.id} className="flex items-center gap-2 text-[14px]">
                <input type="checkbox" className="h-4 w-4 accent-marine" checked={f.categorieIds.includes(c.id)}
                  onChange={(e) => maj({ categorieIds: e.target.checked ? [...f.categorieIds, c.id] : f.categorieIds.filter((x) => x !== c.id) })} />
                {c.libelle}
              </label>
            ))}
          </div>
        </fieldset>
        {type && <label className="flex items-center gap-2 text-[14px] sm:col-span-2"><input type="checkbox" className="h-4 w-4 accent-marine" checked={f.actif} onChange={(e) => maj({ actif: e.target.checked })} />Type actif (proposé pour un nouvel essai)</label>}
      </div>
    </Modal>
  );
}

type ZoneAFabriquer = {
  projetId: string; projet: string; bloque: boolean; activite: string; dalleId: string; reference: string; emplacement: string; lieu: string; detail: string | null; surface: number;
  etat: "a_prevoir" | "en_cours" | "fabriquee"; besoins: { designation: string; unite: string; quantite: number; rattache: number }[];
};
const ETAT_ZONE: Record<ZoneAFabriquer["etat"], [string, "neutre" | "orange" | "vert"]> = {
  a_prevoir: ["Quantités à prévoir", "neutre"], en_cours: ["Lots à rattacher", "orange"], fabriquee: ["Fabriquée", "vert"],
};

/**
 * Zones des projets hors post-tension dont la fabrication est l'étape courante (ou faite, en attente de livraison) : la production y prévoit
 * les quantités et rattache les lots conformes, sans passer par la fiche du projet.
 */
function ZonesAFabriquer() {
  const [zones, setZones] = useState<ZoneAFabriquer[] | null>(null);
  const [erreur, setErreur] = useState("");
  const [ouverte, setOuverte] = useState<ZoneAFabriquer | null>(null);
  const colonnes = useMemo<ColonneFiltre<ZoneAFabriquer>[]>(() => [
    { cle: "fabZone", libelle: "Zone", type: "texte", valeur: (z) => `${z.reference} ${z.emplacement ?? ""}` },
    { cle: "fabSurface", libelle: "Surface (m²)", type: "nombre", valeur: (z) => z.surface },
    { cle: "fabProjet", libelle: "Projet", type: "texte", valeur: (z) => z.projet },
    { cle: "fabActivite", libelle: "Activité", type: "choix", options: optionsDepuis(zones, (z) => z.activite), valeur: (z) => z.activite },
    { cle: "fabArticle", libelle: "Article prévu", type: "texte", valeur: (z) => z.besoins.map((b) => b.designation) },
    { cle: "fabEtat", libelle: "État", type: "choix", options: Object.entries(ETAT_ZONE).map(([valeur, [libelle]]) => ({ valeur, libelle })), valeur: (z) => z.etat },
    { cle: "fabBloque", libelle: "Projet bloqué", type: "booleen", valeur: (z) => z.bloque },
  ], [zones]);
  const barre = useFiltres(colonnes);
  const zonesVues = useMemo(() => filtrerLignes(zones, barre), [zones, barre]);
  const charger = useCallback(() => {
    api<ZoneAFabriquer[]>("/fabrication/zones").then((r) => { setZones(r); setErreur(""); }).catch((e) => setErreur(messageErreur(e, "Chargement impossible.")));
  }, []);
  useEffect(() => { charger(); }, [charger]);
  if (!zones) return <Alerte message={erreur} />;
  return (
    <div>
      <Alerte message={erreur} />
      {zones.length > 0 && <BarreFiltres filtres={barre} />}
      {zones.length > 0 && zonesVues.length === 0 && <Vide texte="Aucune zone ne correspond aux filtres." />}
      {zones.length === 0 ? <Vide texte="Aucune zone à fabriquer : une zone apparaît ici quand ses étapes précédentes (étude, plans) sont faites." /> : (
        <div className={TABLE_BOITE}>
          <table className="w-full text-left text-[13px]">
            <thead className={THEAD}><tr><th className={TH}>Zone</th><th className={TH}>Projet</th><th className={TH}>Quantités</th><th className={TH}>État</th></tr></thead>
            <tbody>
              {zonesVues.map((z) => (
                <tr key={z.dalleId} className="cursor-pointer border-t border-bordure hover:bg-fond" onClick={() => setOuverte(z)}>
                  <td className={TD}><NomDalle reference={z.reference} emplacement={z.lieu} suite={[z.detail, `${formatQuantite(z.surface)} m²`].filter(Boolean).join(" · ")} /></td>
                  <td className={TD}><div>{z.projet}</div><div className="text-[12px] text-secondaire">{z.activite}{z.bloque ? " · projet bloqué" : ""}</div></td>
                  <td className={TD}>{z.besoins.length === 0 ? <span className="text-attenue">Non prévues</span> : z.besoins.map((b) => (
                    <div key={b.designation}>{b.designation} : {formatQuantite(b.rattache)} / {formatQuantite(b.quantite)} {b.unite}</div>
                  ))}</td>
                  <td className={TD}><Badge ton={ETAT_ZONE[z.etat][1]}>{ETAT_ZONE[z.etat][0]}</Badge></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {ouverte && <FabricationDeZone z={ouverte} onFermer={() => setOuverte(null)} onChange={charger} />}
    </div>
  );
}

function FabricationDeZone({ z, onFermer, onChange }: { z: ZoneAFabriquer; onFermer: () => void; onChange: () => void }) {
  const [suivi, setSuivi] = useState<{ zones: Zone[]; articles: Article[] } | null>(null);
  const [erreur, setErreur] = useState("");
  const charger = useCallback(() => {
    api<{ zones: Zone[]; articles: Article[] }>(`/projets/${z.projetId}/suivi-activite`).then(setSuivi).catch((e) => setErreur(messageErreur(e, "Chargement impossible.")));
  }, [z.projetId]);
  useEffect(() => { charger(); }, [charger]);
  const zone = suivi?.zones.find((x) => x.dalleId === z.dalleId);
  return (
    <Sheet open onOpenChange={(o) => !o && onFermer()} large title={`Fabrication · ${niveauDalle({ reference: z.reference, emplacement: z.lieu })}`}
      description={`${z.projet} · ${z.activite} · ${[z.reference, z.detail, `${formatQuantite(z.surface)} m²`].filter(Boolean).join(" · ")}`}
      footer={<Button variant="outline" onClick={onFermer}>Fermer</Button>}>
      <Alerte message={erreur} />
      {zone?.fabrication ? (
        <div className="-ml-10">
          <EditeurFabrication projetId={z.projetId} zone={zone} articles={suivi!.articles} lectureSeule={z.bloque} onErreur={setErreur}
            onChange={() => { charger(); onChange(); }} />
        </div>
      ) : suivi && <p className="text-secondaire">Cette zone n&apos;a plus de fabrication à suivre.</p>}
    </Sheet>
  );
}
