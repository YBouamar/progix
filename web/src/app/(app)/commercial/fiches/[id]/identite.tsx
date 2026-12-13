"use client";

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import Link from "next/link";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { PartenaireCombo } from "@/components/partenaire-combo";
import { AffichageCoordonnee } from "../../commun/coordonnee";
import type { AffaireResume, Coordonnee } from "../../commun/types";
import { STATUTS_PROSPECT } from "../../commun/libelles";
import { BandeauMessage, Carte, texteErreur, useEnvoi } from "../../parametres/utilitaires";
import { type Conflit, lireConflit, PanneauDoublons } from "../../prospects/prospect-sheet";
import { libelleDe, type OptionsProspect } from "../../prospects/types";

// ---------- Types de la réponse de GET /commercial/fiches/{id}

export type ContactFiche = { nom: string | null; fonction: string | null; telephone: Coordonnee; email: Coordonnee };
export type ConditionsFiche = {
  entite: string; commercialId: string | null; commercialNom: string | null; regionId: string | null; regionNom: string | null; codeClient: string | null;
  codeTarifaire: string | null; modePaiement: string | null; delaiPaiement: string | null; plafondCredit: number | null; plafondModalite: string | null;
  assuranceCredit: number | null; compteOuvertLe: string | null;
};
export type LigneHistorique = { entite: string; commercialId: string | null; commercialNom: string | null; du: string; au: string | null };
export type LigneChronologie = { id: string; type: string; date: string; contenu: string; auteurNom: string | null; affaireId: string | null };
export type DetailFiche = {
  fiche: {
    id: string; partenaireId: string | null; raisonSociale: string; statut: "prospect" | "client"; statutProspect: string; source: string; sourceDetail: string | null;
    segment: string | null; ville: string | null; zone: string | null; adresse: string | null; nature: string; produitsInteret: string[];
    formeJuridique: string | null; capital: number | null; representantLegal: string | null; objetSocial: string | null; banque: string | null;
    importRef: string | null; devenuClientLe: string | null; archive: boolean; creeLe: string;
  };
  identite: {
    source: "prospect" | "partenaire"; type: string | null; nature: string; adresse: string | null; ville: string | null; ice: string | null; rc: string | null; cin: string | null;
    identifiantFiscal?: string | null; patente?: string | null; identifiants?: string | null; manques?: string[];
  };
  coordonnees: { telephone: Coordonnee; email: Coordonnee; contacts: ContactFiche[] };
  coordonneesMasquees: boolean;
  conditions: ConditionsFiche[];
  historique: LigneHistorique[];
  affaires: AffaireResume[];
  chronologie: LigneChronologie[];
  alertes: string[];
  droits: {
    peutModifier: boolean; peutQualifier: boolean; peutRattacher: boolean; peutAffecter: boolean; peutArchiver: boolean; peutConditions: boolean; voitCoordonnees: boolean;
  };
};

const TYPES_PARTENAIRE: Record<string, string> = {
  client_final: "Client final", entreprise_construction: "Entreprise de construction", maitre_ouvrage: "Maître d'ouvrage", architecte: "Architecte",
  bet: "Bureau d'études", bct: "Bureau de contrôle", fournisseur: "Fournisseur", sous_traitant: "Sous-traitant", agent: "Agent commercial",
};
const NATURES: Record<string, string> = { morale: "Personne morale", physique: "Personne physique", autre: "Autre" };

const Valeur = ({ label, children }: { label: string; children?: React.ReactNode }) => (
  <div>
    <dt className="text-[12px] font-semibold uppercase tracking-wide text-attenue">{label}</dt>
    <dd className="mt-0.5 text-sm">{children || <span className="text-attenue">-</span>}</dd>
  </div>
);

/** Identité légale et commerciale de la fiche, coordonnées et contacts. Rattachée à un partenaire, la fiche suit l'identité du partenaire. */
export function Identite({ vue, options, onModifier, onCompleter }: { vue: DetailFiche; options: OptionsProspect | null; onModifier: () => void; onCompleter: () => void }) {
  const { fiche: f, identite: i, coordonnees: c, droits } = vue;
  return (
    <Carte titre="Identité et coordonnées">
      <div className="flex flex-wrap justify-end gap-2 max-sm:flex-col">
        {droits.peutModifier && <Button size="sm" variant="outline" onClick={onModifier}>Modifier la fiche</Button>}
        {droits.peutModifier && <Button size="sm" variant="outline" onClick={onCompleter}>Compléter une coordonnée</Button>}
      </div>
      <dl className="mt-3 grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
        <Valeur label="Nature">{NATURES[i.nature] ?? i.nature}</Valeur>
        {i.type && <Valeur label="Type de partenaire">{TYPES_PARTENAIRE[i.type] ?? i.type.replace(/_/g, " ")}</Valeur>}
        <Valeur label="Ville">{i.ville ?? f.ville}</Valeur>
        <Valeur label="Adresse">{i.adresse ?? f.adresse}</Valeur>
        <Valeur label="Zone">{f.zone}</Valeur>
        <Valeur label="Source">{libelleDe(options?.sources, f.source)}{f.sourceDetail && <span className="text-secondaire"> · {f.sourceDetail}</span>}</Valeur>
        <Valeur label="Segment">{libelleDe(options?.segments, f.segment)}</Valeur>
        <Valeur label="Produits d'intérêt">{f.produitsInteret.map((p) => libelleDe(options?.produits, p)).join(", ")}</Valeur>
        {i.source === "partenaire" ? (
          <Valeur label="Identifiants légaux">{i.identifiants}</Valeur>
        ) : (
          <>
            <Valeur label="ICE">{i.ice}</Valeur><Valeur label="RC">{i.rc}</Valeur><Valeur label="Identifiant fiscal">{i.identifiantFiscal}</Valeur>
            <Valeur label="Patente">{i.patente}</Valeur><Valeur label="CIN">{i.cin}</Valeur>
          </>
        )}
        <Valeur label="Forme juridique">{f.formeJuridique}</Valeur>
        <Valeur label="Capital">{f.capital !== null ? `${f.capital.toLocaleString("fr-FR")} DH` : null}</Valeur>
        <Valeur label="Représentant légal">{f.representantLegal}</Valeur>
        <Valeur label="Banque">{f.banque}</Valeur>
        <Valeur label="Objet social">{f.objetSocial}</Valeur>
        {f.importRef && <Valeur label="Référence d'import">{f.importRef}</Valeur>}
      </dl>
      {(i.manques?.length ?? 0) > 0 && <p className="mt-3 text-[12px] text-orange-texte">Fiche partenaire à compléter : {i.manques!.join(", ")}.</p>}

      <h3 className="mt-6 text-[13px] font-bold">Coordonnées</h3>
      <dl className="mt-2 grid gap-4 sm:grid-cols-2">
        <Valeur label="Téléphone"><AffichageCoordonnee c={c.telephone} lien="tel" /></Valeur>
        <Valeur label="Courriel"><AffichageCoordonnee c={c.email} lien="mailto" /></Valeur>
      </dl>
      {c.contacts.length > 0 && (
        <div className="mt-4 overflow-x-auto">
          <table className="tableau-cartes w-full text-left text-[13px]">
            <thead>
              <tr className="border-b border-bordure text-[12px] uppercase tracking-wide text-attenue">
                <th className="py-2 pr-4 font-semibold">Contact</th><th className="py-2 pr-4 font-semibold">Fonction</th><th className="py-2 pr-4 font-semibold">Téléphone</th><th className="py-2 font-semibold">Courriel</th>
              </tr>
            </thead>
            <tbody>
              {c.contacts.map((k, n) => (
                <tr key={n} className="border-b border-bordure last:border-0">
                  <td className="py-2 pr-4 font-semibold">{k.nom}</td><td className="py-2 pr-4">{k.fonction}</td>
                  <td className="py-2 pr-4"><AffichageCoordonnee c={k.telephone} lien="tel" /></td><td className="py-2"><AffichageCoordonnee c={k.email} lien="mailto" /></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {vue.coordonneesMasquees && <p className="mt-3 text-[12px] text-secondaire">Vos droits ne permettent pas de lire les coordonnées. Une coordonnée vide peut être complétée, une existante ne se remplace pas.</p>}
    </Carte>
  );
}

/** Qualification d'un prospect (nouveau, à qualifier, qualifié, abandonné) : chaque changement laisse une note dans la chronologie. */
export function Qualification({ vue, recharger }: { vue: DetailFiche; recharger: () => Promise<void> }) {
  const { envoi, message, agir } = useEnvoi(recharger);
  const { fiche: f, droits } = vue;
  if (f.statut !== "prospect") return null;
  return (
    <Carte titre="Qualification" aide="Un prospect devient client à sa première facture : le statut de client ne se règle pas à la main.">
      <BandeauMessage message={message} />
      <div role="group" aria-label="Statut du prospect" className="flex flex-wrap gap-2">
        {Object.entries(STATUTS_PROSPECT).map(([code, s]) => (
          <button key={code} type="button" aria-pressed={f.statutProspect === code} disabled={!droits.peutQualifier || envoi}
            onClick={() => f.statutProspect !== code && agir(() => api(`/commercial/fiches/${f.id}/statut-prospect`, { method: "POST", body: JSON.stringify({ statut: code }) }), `Prospect : ${s.label}.`)}
            className={cn("cursor-pointer rounded-full px-3.5 py-1.5 text-[13px] font-semibold disabled:cursor-default",
              f.statutProspect === code ? "bg-marine text-white" : "border border-bordure-forte bg-white text-texte enabled:hover:bg-fond")}>
            {s.label}
          </button>
        ))}
      </div>
    </Carte>
  );
}

/** Rattachement à un partenaire de PROGIX (existant ou créé depuis la fiche) et archivage du prospect. */
export function Actions({ vue, recharger }: { vue: DetailFiche; recharger: () => Promise<void> }) {
  const router = useRouter();
  const { fiche: f, droits } = vue;
  const [rattacher, setRattacher] = useState(false);
  const [archiver, setArchiver] = useState(false);
  const [choix, setChoix] = useState<{ id: string | null; texte: string }>({ id: null, texte: "" });
  const [conflit, setConflit] = useState<Conflit | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);

  const ouvrirRattachement = () => { setChoix({ id: null, texte: "" }); setConflit(null); setErreur(""); setRattacher(true); };

  const lancer = async (partenaireId: string | null, malgre: boolean) => {
    setEnvoi(true); setErreur("");
    if (!malgre) setConflit(null);
    try {
      const r = await api<{ ficheId: string; reunie: boolean }>(`/commercial/fiches/${f.id}/rattacher`, {
        method: "POST", body: JSON.stringify({ partenaireId, type: null, malgreDoublonsProbables: malgre || null }),
      });
      setRattacher(false);
      if (r.reunie) router.replace(`/commercial/fiches/${r.ficheId}`); else await recharger();
    } catch (e) {
      const c = lireConflit(e);
      if (c) setConflit(c); else setErreur(texteErreur(e, "Le rattachement a échoué."));
    } finally { setEnvoi(false); }
  };

  const basculerArchive = async () => {
    setEnvoi(true); setErreur("");
    try { await api(`/commercial/fiches/${f.id}/archive`, { method: "POST", body: JSON.stringify({ archive: !f.archive }) }); setArchiver(false); await recharger(); }
    catch (e) { setErreur(texteErreur(e)); }
    finally { setEnvoi(false); }
  };

  if (!droits.peutRattacher && !droits.peutArchiver) return null;
  return (
    <Carte titre="Rattachement et archivage"
      aide={f.partenaireId ? "Cette fiche est rattachée à un partenaire de PROGIX." : "Rattachez le prospect à un partenaire existant, ou créez le partenaire à partir de la fiche. Un partenaire n'a qu'une fiche : les deux fiches se réunissent."}>
      <div className="flex flex-wrap gap-2">
        {droits.peutRattacher && <Button variant="outline" onClick={ouvrirRattachement}>Rattacher à un partenaire</Button>}
        {droits.peutArchiver && <Button variant="outline" onClick={() => { setErreur(""); setArchiver(true); }}>{f.archive ? "Restaurer le prospect" : "Archiver le prospect"}</Button>}
        {f.partenaireId && <Link href={`/clients/${f.partenaireId}`} className="inline-flex h-10 items-center text-[13px] font-semibold text-marine hover:underline">Ouvrir la fiche partenaire</Link>}
      </div>

      <Modal open={rattacher} onOpenChange={(o) => { if (!o && !envoi) setRattacher(false); }} large title="Rattacher à un partenaire"
        description="Le prospect rejoint un partenaire de PROGIX : ses coordonnées vides se complètent avec celles du prospect, sans rien remplacer."
        footer={<>
          <Button variant="outline" disabled={envoi} onClick={() => setRattacher(false)}>Annuler</Button>
          <Button variant="outline" disabled={envoi} onClick={() => lancer(null, false)}>Créer le partenaire depuis la fiche</Button>
          <Button disabled={envoi || !choix.id} onClick={() => lancer(choix.id, false)}>Rattacher au partenaire choisi</Button>
        </>}>
        <div className="flex flex-col gap-4">
          {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
          <Field label="Partenaire existant">
            <PartenaireCombo id={choix.id} texte={choix.texte} placeholder="Rechercher un client ou un partenaire" onChange={(id, texte) => setChoix({ id, texte })} />
          </Field>
          {conflit && <PanneauDoublons conflit={conflit} envoi={envoi} texteConfirmer="Créer le partenaire quand même" onConfirmer={() => lancer(null, true)} onOuvert={(id) => lancer(id, false)} />}
        </div>
      </Modal>

      <Modal open={archiver} onOpenChange={(o) => { if (!o && !envoi) setArchiver(false); }} title={f.archive ? "Restaurer ce prospect ?" : "Archiver ce prospect ?"}
        description={f.archive ? "Il reviendra dans la liste des prospects." : "Il sort de la liste des prospects actifs, avec son historique. Vous pourrez le restaurer."}
        footer={<>
          <Button variant="outline" disabled={envoi} onClick={() => setArchiver(false)}>Annuler</Button>
          <Button disabled={envoi} onClick={basculerArchive}>{f.archive ? "Restaurer" : "Archiver"}</Button>
        </>}>
        {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    </Carte>
  );
}

// ---------- Modification de la fiche

type Erreurs = Record<string, string>;
const parChamp = (e: ApiError): Erreurs => Object.fromEntries(Object.entries(e.errors ?? {}).map(([k, v]) => [k.charAt(0).toLowerCase() + k.slice(1), v[0]]));

/**
 * Modification de la fiche (PUT). Rattachée, seuls les champs communs changent (nom, identité légale et coordonnées suivent le partenaire).
 * Une coordonnée masquée n'est pas envoyée : le serveur garde la valeur existante.
 */
export function EditionFiche({ vue, options, ouvert, onFermer, recharger }: {
  vue: DetailFiche; options: OptionsProspect | null; ouvert: boolean; onFermer: () => void; recharger: () => Promise<void>;
}) {
  const { fiche: f, identite: i, coordonnees: c } = vue;
  const rattachee = f.partenaireId !== null;
  const contact = c.contacts[0];
  const depart = () => ({
    raisonSociale: f.raisonSociale, source: f.source, sourceDetail: f.sourceDetail ?? "", segment: f.segment ?? "", ville: (i.ville ?? f.ville) ?? "", zone: f.zone ?? "", adresse: (i.adresse ?? f.adresse) ?? "",
    contactNom: contact?.nom ?? "", contactFonction: contact?.fonction ?? "", telephone: c.telephone.valeur ?? "", email: c.email.valeur ?? "",
    ice: i.ice ?? "", rc: i.rc ?? "", identifiantFiscal: i.identifiantFiscal ?? "", patente: i.patente ?? "", cin: i.cin ?? "",
    formeJuridique: f.formeJuridique ?? "", capital: f.capital === null ? "" : String(f.capital), representantLegal: f.representantLegal ?? "", objetSocial: f.objetSocial ?? "", banque: f.banque ?? "",
    produitsInteret: f.produitsInteret,
  });
  const [s, setS] = useState(depart);
  const [erreurs, setErreurs] = useState<Erreurs>({});
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);
  useEffect(() => {
    if (ouvert) { setS(depart()); setErreurs({}); setMessage(""); }
    // Le formulaire se réinitialise à l'ouverture seulement : un rechargement de la fiche ne doit pas effacer la saisie.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ouvert]);

  const maj = (k: keyof ReturnType<typeof depart>, v: string) => setS((p) => ({ ...p, [k]: v }));
  const nul = (v: string) => v.trim() || null;

  const enregistrer = async (e: React.FormEvent) => {
    e.preventDefault();
    setEnvoi(true); setErreurs({}); setMessage("");
    try {
      await api(`/commercial/fiches/${f.id}`, {
        method: "PUT",
        body: JSON.stringify({
          raisonSociale: s.raisonSociale, source: s.source, sourceDetail: nul(s.sourceDetail), segment: nul(s.segment), ville: nul(s.ville), zone: nul(s.zone), adresse: nul(s.adresse),
          contactNom: nul(s.contactNom), contactFonction: nul(s.contactFonction),
          telephone: c.telephone.masquee ? null : nul(s.telephone), email: c.email.masquee ? null : nul(s.email),
          ice: rattachee ? null : nul(s.ice), rc: rattachee ? null : nul(s.rc), identifiantFiscal: rattachee ? null : nul(s.identifiantFiscal), patente: rattachee ? null : nul(s.patente), cin: rattachee ? null : nul(s.cin),
          formeJuridique: nul(s.formeJuridique), capital: s.capital.trim() === "" ? null : Number(s.capital.replace(/\s/g, "").replace(",", ".")),
          representantLegal: nul(s.representantLegal), objetSocial: nul(s.objetSocial), banque: nul(s.banque), produitsInteret: s.produitsInteret,
        }),
      });
      await recharger();
      onFermer();
    } catch (err) {
      if (err instanceof ApiError && err.errors && Object.keys(err.errors).length > 0) { setErreurs(parChamp(err)); setMessage("Corrigez les champs signalés."); }
      else setMessage(texteErreur(err));
    } finally { setEnvoi(false); }
  };

  const bascule = (code: string) => setS((p) => ({ ...p, produitsInteret: p.produitsInteret.includes(code) ? p.produitsInteret.filter((x) => x !== code) : [...p.produitsInteret, code] }));
  return (
    <Sheet open={ouvert} onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} title="Modifier la fiche"
      description={rattachee ? "Fiche rattachée : le nom, l'identité légale et les coordonnées se modifient sur la fiche du partenaire." : "Les coordonnées masquées gardent leur valeur."}
      footer={<>
        <Button variant="outline" type="button" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button type="submit" form="form-fiche" disabled={envoi}>{envoi ? "Enregistrement..." : "Enregistrer"}</Button>
      </>}>
      <form id="form-fiche" onSubmit={enregistrer} className="flex flex-col gap-4">
        {message && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{message}</div>}
        <Field label="Raison sociale ou nom" required error={erreurs.raisonSociale}>
          <Input value={s.raisonSociale} disabled={rattachee} maxLength={200} onChange={(e) => maj("raisonSociale", e.target.value)} />
        </Field>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Source" required error={erreurs.source}>
            <Select value={s.source} onChange={(e) => maj("source", e.target.value)}>
              {(options?.sources ?? []).map((x) => <option key={x.code} value={x.code}>{x.libelle}</option>)}
              {!options?.sources.some((x) => x.code === f.source) && <option value={f.source}>{f.source}</option>}
            </Select>
          </Field>
          <Field label="Précision de la source" error={erreurs.sourceDetail}><Input value={s.sourceDetail} maxLength={200} onChange={(e) => maj("sourceDetail", e.target.value)} /></Field>
          <Field label="Segment" error={erreurs.segment}>
            <Select value={s.segment} onChange={(e) => maj("segment", e.target.value)}>
              <option value="">Non précisé</option>
              {(options?.segments ?? []).map((x) => <option key={x.code} value={x.code}>{x.libelle}</option>)}
            </Select>
          </Field>
          <Field label="Ville" error={erreurs.ville}><Input value={s.ville} maxLength={100} onChange={(e) => maj("ville", e.target.value)} /></Field>
          <Field label="Zone" error={erreurs.zone}><Input value={s.zone} maxLength={100} onChange={(e) => maj("zone", e.target.value)} /></Field>
          <Field label="Adresse" error={erreurs.adresse}><Input value={s.adresse} maxLength={300} onChange={(e) => maj("adresse", e.target.value)} /></Field>
          {!rattachee && (
            <>
              <Field label="Contact" error={erreurs.contactNom}><Input value={s.contactNom} maxLength={150} onChange={(e) => maj("contactNom", e.target.value)} /></Field>
              <Field label="Fonction du contact" error={erreurs.contactFonction}><Input value={s.contactFonction} maxLength={100} onChange={(e) => maj("contactFonction", e.target.value)} /></Field>
              <Field label="Téléphone" error={erreurs.telephone}>
                {c.telephone.masquee ? <Input value="Masqué" disabled /> : <Input type="tel" value={s.telephone} maxLength={30} onChange={(e) => maj("telephone", e.target.value)} />}
              </Field>
              <Field label="Courriel" error={erreurs.email}>
                {c.email.masquee ? <Input value="Masqué" disabled /> : <Input type="email" value={s.email} maxLength={200} onChange={(e) => maj("email", e.target.value)} />}
              </Field>
              <Field label="ICE" error={erreurs.ice}><Input value={s.ice} inputMode="numeric" maxLength={20} onChange={(e) => maj("ice", e.target.value)} /></Field>
              <Field label="CIN" error={erreurs.cin}><Input value={s.cin} maxLength={20} onChange={(e) => maj("cin", e.target.value)} /></Field>
              <Field label="RC" error={erreurs.rc}><Input value={s.rc} maxLength={40} onChange={(e) => maj("rc", e.target.value)} /></Field>
              <Field label="Identifiant fiscal" error={erreurs.identifiantFiscal}><Input value={s.identifiantFiscal} maxLength={30} onChange={(e) => maj("identifiantFiscal", e.target.value)} /></Field>
              <Field label="Patente" error={erreurs.patente}><Input value={s.patente} maxLength={30} onChange={(e) => maj("patente", e.target.value)} /></Field>
            </>
          )}
          <Field label="Forme juridique" error={erreurs.formeJuridique}><Input value={s.formeJuridique} maxLength={60} onChange={(e) => maj("formeJuridique", e.target.value)} /></Field>
          <Field label="Capital (DH)" error={erreurs.capital}><Input inputMode="decimal" value={s.capital} onChange={(e) => maj("capital", e.target.value.replace(/[^\d.,\s]/g, ""))} /></Field>
          <Field label="Représentant légal" error={erreurs.representantLegal}><Input value={s.representantLegal} maxLength={150} onChange={(e) => maj("representantLegal", e.target.value)} /></Field>
          <Field label="Banque" error={erreurs.banque}><Input value={s.banque} maxLength={100} onChange={(e) => maj("banque", e.target.value)} /></Field>
          <Field label="Objet social" error={erreurs.objetSocial} className="sm:col-span-2"><Input value={s.objetSocial} maxLength={500} onChange={(e) => maj("objetSocial", e.target.value)} /></Field>
        </div>
        <div>
          <p className="mb-1.5 text-[13px] font-semibold text-secondaire">Produits d&apos;intérêt</p>
          <div className="flex flex-wrap gap-2">
            {(options?.produits ?? []).map((p) => (
              <label key={p.code} className={cn("flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2 text-[13px]", s.produitsInteret.includes(p.code) ? "border-marine bg-fond" : "border-bordure")}>
                <input type="checkbox" className="h-4 w-4 accent-marine" checked={s.produitsInteret.includes(p.code)} onChange={() => bascule(p.code)} />
                {p.libelle}
              </label>
            ))}
          </div>
        </div>
      </form>
    </Sheet>
  );
}

const COORDONNEES_VIDES = { telephone: "", email: "", nom: "", fonction: "", contactTelephone: "", contactEmail: "" };

/** Complète une coordonnée vide (téléphone, courriel, contact) : ouvert à qui ne voit pas les coordonnées ; une coordonnée renseignée ne se remplace jamais. */
export function CompleterCoordonnees({ ficheId, ouvert, onFermer, recharger }: { ficheId: string; ouvert: boolean; onFermer: () => void; recharger: () => Promise<void> }) {
  const [s, setS] = useState(COORDONNEES_VIDES);
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);
  useEffect(() => { if (ouvert) { setS(COORDONNEES_VIDES); setMessage(""); } }, [ouvert]);
  const nul = (v: string) => v.trim() || null;

  const enregistrer = async (e: React.FormEvent) => {
    e.preventDefault();
    setEnvoi(true); setMessage("");
    try {
      await api(`/commercial/fiches/${ficheId}/coordonnees`, {
        method: "POST",
        body: JSON.stringify({
          telephone: nul(s.telephone), email: nul(s.email),
          contact: nul(s.nom) ? { nom: s.nom.trim(), fonction: nul(s.fonction), telephone: nul(s.contactTelephone), email: nul(s.contactEmail) } : null,
        }),
      });
      await recharger();
      onFermer();
    } catch (err) { setMessage(texteErreur(err)); }
    finally { setEnvoi(false); }
  };

  return (
    <Modal open={ouvert} onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} large title="Compléter une coordonnée"
      description="Une coordonnée déjà renseignée ne se remplace pas : seules les coordonnées vides se complètent."
      footer={<>
        <Button variant="outline" type="button" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button type="submit" form="form-coordonnees" disabled={envoi}>{envoi ? "Enregistrement..." : "Compléter"}</Button>
      </>}>
      <form id="form-coordonnees" onSubmit={enregistrer} className="grid gap-4 sm:grid-cols-2">
        {message && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte sm:col-span-2">{message}</div>}
        <Field label="Téléphone"><Input type="tel" value={s.telephone} maxLength={30} onChange={(e) => setS({ ...s, telephone: e.target.value })} /></Field>
        <Field label="Courriel"><Input type="email" value={s.email} maxLength={200} onChange={(e) => setS({ ...s, email: e.target.value })} /></Field>
        <Field label="Nom du contact"><Input value={s.nom} maxLength={150} onChange={(e) => setS({ ...s, nom: e.target.value })} /></Field>
        <Field label="Fonction du contact"><Input value={s.fonction} maxLength={100} onChange={(e) => setS({ ...s, fonction: e.target.value })} /></Field>
        <Field label="Téléphone du contact"><Input type="tel" value={s.contactTelephone} maxLength={30} onChange={(e) => setS({ ...s, contactTelephone: e.target.value })} /></Field>
        <Field label="Courriel du contact"><Input type="email" value={s.contactEmail} maxLength={200} onChange={(e) => setS({ ...s, contactEmail: e.target.value })} /></Field>
      </form>
    </Modal>
  );
}
