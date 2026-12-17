"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { Plus, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { AttenteLignes } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { AffichageCoordonnee } from "../commun/coordonnee";
import type { Coordonnee } from "../commun/types";
import { texteErreur } from "../parametres/utilitaires";
import { type Conflit, lireConflit, PanneauDoublons } from "../prospects/prospect-sheet";

type Contact = { nom: string; fonction: string | null; telephone: Coordonnee; email: Coordonnee };
type Ligne = { id: string; nom: string; type: string; typeLabel: string | null; ville: string | null; telephone: Coordonnee; email: Coordonnee; contact: Contact | null; affaires: number };
type Liste = { peutCreer: boolean; coordonneesMasquees: boolean; items: Ligne[] };

/** Types proposés d'office ; tout autre partenaire cité dans une affaire apparaît aussi, et la recherche couvre tous les partenaires (D12). */
/** Types proposés pour le filtre et la création (libellés de PROGIX) ; dans la liste, le libellé vient du serveur. */
const TYPES: Record<string, string> = { maitre_ouvrage: "Maître d'ouvrage", architecte: "Architecte", bet: "Bureau d'études", bct: "Bureau de contrôle" };
const libelleType = (t: string) => TYPES[t] ?? t.replace(/_/g, " ");

/** Prescripteurs : maîtres d'ouvrage, architectes, bureaux d'études et de contrôle, avec leur contact et le nombre d'affaires où ils sont cités. */
/** Filtres par colonne (décidé le 2026-12-17), sur la liste chargée, en plus de la recherche et du type. */
const COLONNES: ColonneFiltre<Ligne>[] = [
  { cle: "prescNom", libelle: "Prescripteur", type: "texte", valeur: (p) => p.nom },
  { cle: "prescVille", libelle: "Ville", type: "texte", valeur: (p) => p.ville },
  { cle: "prescContact", libelle: "Contact", type: "texte", valeur: (p) => [p.contact?.nom, p.contact?.fonction] },
  { cle: "prescTelephone", libelle: "Téléphone", type: "texte", valeur: (p) => [p.telephone.valeur, p.contact?.telephone.valeur] },
  { cle: "prescCourriel", libelle: "Courriel", type: "texte", valeur: (p) => [p.email.valeur, p.contact?.email.valeur] },
  { cle: "prescAffaires", libelle: "Affaires", type: "nombre", valeur: (p) => p.affaires },
];

export function Prescripteurs() {
  const [recherche, setRecherche] = useState("");
  const [q, setQ] = useState("");
  const [type, setType] = useState("");
  const [vue, setVue] = useState<Liste | null>(null);
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
  const barre = useFiltres(COLONNES);
  const lignes = useMemo(() => filtrerLignes(vue?.items, barre), [vue, barre]);

  useEffect(() => { const t = setTimeout(() => setQ(recherche.trim()), 300); return () => clearTimeout(t); }, [recherche]);
  const charger = useCallback(async () => {
    const p = new URLSearchParams();
    if (q) p.set("q", q);
    if (type) p.set("type", type);
    try { setVue(await api<Liste>(`/commercial/prescripteurs?${p}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Les prescripteurs n'ont pas pu être chargés."); }
  }, [q, type]);
  useEffect(() => { charger(); }, [charger]);

  return (
    <div>
      <BarreFiltres filtres={barre} className="mb-0">
        <div className="relative w-full sm:w-72">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-attenue" aria-hidden />
          <Input value={recherche} onChange={(e) => setRecherche(e.target.value)} placeholder="Nom (tout partenaire)" aria-label="Rechercher un prescripteur" className="pl-9" />
        </div>
        <Select value={type} onChange={(e) => setType(e.target.value)} aria-label="Type" className="w-auto">
          <option value="">Tous les types</option>
          {Object.entries(TYPES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
        </Select>
        {vue?.peutCreer && <Button className="ml-auto" onClick={() => setCreation(true)}><Plus className="h-4 w-4" aria-hidden />Nouveau prescripteur</Button>}
      </BarreFiltres>

      <div className="mt-4">
        {erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>
          : !vue ? <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>
          : lignes.length === 0 ? <p className="rounded-xl border border-bordure bg-white px-5 py-10 text-center text-[13px] text-secondaire">Aucun prescripteur dans cette vue.</p>
          : (
            <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
              <table className="tableau-cartes w-full min-w-[820px] border-collapse text-sm">
                <thead>
                  <tr className="border-b border-bordure text-left text-[12px] uppercase tracking-wide text-attenue">
                    <th className="px-4 py-3 font-semibold">Prescripteur</th><th className="px-4 py-3 font-semibold">Type</th><th className="px-4 py-3 font-semibold">Ville</th>
                    <th className="px-4 py-3 font-semibold">Contact</th><th className="px-4 py-3 font-semibold">Téléphone</th><th className="px-4 py-3 font-semibold">Courriel</th>
                    <th className="px-4 py-3 font-semibold">Affaires</th>
                  </tr>
                </thead>
                <tbody>
                  {lignes.map((p) => {
                    const tel = p.contact && (p.contact.telephone.valeur || p.contact.telephone.masquee) ? p.contact.telephone : p.telephone;
                    const mail = p.contact && (p.contact.email.valeur || p.contact.email.masquee) ? p.contact.email : p.email;
                    return (
                      <tr key={p.id} className="border-b border-bordure last:border-0">
                        <td className="px-4 py-3 font-semibold">{p.nom}</td>
                        <td className="px-4 py-3 text-secondaire">{p.typeLabel ?? libelleType(p.type)}</td>
                        <td className="px-4 py-3">{p.ville}</td>
                        <td className="px-4 py-3">{p.contact?.nom}{p.contact?.fonction && <div className="text-[12px] text-secondaire">{p.contact.fonction}</div>}</td>
                        <td className="px-4 py-3"><AffichageCoordonnee c={tel} lien="tel" /></td>
                        <td className="px-4 py-3"><AffichageCoordonnee c={mail} lien="mailto" /></td>
                        <td className="px-4 py-3 text-secondaire">{p.affaires > 0 ? p.affaires : "-"}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
              {vue.coordonneesMasquees && <p className="border-t border-bordure px-4 py-3 text-[13px] text-secondaire">Les téléphones et courriels ne sont visibles que par la direction commerciale et le secrétariat.</p>}
            </div>
          )}
      </div>

      <NouveauPrescripteur ouvert={creation} onFermer={() => setCreation(false)} onCree={() => { setCreation(false); charger(); }} />
    </div>
  );
}

const VIDE = { type: "maitre_ouvrage", nom: "", ville: "", telephone: "", email: "", contactNom: "", contactFonction: "", contactTelephone: "", contactEmail: "" };

/** Création d'un prescripteur : un partenaire, contrôlé comme sa fiche (doublon proposé, même téléphone à confirmer). */
function NouveauPrescripteur({ ouvert, onFermer, onCree }: { ouvert: boolean; onFermer: () => void; onCree: () => void }) {
  const [f, setF] = useState(VIDE);
  const [erreurs, setErreurs] = useState<Record<string, string>>({});
  const [message, setMessage] = useState("");
  const [conflit, setConflit] = useState<Conflit | null>(null);
  const [envoi, setEnvoi] = useState(false);
  useEffect(() => { if (ouvert) { setF(VIDE); setErreurs({}); setMessage(""); setConflit(null); } }, [ouvert]);
  const nul = (v: string) => v.trim() || null;

  const enregistrer = async (malgre: boolean) => {
    setEnvoi(true); setErreurs({}); setMessage("");
    if (!malgre) setConflit(null);
    try {
      await api("/commercial/prescripteurs", {
        method: "POST",
        body: JSON.stringify({
          type: f.type, nom: f.nom, ville: nul(f.ville), telephone: nul(f.telephone), email: nul(f.email), malgreDoublonsProbables: malgre || null,
          contact: nul(f.contactNom) ? { nom: f.contactNom.trim(), fonction: nul(f.contactFonction), telephone: nul(f.contactTelephone), email: nul(f.contactEmail) } : null,
        }),
      });
      onCree();
    } catch (e) {
      const c = lireConflit(e);
      if (c) setConflit(c);
      else if (e instanceof ApiError && e.errors && Object.keys(e.errors).length > 0) {
        setErreurs(Object.fromEntries(Object.entries(e.errors).map(([k, v]) => [k.charAt(0).toLowerCase() + k.slice(1), v[0]]))); setMessage("Corrigez les champs signalés.");
      } else setMessage(texteErreur(e));
    } finally { setEnvoi(false); }
  };

  return (
    <Modal open={ouvert} onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} large title="Nouveau prescripteur"
      description="Le prescripteur est créé comme partenaire de PROGIX : un nom déjà connu vous est proposé."
      footer={<>
        <Button variant="outline" type="button" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button type="submit" form="form-prescripteur" disabled={envoi}>{envoi ? "Enregistrement..." : "Créer le prescripteur"}</Button>
      </>}>
      <form id="form-prescripteur" onSubmit={(e) => { e.preventDefault(); enregistrer(false); }} className="grid gap-4 sm:grid-cols-2">
        {message && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte sm:col-span-2">{message}</div>}
        {conflit && <div className="sm:col-span-2"><PanneauDoublons conflit={conflit} envoi={envoi} texteConfirmer="Créer quand même" onConfirmer={() => enregistrer(true)} /></div>}
        <Field label="Type" required error={erreurs.type}>
          <Select value={f.type} onChange={(e) => setF({ ...f, type: e.target.value })}>{Object.entries(TYPES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</Select>
        </Field>
        <Field label="Nom" required error={erreurs.nom}><Input autoFocus value={f.nom} maxLength={200} onChange={(e) => { setF({ ...f, nom: e.target.value }); setConflit(null); }} /></Field>
        <Field label="Ville"><Input value={f.ville} maxLength={100} onChange={(e) => setF({ ...f, ville: e.target.value })} /></Field>
        <Field label="Téléphone"><Input type="tel" value={f.telephone} maxLength={30} onChange={(e) => setF({ ...f, telephone: e.target.value })} /></Field>
        <Field label="Courriel" className="sm:col-span-2"><Input type="email" value={f.email} maxLength={200} onChange={(e) => setF({ ...f, email: e.target.value })} /></Field>
        <Field label="Contact"><Input value={f.contactNom} maxLength={150} onChange={(e) => setF({ ...f, contactNom: e.target.value })} /></Field>
        <Field label="Fonction du contact"><Input value={f.contactFonction} maxLength={100} onChange={(e) => setF({ ...f, contactFonction: e.target.value })} /></Field>
        <Field label="Téléphone du contact"><Input type="tel" value={f.contactTelephone} maxLength={30} onChange={(e) => setF({ ...f, contactTelephone: e.target.value })} /></Field>
        <Field label="Courriel du contact"><Input type="email" value={f.contactEmail} maxLength={200} onChange={(e) => setF({ ...f, contactEmail: e.target.value })} /></Field>
      </form>
    </Modal>
  );
}
