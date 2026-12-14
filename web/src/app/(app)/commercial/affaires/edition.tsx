"use client";

import { useEffect, useRef, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { peut, useAuth } from "@/lib/auth";
import { cn, filtrerDecimal, lireNombre } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { SOCIETES } from "../commun/libelles";
import type { Coordonnee } from "../commun/types";
import { texteErreur } from "../parametres/utilitaires";
import type { DetailAffaire, OptionsAffaires, ReferentielsAffaires } from "./types";

type Erreurs = Record<string, string>;
const parChamp = (e: ApiError): Erreurs => Object.fromEntries(Object.entries(e.errors ?? {}).map(([k, v]) => [k.charAt(0).toLowerCase() + k.slice(1), v[0]]));

/** Nombre affiché dans un champ : 1234,5. */
const versTexte = (n: number | null | undefined) => (n === null || n === undefined ? "" : String(n).replace(".", ","));

/** Liste déroulante sous un champ de recherche (clients, prescripteurs). */
function Propositions<T extends { cle: string }>({ items, rendu, onChoix }: { items: T[]; rendu: (i: T) => React.ReactNode; onChoix: (i: T) => void }) {
  if (items.length === 0) return null;
  return (
    <ul className="absolute z-20 mt-1 max-h-64 w-full overflow-y-auto rounded-lg border border-bordure-forte bg-white py-1 shadow-lg">
      {items.map((i) => (
        <li key={i.cle}>
          <button type="button" onMouseDown={(e) => { e.preventDefault(); onChoix(i); }}
            className="flex w-full cursor-pointer items-center justify-between gap-3 px-3 py-2 text-left hover:bg-fond">{rendu(i)}</button>
        </li>
      ))}
    </ul>
  );
}

/** Ferme une liste de propositions au clic en dehors. */
function useClicDehors(onDehors: () => void) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const clic = (e: MouseEvent) => { if (!ref.current?.contains(e.target as Node)) onDehors(); };
    document.addEventListener("mousedown", clic);
    return () => document.removeEventListener("mousedown", clic);
  }, [onDehors]);
  return ref;
}

export type ClientChoisi = { ficheId: string | null; partenaireId: string | null; texte: string };
type PropositionClient = { cle: string; ficheId: string | null; partenaireId: string | null; nom: string; ville: string | null; statut: string };

/**
 * Choix du client d'une affaire : un prospect (fiche commerciale) ou un client de PROGIX (sa fiche s'ouvre à la première affaire).
 * Le technico-commercial ne voit que son portefeuille ; le serveur refuse un client suivi par un autre commercial.
 */
export function ClientCombo({ valeur, onChange, invalid, autoFocus }: { valeur: ClientChoisi; onChange: (v: ClientChoisi) => void; invalid?: boolean; autoFocus?: boolean }) {
  const { user } = useAuth();
  const [ouvert, setOuvert] = useState(false);
  const [items, setItems] = useState<PropositionClient[]>([]);
  const ref = useClicDehors(() => setOuvert(false));
  const choisi = !!(valeur.ficheId || valeur.partenaireId);
  const prospects = peut(user, "com_prospects");
  const clients = peut(user, "com_tiers");

  useEffect(() => {
    if (!ouvert || choisi) return;
    const t = setTimeout(async () => {
      const p = new URLSearchParams({ taille: "8" });
      if (valeur.texte.trim()) p.set("q", valeur.texte.trim());
      type P = { items: { id: string; partenaireId: string | null; raisonSociale: string; ville: string | null; statut: string }[] };
      type C = { items: { partenaireId: string | null; ficheId: string | null; nom: string; ville: string | null; statut: string }[] };
      const [rp, rc] = await Promise.all([
        prospects ? api<P>(`/commercial/prospects?${p}`).catch(() => null) : null,
        clients ? api<C>(`/commercial/clients?${p}`).catch(() => null) : null,
      ]);
      const liste: PropositionClient[] = [
        ...(rp?.items ?? []).map((x) => ({ cle: `f-${x.id}`, ficheId: x.id, partenaireId: x.partenaireId, nom: x.raisonSociale, ville: x.ville, statut: x.statut })),
        ...(rc?.items ?? []).map((x) => ({ cle: x.ficheId ? `f-${x.ficheId}` : `p-${x.partenaireId}`, ficheId: x.ficheId, partenaireId: x.partenaireId, nom: x.nom, ville: x.ville, statut: x.statut })),
      ];
      setItems(liste.filter((x, i) => liste.findIndex((y) => y.cle === x.cle) === i).slice(0, 12));
    }, 200);
    return () => clearTimeout(t);
  }, [valeur.texte, ouvert, choisi, prospects, clients]);

  return (
    <div ref={ref} className="relative">
      <Input value={valeur.texte} aria-invalid={invalid} placeholder="Rechercher un prospect ou un client" autoComplete="off" autoFocus={autoFocus}
        onFocus={() => setOuvert(true)}
        onChange={(e) => { onChange({ ficheId: null, partenaireId: null, texte: e.target.value }); setOuvert(true); }}
        onBlur={() => { if (!choisi) onChange({ ficheId: null, partenaireId: null, texte: "" }); }} />
      {ouvert && !choisi && (
        <Propositions items={items} onChoix={(i) => { onChange({ ficheId: i.ficheId, partenaireId: i.ficheId ? null : i.partenaireId, texte: i.nom }); setOuvert(false); }}
          rendu={(i) => <>
            <span className="truncate"><span className="font-semibold">{i.nom}</span>{i.ville && <span className="text-secondaire"> · {i.ville}</span>}</span>
            <span className="shrink-0 text-[12px] text-attenue">{i.statut === "prospect" ? "Prospect" : "Client"}</span>
          </>} />
      )}
    </div>
  );
}

const TYPES_PRESCRIPTEUR: Record<string, string> = { maitre_ouvrage: "Maître d'ouvrage", architecte: "Architecte", bet: "Bureau d'études", bct: "Bureau de contrôle" };

/** Prescripteur cité dans l'affaire : tout partenaire (décision D12), cherché par son nom. */
function PrescripteurCombo({ id, texte, onChange, invalid }: { id: string | null; texte: string; onChange: (id: string | null, texte: string) => void; invalid?: boolean }) {
  const [ouvert, setOuvert] = useState(false);
  const [items, setItems] = useState<{ cle: string; id: string; nom: string; type: string | null; ville: string | null }[]>([]);
  const ref = useClicDehors(() => setOuvert(false));

  useEffect(() => {
    if (!ouvert || id) return;
    const t = setTimeout(() => {
      const p = new URLSearchParams();
      if (texte.trim()) p.set("q", texte.trim());
      api<{ items: { id: string; nom: string; type: string | null; ville: string | null }[] }>(`/commercial/prescripteurs?${p}`)
        .then((r) => setItems(r.items.slice(0, 10).map((x) => ({ ...x, cle: x.id })))).catch(() => setItems([]));
    }, 200);
    return () => clearTimeout(t);
  }, [texte, ouvert, id]);

  return (
    <div ref={ref} className="relative">
      <Input value={texte} aria-invalid={invalid} placeholder="Non renseigné" autoComplete="off"
        onFocus={() => setOuvert(true)}
        onChange={(e) => { onChange(null, e.target.value); setOuvert(true); }}
        onBlur={() => { if (!id) onChange(null, ""); }} />
      {ouvert && !id && (
        <Propositions items={items} onChoix={(i) => { onChange(i.id, i.nom); setOuvert(false); }}
          rendu={(i) => <>
            <span className="truncate"><span className="font-semibold">{i.nom}</span>{i.ville && <span className="text-secondaire"> · {i.ville}</span>}</span>
            <span className="shrink-0 text-[12px] text-attenue">{i.type ? TYPES_PRESCRIPTEUR[i.type] ?? i.type.replace(/_/g, " ") : ""}</span>
          </>} />
      )}
    </div>
  );
}

/** Champ d'une coordonnée du décideur : une valeur masquée ne s'affiche ni ne se remplace ; vide, elle peut se compléter. */
function ChampCoordonnee({ label, c, valeur, onChange, type, error }: {
  label: string; c: Coordonnee | null; valeur: string; onChange: (v: string) => void; type: string; error?: string;
}) {
  const masquee = !!c?.masquee;
  return (
    <Field label={label} error={error}>
      <Input type={type} value={masquee ? "" : valeur} disabled={masquee} placeholder={masquee ? "Masqué" : undefined} maxLength={type === "email" ? 200 : 40}
        aria-invalid={!!error} onChange={(e) => onChange(e.target.value)} />
    </Field>
  );
}

type Prescr = { id: string | null; texte: string };

/**
 * Création ou modification d'une affaire : client (à la création), société et commercial (direction), projet, source, montants, dates,
 * produits, prescripteurs et décideur. Après le lien d'un projet, le projet fait foi pour ville, surface et intervenants ; l'affaire garde sa saisie.
 */
export function EditionAffaire({ detail, options, referentiels, onFermer, onEnregistre }: {
  detail: DetailAffaire | null; options: OptionsAffaires | null; referentiels: ReferentielsAffaires | null;
  onFermer: () => void; onEnregistre: (id: string) => void;
}) {
  const { user } = useAuth();
  const a = detail?.affaire;
  const nom = (p: { id: string; nom: string | null } | null): Prescr => ({ id: p?.id ?? null, texte: p?.nom ?? "" });
  const [client, setClient] = useState<ClientChoisi>({ ficheId: null, partenaireId: null, texte: "" });
  const [entite, setEntite] = useState("");
  const [commercialId, setCommercialId] = useState(a?.commercialId ?? "");
  const [f, setF] = useState({
    projet: a?.projet ?? "", typeProjet: a?.typeProjet ?? "", ville: a?.ville ?? "", adresse: a?.adresse ?? "",
    surface: versTexte(a?.surface), caEstime: versTexte(a?.caEstime), source: a?.source ?? "",
    dateAppelOffre: a?.dateAppelOffre ?? "", dateDebutLivraison: a?.dateDebutLivraison ?? "", observationsMarche: a?.observationsMarche ?? "",
    decideurNom: a?.decideurNom ?? "", decideurFonction: a?.decideurFonction ?? "",
    decideurTelephone: a?.decideurTelephone.valeur ?? "", decideurEmail: a?.decideurEmail.valeur ?? "",
  });
  const [produits, setProduits] = useState<string[]>(a?.produits ?? []);
  const [mo, setMo] = useState<Prescr>(nom(detail?.prescripteurs.maitreOuvrage ?? null));
  const [archi, setArchi] = useState<Prescr>(nom(detail?.prescripteurs.architecte ?? null));
  const [bet, setBet] = useState<Prescr>(nom(detail?.prescripteurs.bet ?? null));
  const [bct, setBct] = useState<Prescr>(nom(detail?.prescripteurs.bct ?? null));
  const [erreurs, setErreurs] = useState<Erreurs>({});
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);

  const listes = referentiels?.listes;
  const sources = (listes?.source ?? []).filter((s) => s.actif || s.code === a?.source);
  const listeProduits = (listes?.produit ?? []).filter((p) => p.actif || a?.produits.includes(p.code));
  // Source par défaut : la première proposée.
  useEffect(() => { if (!a && !f.source && sources[0]) setF((p) => ({ ...p, source: sources[0].code })); }, [a, f.source, sources]);

  const maj = (champ: keyof typeof f, valeur: string) => setF((p) => ({ ...p, [champ]: valeur }));
  const basculeProduit = (code: string) => setProduits((p) => (p.includes(code) ? p.filter((c) => c !== code) : [...p, code]));
  const commerciaux = options?.commerciaux ?? [];
  const choixCommercial = a ? detail!.droits.peutChangerCommercial && commerciaux.length > 0 : commerciaux.length > 0;

  const enregistrer = async (e: React.FormEvent) => {
    e.preventDefault();
    setEnvoi(true); setErreurs({}); setMessage("");
    const vide = (s: string) => s.trim() || null;
    const nombre = (s: string) => (s.trim() ? lireNombre(s) : null);
    const corps = {
      ficheId: a ? null : client.ficheId, partenaireId: a ? null : client.partenaireId, entite: a ? null : entite || null,
      commercialId: commercialId || null, projet: f.projet, typeProjet: vide(f.typeProjet), ville: vide(f.ville), adresse: vide(f.adresse),
      surface: nombre(f.surface), caEstime: nombre(f.caEstime), produits, source: f.source || null,
      dateAppelOffre: f.dateAppelOffre || null, dateDebutLivraison: f.dateDebutLivraison || null, observationsMarche: vide(f.observationsMarche),
      maitreOuvrageId: mo.id, architecteId: archi.id, betId: bet.id, bctId: bct.id, decideurNom: vide(f.decideurNom), decideurFonction: vide(f.decideurFonction),
      // Une coordonnée masquée n'est jamais envoyée : le serveur garde la valeur existante.
      decideurTelephone: a?.decideurTelephone.masquee ? null : vide(f.decideurTelephone),
      decideurEmail: a?.decideurEmail.masquee ? null : vide(f.decideurEmail),
    };
    try {
      if (a) { await api(`/commercial/affaires/${a.id}`, { method: "PUT", body: JSON.stringify(corps) }); onEnregistre(a.id); }
      else { const r = await api<{ id: string }>("/commercial/affaires", { method: "POST", body: JSON.stringify(corps) }); onEnregistre(r.id); }
    } catch (err) {
      if (err instanceof ApiError && err.errors && Object.keys(err.errors).length > 0) { setErreurs(parChamp(err)); setMessage("Corrigez les champs signalés."); }
      else setMessage(texteErreur(err));
    } finally { setEnvoi(false); }
  };

  return (
    <Sheet open onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} title={a ? `Modifier l'affaire ${a.code}` : "Nouvelle affaire"}
      description={a ? detail!.fiche.raisonSociale : "Le numéro est attribué à l'enregistrement, par société et par an."}
      footer={<>
        <Button variant="outline" type="button" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button type="submit" form="form-affaire" disabled={envoi || !referentiels}>{envoi ? "Enregistrement..." : a ? "Enregistrer" : "Créer l'affaire"}</Button>
      </>}>
      {!referentiels ? <p role="status" className="text-[13px] text-secondaire">Chargement...</p> : (
        <form id="form-affaire" onSubmit={enregistrer} className="flex flex-col gap-5">
          {message && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{message}</div>}

          <fieldset className="grid gap-4 sm:grid-cols-2">
            <legend className="mb-3 text-[15px] font-bold">Projet</legend>
            <Field label="Nom du projet" required error={erreurs.projet} className="sm:col-span-2">
              <Input autoFocus={!!a} value={f.projet} maxLength={200} placeholder="Ex. Immeuble R+5" aria-invalid={!!erreurs.projet} onChange={(e) => maj("projet", e.target.value)} />
            </Field>
            {!a && (
              <Field label="Client ou prospect" required error={erreurs.ficheId ?? erreurs.partenaireId} className="sm:col-span-2">
                <ClientCombo valeur={client} onChange={setClient} invalid={!!erreurs.ficheId} />
              </Field>
            )}
            {!a && !user?.entite && (
              <Field label="Société" error={erreurs.entite}>
                <Select value={entite} onChange={(e) => setEntite(e.target.value)}>
                  <option value="">Celle de mon compte</option>
                  {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
                </Select>
              </Field>
            )}
            {choixCommercial && (
              <Field label="Commercial" error={erreurs.commercialId}>
                <Select value={commercialId} onChange={(e) => setCommercialId(e.target.value)}>
                  {!a && <option value="">Titulaire du client, sinon moi</option>}
                  {commerciaux.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
                  {a && !commerciaux.some((c) => c.id === a.commercialId) && <option value={a.commercialId}>{a.commercialNom}</option>}
                </Select>
              </Field>
            )}
            <Field label="Source" required error={erreurs.source}>
              <Select value={f.source} aria-invalid={!!erreurs.source} onChange={(e) => maj("source", e.target.value)}>
                <option value="">Choisir...</option>
                {sources.map((s) => <option key={s.code} value={s.code}>{s.libelle}</option>)}
              </Select>
            </Field>
            <Field label="Type de projet" error={erreurs.typeProjet}>
              <Input value={f.typeProjet} maxLength={100} placeholder="Habitat, industriel, équipement public..." onChange={(e) => maj("typeProjet", e.target.value)} />
            </Field>
            <Field label="Ville" error={erreurs.ville}><Input value={f.ville} maxLength={100} onChange={(e) => maj("ville", e.target.value)} /></Field>
            <Field label="Adresse du projet" error={erreurs.adresse}><Input value={f.adresse} maxLength={300} onChange={(e) => maj("adresse", e.target.value)} /></Field>
            <Field label="Surface (m²)" error={erreurs.surface}>
              <Input inputMode="decimal" value={f.surface} onChange={(e) => maj("surface", filtrerDecimal(e.target.value, true))} />
            </Field>
            <Field label="CA estimé HT (DH)" error={erreurs.caEstime}>
              <Input inputMode="decimal" value={f.caEstime} onChange={(e) => maj("caEstime", filtrerDecimal(e.target.value, true))} />
            </Field>
            <Field label="Date de l'appel d'offres" error={erreurs.dateAppelOffre}>
              <Input type="date" value={f.dateAppelOffre} onChange={(e) => maj("dateAppelOffre", e.target.value)} />
            </Field>
            <Field label="Début de livraison souhaité" error={erreurs.dateDebutLivraison}>
              <Input type="date" value={f.dateDebutLivraison} onChange={(e) => maj("dateDebutLivraison", e.target.value)} />
            </Field>
            <div className="sm:col-span-2">
              <p className="mb-1.5 text-[13px] font-semibold text-secondaire">Produits à proposer</p>
              <div className="flex flex-wrap gap-2">
                {listeProduits.map((p) => (
                  <label key={p.code} className={cn("flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2 text-[13px]", produits.includes(p.code) ? "border-marine bg-fond" : "border-bordure")}>
                    <input type="checkbox" className="h-4 w-4 accent-marine" checked={produits.includes(p.code)} onChange={() => basculeProduit(p.code)} />
                    {p.libelle}
                  </label>
                ))}
              </div>
              {erreurs.produits && <span className="mt-1 block text-[12px] text-rouge-texte">{erreurs.produits}</span>}
            </div>
          </fieldset>

          <fieldset className="grid gap-4 sm:grid-cols-2">
            <legend className="mb-3 text-[15px] font-bold">Prescripteurs et décideur</legend>
            <Field label="Maître d'ouvrage" error={erreurs.maitreOuvrageId}><PrescripteurCombo id={mo.id} texte={mo.texte} invalid={!!erreurs.maitreOuvrageId} onChange={(id, texte) => setMo({ id, texte })} /></Field>
            <Field label="Architecte" error={erreurs.architecteId}><PrescripteurCombo id={archi.id} texte={archi.texte} invalid={!!erreurs.architecteId} onChange={(id, texte) => setArchi({ id, texte })} /></Field>
            <Field label="Bureau d'études (BET)" error={erreurs.betId}><PrescripteurCombo id={bet.id} texte={bet.texte} invalid={!!erreurs.betId} onChange={(id, texte) => setBet({ id, texte })} /></Field>
            <Field label="Bureau de contrôle" error={erreurs.bctId}><PrescripteurCombo id={bct.id} texte={bct.texte} invalid={!!erreurs.bctId} onChange={(id, texte) => setBct({ id, texte })} /></Field>
            <p className="-mt-2 text-[12px] text-attenue sm:col-span-2">Les prescripteurs se créent dans le portefeuille, onglet Prescripteurs.</p>
            <Field label="Décideur" error={erreurs.decideurNom}><Input value={f.decideurNom} maxLength={150} onChange={(e) => maj("decideurNom", e.target.value)} /></Field>
            <Field label="Fonction du décideur" error={erreurs.decideurFonction}><Input value={f.decideurFonction} maxLength={100} onChange={(e) => maj("decideurFonction", e.target.value)} /></Field>
            <ChampCoordonnee label="Téléphone du décideur" type="tel" c={a?.decideurTelephone ?? null} valeur={f.decideurTelephone} error={erreurs.decideurTelephone}
              onChange={(v) => maj("decideurTelephone", v)} />
            <ChampCoordonnee label="Courriel du décideur" type="email" c={a?.decideurEmail ?? null} valeur={f.decideurEmail} error={erreurs.decideurEmail}
              onChange={(v) => maj("decideurEmail", v)} />
            <Field label="Observations sur le marché" error={erreurs.observationsMarche} className="sm:col-span-2">
              <textarea rows={3} maxLength={2000} value={f.observationsMarche} onChange={(e) => maj("observationsMarche", e.target.value)}
                className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
            </Field>
          </fieldset>
        </form>
      )}
    </Sheet>
  );
}
