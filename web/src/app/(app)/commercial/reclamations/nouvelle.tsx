"use client";

import { useEffect, useMemo, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { PartenaireCombo } from "@/components/partenaire-combo";
import { SOCIETES, STATUTS_AFFAIRE } from "../commun/libelles";
import type { LigneAffaire } from "../affaires/types";

/** Valeur d'un choix de l'API (code et libellé). */
export type Choix = { code: string; libelle: string };

/** Options du formulaire (GET /commercial/reclamations/options). */
export type OptionsReclamation = {
  entiteParDefaut: string;
  joursVerification: number;
  delais: (Choix & { heures: number })[];
  supports: Choix[];
  origines: Choix[];
  typesTraitement: Choix[];
  produits: Choix[];
  natures: Choix[];
  services: { code: string; libelle: string; responsables: { id: string; nom: string; fonction: string; entite: string | null }[] }[];
};

/** Texte d'une durée restante ou dépassée, en heures puis en jours. */
export function texteDuree(heures: number): string {
  const h = Math.abs(heures);
  return h < 48 ? `${Math.round(h)} h` : `${Math.round(h / 24)} j`;
}

const VIDE = {
  partenaireId: null as string | null, client: "", affaireId: "", projet: "", ville: "", dateReception: "", support: "telephone", origine: "decideur", description: "",
  produits: [] as string[], natures: [] as string[], natureAutre: "", serviceCode: "", responsableId: "", delai: "h48", entite: "",
};

/** Texte d'erreur de saisie par champ, tel que l'API le renvoie. */
type Erreurs = Record<string, string>;

const premiere = (e: ApiError): Erreurs =>
  Object.fromEntries(Object.entries(e.errors ?? {}).map(([k, v]) => [k.charAt(0).toLowerCase() + k.slice(1), v[0]]));

/** Saisie d'une réclamation : identification du client, nature, puis affectation du traitement (service, responsable, délai). */
export function NouvelleReclamation({ ouvert, onFermer, onCree }: { ouvert: boolean; onFermer: () => void; onCree: (id: string) => void }) {
  const [options, setOptions] = useState<OptionsReclamation | null>(null);
  const [chargement, setChargement] = useState("");
  const [f, setF] = useState(VIDE);
  const [erreurs, setErreurs] = useState<Erreurs>({});
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState(false);
  // Affaires du client choisi (besoin du lot 14) : lues par la liste des affaires, que le périmètre limite ; sans accès aux affaires, pas de choix.
  const [affaires, setAffaires] = useState<LigneAffaire[] | null>(null);

  useEffect(() => {
    if (!f.partenaireId || !f.client.trim()) { setAffaires(null); return; }
    let vivant = true;
    const nom = f.client.trim();
    api<{ items: LigneAffaire[] }>(`/commercial/affaires?${new URLSearchParams({ q: nom })}`)
      .then((r) => { if (vivant) setAffaires(r.items.filter((a) => (a.client ?? "").trim().toLowerCase() === nom.toLowerCase())); })
      .catch(() => { if (vivant) setAffaires(null); });
    return () => { vivant = false; };
  }, [f.partenaireId, f.client]);
  const affaire = affaires?.find((a) => a.id === f.affaireId);

  useEffect(() => {
    if (!ouvert) return;
    setF(VIDE); setErreurs({}); setMessage(""); setChargement("");
    api<OptionsReclamation>("/commercial/reclamations/options")
      .then((o) => setOptions(o))
      .catch((e) => setChargement(e instanceof ApiError ? e.message : "Le formulaire n'a pas pu être chargé."));
  }, [ouvert]);

  const service = options?.services.find((s) => s.code === f.serviceCode);
  // Une affaire choisie impose sa société (règle du serveur).
  const societe = affaire?.entite || f.entite || options?.entiteParDefaut || "";
  // Un responsable limité à l'autre société ne verrait pas la réclamation : on ne le propose pas.
  const responsables = useMemo(() => (service?.responsables ?? []).filter((r) => !r.entite || r.entite === societe), [service, societe]);
  const bascule = (cle: "produits" | "natures", code: string) =>
    setF((p) => ({ ...p, [cle]: p[cle].includes(code) ? p[cle].filter((c) => c !== code) : [...p[cle], code] }));

  const enregistrer = async (e: React.FormEvent) => {
    e.preventDefault();
    setEnvoi(true); setErreurs({}); setMessage("");
    try {
      const r = await api<{ id: string }>("/commercial/reclamations", {
        method: "POST",
        body: JSON.stringify({
          partenaireId: f.partenaireId, affaireId: affaire?.id ?? null, projet: f.projet || null, ville: f.ville || null, dateReception: f.dateReception || null, support: f.support, origine: f.origine,
          description: f.description, natureProduits: f.produits, natureServices: f.natures, natureAutre: f.natureAutre || null,
          serviceCode: f.serviceCode || null, responsableId: f.responsableId || null, delai: f.delai, entite: societe || null,
        }),
      });
      onCree(r.id);
    } catch (err) {
      if (err instanceof ApiError) { setErreurs(premiere(err)); setMessage(Object.keys(err.errors ?? {}).length ? "Corrigez les champs signalés." : err.message); }
      else setMessage("L'enregistrement a échoué.");
    } finally { setEnvoi(false); }
  };

  const cases = (cle: "produits" | "natures", liste: Choix[]) => (
    <div className="flex flex-wrap gap-2">
      {liste.map((c) => (
        <label key={c.code} className={cn("flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2 text-[13px]", f[cle].includes(c.code) ? "border-marine bg-fond" : "border-bordure")}>
          <input type="checkbox" className="h-4 w-4 accent-marine" checked={f[cle].includes(c.code)} onChange={() => bascule(cle, c.code)} />
          {c.libelle}
        </label>
      ))}
    </div>
  );

  return (
    <Modal open={ouvert} onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} large title="Nouvelle réclamation"
      description="Le responsable désigné est prévenu tout de suite. Passé le délai, la réclamation est signalée au directeur commercial."
      footer={<>
        <Button variant="outline" type="button" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button type="submit" form="form-reclamation" disabled={envoi || !options}>{envoi ? "Enregistrement..." : "Enregistrer la réclamation"}</Button>
      </>}>
      {chargement ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{chargement}</div>
        : !options ? <div role="status" className="text-[13px] text-secondaire">Chargement...</div> : (
        <form id="form-reclamation" onSubmit={enregistrer} className="flex flex-col gap-5">
          {message && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{message}</div>}

          <fieldset className="grid gap-4 sm:grid-cols-2">
            <legend className="mb-3 text-[15px] font-bold">1. Identification</legend>
            <Field label="Client" required error={erreurs.ficheId} className="sm:col-span-2">
              <PartenaireCombo url="/commercial/reclamations/clients" autoFocus id={f.partenaireId} texte={f.client} invalid={!!erreurs.ficheId} placeholder="Rechercher un client"
                onChange={(id, texte) => setF((p) => ({ ...p, partenaireId: id, client: texte, affaireId: "" }))} />
            </Field>
            {affaires && affaires.length > 0 && (
              <Field label="Affaire concernée" error={erreurs.affaireId} className="sm:col-span-2">
                <Select value={f.affaireId} onChange={(e) => {
                  const a = affaires.find((x) => x.id === e.target.value);
                  // Projet et ville repris de l'affaire quand ils sont vides ; le responsable se rechoisit si la société change.
                  setF((p) => ({ ...p, affaireId: e.target.value, projet: p.projet || a?.projet || "", ville: p.ville || a?.ville || "",
                    responsableId: a && a.entite !== societe ? "" : p.responsableId }));
                }}>
                  <option value="">Aucune affaire</option>
                  {affaires.map((a) => (
                    <option key={a.id} value={a.id}>{a.code} · {a.projet}{a.ville ? ` (${a.ville})` : ""} · {STATUTS_AFFAIRE[a.statut]?.label ?? a.statut}</option>
                  ))}
                </Select>
              </Field>
            )}
            <Field label="Projet" error={erreurs.projet}><Input value={f.projet} maxLength={200} onChange={(e) => setF({ ...f, projet: e.target.value })} /></Field>
            <Field label="Ville" error={erreurs.ville}><Input value={f.ville} maxLength={100} onChange={(e) => setF({ ...f, ville: e.target.value })} /></Field>
            <Field label="Date de réception" error={erreurs.dateReception}>
              <Input type="date" value={f.dateReception} max={new Date().toISOString().slice(0, 10)} onChange={(e) => setF({ ...f, dateReception: e.target.value })} />
            </Field>
            <Field label="Société" error={erreurs.entite}>
              <Select value={societe} disabled={!!affaire} onChange={(e) => setF({ ...f, entite: e.target.value, responsableId: "" })}>
                {Object.entries(SOCIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
              </Select>
            </Field>
            <Field label="Support" required error={erreurs.support}>
              <Select value={f.support} onChange={(e) => setF({ ...f, support: e.target.value })}>{options.supports.map((s) => <option key={s.code} value={s.code}>{s.libelle}</option>)}</Select>
            </Field>
            <Field label="Origine" required error={erreurs.origine}>
              <Select value={f.origine} onChange={(e) => setF({ ...f, origine: e.target.value })}>{options.origines.map((s) => <option key={s.code} value={s.code}>{s.libelle}</option>)}</Select>
            </Field>
            <Field label="Description de la réclamation" required error={erreurs.description} className="sm:col-span-2">
              <textarea rows={4} maxLength={4000} aria-invalid={!!erreurs.description} value={f.description} onChange={(e) => setF({ ...f, description: e.target.value })}
                className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm hover:border-attenue focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15 aria-[invalid=true]:border-rouge-vif" />
            </Field>
            <div className="sm:col-span-2">
              <p className="mb-1.5 text-[13px] font-semibold text-secondaire">Nature : qualité des produits</p>
              {cases("produits", options.produits)}
            </div>
            <div className="sm:col-span-2">
              <p className="mb-1.5 text-[13px] font-semibold text-secondaire">Nature : qualité de service</p>
              {cases("natures", options.natures)}
            </div>
            <Field label="Autre nature, précisez" error={erreurs.natureAutre} className="sm:col-span-2">
              <Input value={f.natureAutre} maxLength={300} onChange={(e) => setF({ ...f, natureAutre: e.target.value })} />
            </Field>
            {erreurs.nature && <p role="alert" className="text-[12px] text-rouge-texte sm:col-span-2">{erreurs.nature}</p>}
          </fieldset>

          <fieldset className="grid gap-4 sm:grid-cols-2">
            <legend className="mb-3 text-[15px] font-bold">2. Affectation du traitement</legend>
            <Field label="Service concerné" required error={erreurs.serviceCode}>
              <Select value={f.serviceCode} aria-invalid={!!erreurs.serviceCode} onChange={(e) => setF({ ...f, serviceCode: e.target.value, responsableId: "" })}>
                <option value="">Choisir...</option>
                {options.services.map((s) => <option key={s.code} value={s.code}>{s.libelle}</option>)}
              </Select>
            </Field>
            <Field label="Responsable du traitement" required error={erreurs.responsableId}>
              <Select value={f.responsableId} disabled={!service} aria-invalid={!!erreurs.responsableId} onChange={(e) => setF({ ...f, responsableId: e.target.value })}>
                <option value="">{service ? (responsables.length ? "Choisir..." : "Aucune personne disponible") : "Choisir d'abord le service"}</option>
                {responsables.map((r) => <option key={r.id} value={r.id}>{r.nom}</option>)}
              </Select>
            </Field>
            <div className="sm:col-span-2">
              <p className="mb-1.5 text-[13px] font-semibold text-secondaire">Délai de traitement <span className="text-rouge-vif">*</span></p>
              <div role="radiogroup" aria-label="Délai de traitement" className="flex flex-wrap gap-2">
                {options.delais.map((d) => (
                  <label key={d.code} className={cn("flex h-10 min-w-28 cursor-pointer items-center justify-center rounded-lg border px-4 text-[13px] font-semibold",
                    f.delai === d.code ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white")}>
                    <input type="radio" name="delai" className="sr-only" checked={f.delai === d.code} onChange={() => setF({ ...f, delai: d.code })} />
                    {d.libelle}
                  </label>
                ))}
              </div>
              {erreurs.delai && <span className="mt-1 block text-[12px] text-rouge-texte">{erreurs.delai}</span>}
            </div>
          </fieldset>
        </form>
      )}
    </Modal>
  );
}
