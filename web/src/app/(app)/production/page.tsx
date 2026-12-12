"use client";

import { useCallback, useEffect, useState } from "react";
import { Plus, Search } from "lucide-react";
import { api } from "@/lib/api";
import { peut, peutEcrire, useAuth } from "@/lib/auth";
import { formatQuantite } from "@/lib/negoce";
import { cn, filtrerDecimal, formatDate, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Alerte, TABLE_BOITE, TD, TH, THEAD, Vide, messageErreur, useArticles } from "@/components/negoce/commun";
import { Annulation } from "@/components/negoce/annulation";

type Ligne = { id: string; nom: string; actif: boolean; declarations: number };
type Declaration = {
  id: string; numero: string; date: string; ligne: string; designation: string; code: string; unite: string; quantiteBonne: number; quantiteRebut: number;
  taux: number | null; numeroLot: string; notes: string | null; par: string; annule: boolean; motifAnnulation: string | null;
};
type Taux = { articleId: string; code: string; designation: string; unite: string; annee: number; mois: number; bonne: number; rebut: number; taux: number | null };
type Rebut = { annee: number; lignes: Taux[]; tauxAnnuel: number | null };

const MOIS = ["janv.", "févr.", "mars", "avr.", "mai", "juin", "juil.", "août", "sept.", "oct.", "nov.", "déc."];
const pourcent = (t: number | null) => (t === null ? "-" : `${t.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} %`);
const aujourdhui = () => new Date().toLocaleDateString("fr-CA");

/** Production de l'usine BECOMAR : déclarations par jour, ligne et article, taux de rebut, lignes de production. */
export default function ProductionPage() {
  const { user } = useAuth();
  const lignesEcrit = peutEcrire(user, "production_lignes");
  const [onglet, setOnglet] = useState<"declarations" | "rebut" | "lignes">("declarations");
  const onglets = [["declarations", "Déclarations"], ["rebut", "Taux de rebut"], ...(lignesEcrit ? [["lignes", "Lignes de production"]] : [])] as [typeof onglet, string][];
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
      {onglet === "declarations" ? <Declarations /> : onglet === "rebut" ? <TauxRebut /> : <Lignes />}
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

  const charger = useCallback(() => {
    const p = new URLSearchParams();
    if (recherche.trim()) p.set("recherche", recherche.trim());
    api<Declaration[]>(`/negoce/production/declarations?${p}`).then((r) => { setListe(r); setErreur(""); }).catch((e) => setErreur(messageErreur(e, "Chargement impossible.")));
  }, [recherche]);
  useEffect(() => { const t = setTimeout(charger, 250); return () => clearTimeout(t); }, [charger]);

  return (
    <div>
      <div className="mb-5 flex flex-wrap items-center gap-3">
        <div className="relative w-full max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
          <Input className="pl-9" placeholder="Numéro, lot ou article" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
        </div>
        {ecrit && <Button className="ml-auto" onClick={() => setNouvelle(true)}><Plus size={16} />Déclarer une production</Button>}
      </div>
      <Alerte message={erreur} />
      {liste && liste.length === 0 ? <Vide texte="Aucune production déclarée. Chaque déclaration fait entrer la quantité bonne dans le stock de BECOMAR." /> : (
        <div className={TABLE_BOITE}>
          <table className="w-full text-left">
            <thead className={THEAD}><tr><th className={TH}>Déclaration</th><th className={TH}>Article et lot</th><th className={TH}>Ligne</th><th className={`${TH} text-right`}>Bonne</th><th className={`${TH} text-right`}>Rebut</th><th className={TH}></th></tr></thead>
            <tbody>
              {(liste ?? []).map((d) => (
                <tr key={d.id} className={cn("border-b border-bordure last:border-0", d.annule && "opacity-60")}>
                  <td className={TD}><div className="font-display font-bold text-marine">{d.numero}</div><div className="text-[12px] text-attenue">{formatDate(d.date)} · {d.par}</div></td>
                  <td className={TD}><div className="font-semibold">{d.designation}</div><div className="font-display text-[12px] text-secondaire">Lot {d.numeroLot}</div></td>
                  <td className={`${TD} text-secondaire`}>{d.ligne}</td>
                  <td className={`${TD} text-right font-display`}>{formatQuantite(d.quantiteBonne)} {d.unite}</td>
                  <td className={`${TD} text-right font-display`}>{formatQuantite(d.quantiteRebut)}<div className="text-[12px] text-attenue">{pourcent(d.taux)}</div></td>
                  <td className={`${TD} text-right`}>
                    {d.annule ? <span title={d.motifAnnulation ?? undefined}><Badge>Annulée</Badge></span>
                      : annule && <Button variant="ghost" size="sm" className="text-rouge-texte" onClick={() => setAnnulation(d)}>Annuler</Button>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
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
