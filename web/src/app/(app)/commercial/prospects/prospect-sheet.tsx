"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { SOCIETES } from "../commun/libelles";
import { texteErreur } from "../parametres/utilitaires";
import { type DoublonsPartenaires, MOTIFS_DOUBLON, type OptionsProspect, type PartenaireProche } from "./types";

/** Réponse 409 d'une création ou d'un rattachement : fiche existante, ou partenaires proches (ICE, CIN, nom : bloquant ; téléphone : à confirmer). */
export type Conflit = {
  message: string; confirmable: boolean;
  fiche: { id: string; raisonSociale: string; statut: string; accessible?: boolean } | null;
  partenaires: DoublonsPartenaires | null;
};

/** Lit le corps d'un refus 409 de l'API ; nul si l'erreur n'est pas un conflit. */
export function lireConflit(e: unknown): Conflit | null {
  if (!(e instanceof ApiError) || e.status !== 409) return null;
  const d = (e.data ?? {}) as Partial<Conflit>;
  return { message: e.message, confirmable: d.confirmable === true, fiche: d.fiche ?? null, partenaires: d.partenaires ?? null };
}

/**
 * Doublon proposé au lieu d'une création : la fiche existante ou les partenaires proches s'ouvrent d'un clic ; un téléphone identique
 * seulement se confirme. Un doublon sur l'ICE, la CIN ou le nom n'a pas de bouton de confirmation.
 */
export function PanneauDoublons({ conflit, envoi, texteConfirmer, onConfirmer, onOuvert }: {
  conflit: Conflit; envoi?: boolean; texteConfirmer: string; onConfirmer?: () => void; onOuvert?: (partenaireId: string) => void;
}) {
  const router = useRouter();
  const [erreur, setErreur] = useState("");
  const [ouverture, setOuverture] = useState<string | null>(null);

  const ouvrir = async (p: PartenaireProche) => {
    if (!p.id) return;
    setOuverture(p.id); setErreur("");
    try {
      const r = await api<{ id: string }>(`/commercial/fiches/partenaire/${p.id}`, { method: "POST" });
      router.push(`/commercial/fiches/${r.id}`);
    } catch (e) { setErreur(texteErreur(e, "La fiche n'a pas pu être ouverte.")); }
    finally { setOuverture(null); }
  };

  const tous = [...(conflit.partenaires?.bloquants ?? []), ...(conflit.partenaires?.probables ?? [])];
  return (
    <div role="alert" className="rounded-lg border border-orange-texte/40 bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
      <p className="font-semibold">{conflit.message}</p>
      {conflit.fiche && (conflit.fiche.accessible === false ? (
        <p className="mt-2">Cette fiche n&apos;est pas dans votre portefeuille : demandez au commercial qui la suit, ou à la direction commerciale, de vous l&apos;affecter.</p>
      ) : (
        <p className="mt-2">
          <Link href={`/commercial/fiches/${conflit.fiche.id}`} className="font-semibold underline">Ouvrir la fiche « {conflit.fiche.raisonSociale} »</Link>
        </p>
      ))}
      {tous.length > 0 && (
        <ul className="mt-2 flex flex-col gap-2">
          {tous.map((p) => (
            <li key={`${p.id ?? p.nom}-${p.motif}`} className="flex flex-wrap items-center gap-2 rounded-lg bg-white px-3 py-2 text-texte">
              <span className="font-semibold">{p.nom}</span>
              {p.ville && <span className="text-secondaire">{p.ville}</span>}
              <Badge ton="orange">{MOTIFS_DOUBLON[p.motif] ?? p.motif}</Badge>
              {/* Partenaire au même téléphone, non nommé à qui ne voit pas les coordonnées : ni choix ni ouverture. */}
              {p.id && (
                <span className="ml-auto flex gap-2">
                  {onOuvert && <Button type="button" size="sm" variant="outline" disabled={envoi} onClick={() => onOuvert(p.id!)}>Choisir ce partenaire</Button>}
                  <Button type="button" size="sm" variant="outline" disabled={ouverture !== null} onClick={() => ouvrir(p)}>{ouverture === p.id ? "Ouverture..." : "Ouvrir sa fiche"}</Button>
                </span>
              )}
            </li>
          ))}
        </ul>
      )}
      {erreur && <p className="mt-2 text-rouge-texte">{erreur}</p>}
      {conflit.confirmable && onConfirmer && (
        <div className="mt-3"><Button type="button" size="sm" disabled={envoi} onClick={onConfirmer}>{envoi ? "Enregistrement..." : texteConfirmer}</Button></div>
      )}
    </div>
  );
}

const VIDE = {
  raisonSociale: "", source: "", sourceDetail: "", segment: "", ville: "", zone: "", adresse: "", contactNom: "", contactFonction: "", telephone: "", email: "",
  ice: "", rc: "", identifiantFiscal: "", patente: "", cin: "", produitsInteret: [] as string[], commercialId: "", entite: "",
};

type Erreurs = Record<string, string>;
const parChamp = (e: ApiError): Erreurs => Object.fromEntries(Object.entries(e.errors ?? {}).map(([k, v]) => [k.charAt(0).toLowerCase() + k.slice(1), v[0]]));

/**
 * Création d'un prospect. Le serveur refuse un nom déjà connu (fiche ou partenaire) et propose l'existant : l'écran l'affiche au lieu de créer.
 * Un même téléphone seulement se confirme ; un ICE, une CIN ou un nom identique ne se contourne pas.
 */
export function ProspectSheet({ ouvert, options, onFermer, onCree }: {
  ouvert: boolean; options: OptionsProspect | null; onFermer: () => void; onCree: (id: string) => void;
}) {
  const [f, setF] = useState(VIDE);
  const [erreurs, setErreurs] = useState<Erreurs>({});
  const [message, setMessage] = useState("");
  const [conflit, setConflit] = useState<Conflit | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const [legal, setLegal] = useState(false);

  useEffect(() => {
    if (!ouvert) return;
    setF({ ...VIDE, source: options?.sources[0]?.code ?? "" }); setErreurs({}); setMessage(""); setConflit(null); setLegal(false);
  }, [ouvert, options]);

  const maj = (champ: keyof typeof VIDE, valeur: string) => { setF((p) => ({ ...p, [champ]: valeur })); setConflit(null); };
  const basculeProduit = (code: string) =>
    setF((p) => ({ ...p, produitsInteret: p.produitsInteret.includes(code) ? p.produitsInteret.filter((c) => c !== code) : [...p.produitsInteret, code] }));

  const enregistrer = async (malgre: boolean) => {
    setEnvoi(true); setErreurs({}); setMessage(""); if (!malgre) setConflit(null);
    const vide = (s: string) => s.trim() || null;
    try {
      const r = await api<{ id: string }>("/commercial/prospects", {
        method: "POST",
        body: JSON.stringify({
          raisonSociale: f.raisonSociale, source: f.source || null, sourceDetail: vide(f.sourceDetail), segment: vide(f.segment), ville: vide(f.ville), zone: vide(f.zone),
          adresse: vide(f.adresse), contactNom: vide(f.contactNom), contactFonction: vide(f.contactFonction), telephone: vide(f.telephone), email: vide(f.email),
          ice: vide(f.ice), rc: vide(f.rc), identifiantFiscal: vide(f.identifiantFiscal), patente: vide(f.patente), cin: vide(f.cin),
          produitsInteret: f.produitsInteret, commercialId: f.commercialId || null, entite: f.entite || null, malgreDoublonsProbables: malgre || null,
        }),
      });
      onCree(r.id);
    } catch (e) {
      const c = lireConflit(e);
      if (c && (c.fiche || c.partenaires || c.confirmable)) setConflit(c);
      else if (e instanceof ApiError && e.errors && Object.keys(e.errors).length > 0) { setErreurs(parChamp(e)); setMessage("Corrigez les champs signalés."); }
      else setMessage(texteErreur(e));
    } finally { setEnvoi(false); }
  };

  const d = options?.droits;
  return (
    <Sheet open={ouvert} onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} title="Nouveau prospect"
      description="Un nom déjà connu de PROGIX n'est jamais recréé : la fiche existante vous est proposée."
      footer={<>
        <Button variant="outline" type="button" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button type="submit" form="form-prospect" disabled={envoi || !options}>{envoi ? "Enregistrement..." : "Créer le prospect"}</Button>
      </>}>
      {!options ? <p role="status" className="text-[13px] text-secondaire">Chargement...</p> : (
        <form id="form-prospect" onSubmit={(e) => { e.preventDefault(); enregistrer(false); }} className="flex flex-col gap-4">
          {message && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{message}</div>}
          {conflit && <PanneauDoublons conflit={conflit} envoi={envoi} texteConfirmer="Créer quand même" onConfirmer={() => enregistrer(true)} />}

          <Field label="Raison sociale ou nom" required error={erreurs.raisonSociale}>
            <Input autoFocus value={f.raisonSociale} maxLength={200} aria-invalid={!!erreurs.raisonSociale} onChange={(e) => maj("raisonSociale", e.target.value)} />
          </Field>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Source" required error={erreurs.source}>
              <Select value={f.source} aria-invalid={!!erreurs.source} onChange={(e) => maj("source", e.target.value)}>
                <option value="">Choisir...</option>
                {options.sources.map((s) => <option key={s.code} value={s.code}>{s.libelle}</option>)}
              </Select>
            </Field>
            <Field label="Précision de la source" error={erreurs.sourceDetail}><Input value={f.sourceDetail} maxLength={200} placeholder="Salon, recommandation de..." onChange={(e) => maj("sourceDetail", e.target.value)} /></Field>
            <Field label="Segment" error={erreurs.segment}>
              <Select value={f.segment} onChange={(e) => maj("segment", e.target.value)}>
                <option value="">Non précisé</option>
                {options.segments.map((s) => <option key={s.code} value={s.code}>{s.libelle}</option>)}
              </Select>
            </Field>
            <Field label="Ville" error={erreurs.ville}><Input value={f.ville} maxLength={100} onChange={(e) => maj("ville", e.target.value)} /></Field>
            <Field label="Contact" error={erreurs.contactNom}><Input value={f.contactNom} maxLength={150} onChange={(e) => maj("contactNom", e.target.value)} /></Field>
            <Field label="Fonction du contact" error={erreurs.contactFonction}><Input value={f.contactFonction} maxLength={100} onChange={(e) => maj("contactFonction", e.target.value)} /></Field>
            <Field label="Téléphone" error={erreurs.telephone}><Input type="tel" value={f.telephone} maxLength={30} onChange={(e) => maj("telephone", e.target.value)} /></Field>
            <Field label="Courriel" error={erreurs.email}><Input type="email" value={f.email} maxLength={200} onChange={(e) => maj("email", e.target.value)} /></Field>
            <Field label="Zone" error={erreurs.zone}><Input value={f.zone} maxLength={100} onChange={(e) => maj("zone", e.target.value)} /></Field>
            <Field label="Adresse" error={erreurs.adresse}><Input value={f.adresse} maxLength={300} onChange={(e) => maj("adresse", e.target.value)} /></Field>
          </div>

          <div>
            <p className="mb-1.5 text-[13px] font-semibold text-secondaire">Produits d&apos;intérêt</p>
            <div className="flex flex-wrap gap-2">
              {options.produits.map((p) => (
                <label key={p.code} className={cn("flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2 text-[13px]", f.produitsInteret.includes(p.code) ? "border-marine bg-fond" : "border-bordure")}>
                  <input type="checkbox" className="h-4 w-4 accent-marine" checked={f.produitsInteret.includes(p.code)} onChange={() => basculeProduit(p.code)} />
                  {p.libelle}
                </label>
              ))}
            </div>
            {erreurs.produitsInteret && <span className="mt-1 block text-[12px] text-rouge-texte">{erreurs.produitsInteret}</span>}
          </div>

          <div>
            <button type="button" aria-expanded={legal} onClick={() => setLegal(!legal)} className="cursor-pointer text-[13px] font-semibold text-marine hover:underline">
              {legal ? "Masquer l'identité légale" : "Ajouter l'identité légale (ICE, RC, CIN...)"}
            </button>
            {legal && (
              <div className="mt-3 grid gap-4 sm:grid-cols-2">
                <Field label="ICE" error={erreurs.ice}><Input value={f.ice} inputMode="numeric" maxLength={20} placeholder="15 chiffres" onChange={(e) => maj("ice", e.target.value)} /></Field>
                <Field label="CIN (personne physique)" error={erreurs.cin}><Input value={f.cin} maxLength={20} onChange={(e) => maj("cin", e.target.value)} /></Field>
                <Field label="RC" error={erreurs.rc}><Input value={f.rc} maxLength={40} onChange={(e) => maj("rc", e.target.value)} /></Field>
                <Field label="Identifiant fiscal" error={erreurs.identifiantFiscal}><Input value={f.identifiantFiscal} maxLength={30} onChange={(e) => maj("identifiantFiscal", e.target.value)} /></Field>
                <Field label="Patente" error={erreurs.patente}><Input value={f.patente} maxLength={30} onChange={(e) => maj("patente", e.target.value)} /></Field>
              </div>
            )}
          </div>

          {d?.peutAffecter && (
            <div className="grid gap-4 sm:grid-cols-2">
              <Field label="Société" error={erreurs.entite}>
                <Select value={f.entite || options.entiteParDefaut} onChange={(e) => maj("entite", e.target.value)}>
                  {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
                </Select>
              </Field>
              <Field label="Commercial titulaire" error={erreurs.commercialId}>
                <Select value={f.commercialId} onChange={(e) => maj("commercialId", e.target.value)}>
                  <option value="">À affecter plus tard</option>
                  {options.commerciaux.filter((c) => !c.entite || c.entite === (f.entite || options.entiteParDefaut)).map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
                </Select>
              </Field>
            </div>
          )}
          {!d?.peutAffecter && <p className="text-[12px] text-attenue">Un technico-commercial garde les prospects qu&apos;il saisit ; ceux du secrétariat sont affectés ensuite par la direction commerciale.</p>}
        </form>
      )}
    </Sheet>
  );
}
