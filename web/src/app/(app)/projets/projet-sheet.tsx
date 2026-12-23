"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { peut, peutEcrire, useAuth } from "@/lib/auth";
import { AIDE_CHARGE, libelleCharge, useCharge, type Charges } from "@/lib/charge";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { PartenaireCombo } from "@/components/partenaire-combo";
import { PartenaireSheet } from "../clients/partenaire-sheet";
import type { Compteur } from "../clients/types";
import { BoutonGerer, GererCommerciaux, GererTypes } from "./gestion-listes";
import type { DepuisDemande } from "../planning/types";
import type { ProjetDetail, Referentiel } from "./types";
import { POST_TENSION, useActivites } from "@/lib/activites";

type Doublon = { doublon: boolean; id?: string; code?: string; client?: string; statut?: string };

/**
 * Projet créé depuis une affaire commerciale (demande d'étude, D8) : repris de l'affaire. Client et société sont imposés, pour que le projet
 * puisse se lier à l'affaire (une affaire ne lie que les pièces de son client et de sa société).
 */
export type PreremplissageAffaire = {
  affaireCode: string; libelle: string; clientId: string; client: string; entite: string; ville: string | null; adresse: string | null; commercialId: string | null;
};

/** Ingénieurs proposés pour un rôle, du moins chargé au plus chargé, avec leur charge. */
function optionsIngenieurs(charges: Charges | null) {
  return [...(charges?.values() ?? [])]
    .sort((a, b) => a.enCours - b.enCours || (a.delaiMoyen ?? Number.MAX_VALUE) - (b.delaiMoyen ?? Number.MAX_VALUE) || a.nom.localeCompare(b.nom, "fr"))
    .map((c) => <option key={c.userId} value={c.userId}>{libelleCharge(c.nom, c)}</option>);
}

export function ProjetSheet({ projet, referentiel: referentielInitial, onReferentiel, onClose, onSaved, prerempli, depuis }: {
  projet: ProjetDetail | null; referentiel: Referentiel; onClose: () => void; onSaved: (p: ProjetDetail) => void;
  /** Nouveau projet repris d'une affaire commerciale. */
  prerempli?: PreremplissageAffaire | null;
  /** Demande du planning à transformer : elle remplit la fiche, et le projet créé lui est lié avec ses fichiers. */
  depuis?: DepuisDemande;
  /** Appelé quand les listes (types, commerciaux) ont été modifiées depuis la fiche. */
  onReferentiel?: (r: Referentiel) => void;
}) {
  const { user } = useAuth();
  const [referentiel, setReferentiel] = useState(referentielInitial);
  const [gestion, setGestion] = useState<"types" | "commerciaux" | null>(null);
  // Les listes proposées se relisent après chaque modification : un type ou un commercial ajouté est tout de suite choisissable.
  const rechargerListes = () => api<Referentiel>("/projets/referentiel").then((r) => { setReferentiel(r); onReferentiel?.(r); }).catch(() => undefined);
  const depuisAffaire = !projet && !!prerempli;
  const [libelle, setLibelle] = useState(projet?.libelle ?? prerempli?.libelle ?? depuis?.libelle ?? "");
  const [client, setClient] = useState<{ id: string | null; texte: string }>({ id: projet?.clientId ?? prerempli?.clientId ?? null, texte: projet?.client ?? prerempli?.client ?? depuis?.client ?? "" });
  const [proprio, setProprio] = useState<{ id: string | null; texte: string }>({ id: projet?.proprietaireId ?? null, texte: projet?.proprietaire ?? "" });
  // Personne d'une seule société : le projet se crée dans la sienne.
  const [entite, setEntite] = useState(projet?.entite ?? prerempli?.entite ?? user?.entite ?? (depuis ? depuis.entite ?? "" : "APT"));
  // Activités proposées (paramétrage), plus celle déjà portée par le projet si elle n'est plus proposée.
  const activites = useActivites().filter((a) => a.actif || a.code === projet?.activite);
  const [activite, setActivite] = useState(projet?.activite ?? POST_TENSION);
  // Types proposés (paramétrage), plus celui déjà porté par le projet s'il n'est plus proposé.
  const types = referentiel.types.filter((t) => t.actif !== false || t.code === projet?.typeConstruction);
  const [type, setType] = useState(projet?.typeConstruction ?? types[0]?.code ?? "");
  // Commercial de l'affaire, s'il figure dans la liste ; sinon le lien à l'affaire l'aligne (D2).
  const commercialRepris = prerempli?.commercialId ?? depuis?.commercialId;
  const [commercialId, setCommercialId] = useState(projet?.commercialId ?? (commercialRepris && referentielInitial.commerciaux.some((c) => c.id === commercialRepris) ? commercialRepris : ""));
  const [description, setDescription] = useState(projet?.description ?? depuis?.description ?? "");
  const [adresse, setAdresse] = useState(projet?.adresse ?? prerempli?.adresse ?? "");
  const [ville, setVille] = useState(projet?.ville ?? prerempli?.ville ?? depuis?.ville ?? "");
  const [dateCreation, setDateCreation] = useState(projet?.dateCreation ?? new Date().toLocaleDateString("fr-CA"));
  const [erreurs, setErreurs] = useState<Record<string, string[]>>({});
  const [message, setMessage] = useState("");
  const [doublon, setDoublon] = useState<Doublon | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const [nouveauClient, setNouveauClient] = useState<Compteur[] | null>(null);
  // Ingénieurs choisis à la création (décidé le 2026-12-14) : deux rôles distincts, devis puis pré-exécution et exécution, par qui affecte les ingénieurs.
  const affecteIngenieurs = !projet && peut(user, "etudes_affectation");
  const [chargeDevis] = useCharge(affecteIngenieurs ? "ingenieur_devis" : null);
  const [chargeExe] = useCharge(affecteIngenieurs ? "ingenieur" : null);
  const [ingenieurDevisChoisi, setIngenieurDevisId] = useState<string | null>(null);
  // Demande du planning : son premier ingénieur encore proposé l'est comme ingénieur du devis.
  const ingenieurDevisId = ingenieurDevisChoisi ?? depuis?.ingenieurs.find((i) => chargeDevis?.has(i.id))?.id ?? "";
  const [ingenieurExecutionId, setIngenieurExecutionId] = useState("");

  useEffect(() => {
    const l = libelle.trim();
    if (l.length < 3) { setDoublon(null); return; }
    const t = setTimeout(() => {
      const p = new URLSearchParams({ libelle: l });
      if (projet) p.set("sauf", projet.id);
      api<Doublon>(`/projets/doublon?${p}`).then(setDoublon).catch(() => setDoublon(null));
    }, 350);
    return () => clearTimeout(t);
  }, [libelle, projet]);

  const err = (k: string) => erreurs[k]?.[0];

  async function enregistrer() {
    setEnvoi(true); setErreurs({}); setMessage("");
    try {
      const corps = JSON.stringify({
        libelle, clientId: client.id ?? "00000000-0000-0000-0000-000000000000",
        proprietaireId: proprio.id, proprietaireLibre: proprio.id ? null : proprio.texte,
        entite, activite, typeConstruction: type, description, adresse, ville, dateCreation: dateCreation || null, commercialId: commercialId || null,
        ...(affecteIngenieurs ? { ingenieurDevisId: ingenieurDevisId || null, ingenieurExecutionId: ingenieurExecutionId || null } : {}),
      });
      onSaved(await api<ProjetDetail>(projet ? `/projets/${projet.id}` : depuis ? `/planning/${depuis.id}/projet` : "/projets", { method: projet ? "PUT" : "POST", body: corps }));
    } catch (e) {
      if (e instanceof ApiError) { setErreurs(e.errors ?? {}); setMessage(e.errors ? "Corrigez les champs signalés." : e.message); }
    } finally {
      setEnvoi(false);
    }
  }

  async function ouvrirNouveauClient() {
    setNouveauClient(await api<Compteur[]>("/partenaires/compteurs").catch(() => []));
  }

  return (
    <>
      <Sheet open onOpenChange={(o) => !o && onClose()}
        title={projet ? "Modifier le projet" : depuis ? "Transformer en projet" : "Nouveau projet"}
        description={projet ? projet.code : "Le code sera attribué à la création, avec l'année de la date de création."}
        footer={
          <>
            <Button variant="outline" onClick={onClose}>Annuler</Button>
            <Button onClick={enregistrer} disabled={envoi}>{envoi ? "Enregistrement..." : projet ? "Enregistrer" : "Créer le projet"}</Button>
          </>
        }>
        {message && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{message}</div>}
        {depuis && <p className="mb-4 rounded-lg bg-marine/5 px-4 py-3 text-[13px]">Fiche remplie d&apos;après la demande. Complétez ce qui manque : ses fichiers passeront dans l&apos;onglet Documents du projet.</p>}
        {depuisAffaire && (
          <div role="status" className="mb-4 rounded-lg bg-violet-fond px-4 py-3 text-[13px] text-violet-texte">
            Projet repris de l&apos;affaire <span className="font-display font-semibold">{prerempli!.affaireCode}</span> : il s&apos;y liera à la création.
            Le client et la société sont ceux de l&apos;affaire.
          </div>
        )}
        <div className="space-y-5">
          <Field label="Libellé du projet" required error={err("libelle")}>
            <Input value={libelle} aria-invalid={!!err("libelle")} onChange={(e) => setLibelle(e.target.value)} />
          </Field>
          {doublon?.doublon && (
            <div role="status" className="-mt-2 rounded-lg bg-orange-fond px-4 py-3 text-orange-texte">
              <div className="font-semibold">Un projet porte déjà ce nom.</div>
              <div className="text-[13px]">
                <span className="font-display">{doublon.code}</span>, {doublon.client}, {doublon.statut?.toLowerCase()}. Vous pouvez quand même {projet ? "enregistrer" : "créer ce projet"}.
              </div>
              <Link href={`/projets/${doublon.id}`} className="mt-1 inline-block text-[13px] font-semibold underline">Ouvrir le projet existant</Link>
            </div>
          )}

          <div>
            <div className="mb-1.5 flex items-center justify-between">
              <span className="text-[13px] font-semibold text-secondaire">Client<span className="text-rouge-vif"> *</span></span>
              {!depuisAffaire && <button type="button" onClick={ouvrirNouveauClient} className="cursor-pointer text-[13px] font-semibold text-marine hover:underline">Créer un client</button>}
            </div>
            <PartenaireCombo id={client.id} texte={client.texte} disabled={depuisAffaire} invalid={!!err("clientId")} placeholder="Rechercher un client"
              onChange={(id, texte) => setClient({ id, texte })} />
            {depuis?.client && !client.id && <span className="mt-1 block text-[12px] text-secondaire">Client noté sur la demande : {depuis.client}. Choisissez sa fiche dans la liste, ou créez-la.</span>}
            {err("clientId") && <span className="mt-1 block text-[12px] text-rouge-texte">{err("clientId")}</span>}
          </div>

          <div className="grid grid-cols-2 gap-4">
            <Field label="Adresse du projet" className="col-span-2">
              <Input value={adresse} onChange={(e) => setAdresse(e.target.value)} />
            </Field>
            <Field label="Ville">
              <Input value={ville} onChange={(e) => setVille(e.target.value)} />
            </Field>
            <Field label="Date de création" required error={err("dateCreation")}>
              <Input type="date" disabled={!!projet} value={dateCreation} aria-invalid={!!err("dateCreation")}
                onChange={(e) => setDateCreation(e.target.value)} />
            </Field>
          </div>

          <Field label="Propriétaire">
            <PartenaireCombo libre id={proprio.id} texte={proprio.texte} placeholder="Un client de la liste ou un nom saisi librement"
              onChange={(id, texte) => setProprio({ id, texte })} />
          </Field>

          <div>
            <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Entité émettrice<span className="text-rouge-vif"> *</span></span>
            <div className="grid grid-cols-2 gap-3">
              {referentiel.entites.filter((e) => !user?.entite || e.code === user.entite || e.code === projet?.entite || e.code === prerempli?.entite).map((e) => (
                <button key={e.code} type="button" disabled={!!projet || depuisAffaire} onClick={() => { setEntite(e.code); setErreurs((x) => ({ ...x, entite: [] })); }}
                  className={cn("cursor-pointer rounded-lg border p-3 text-left disabled:cursor-not-allowed",
                    entite === e.code ? "border-marine bg-marine/5 ring-1 ring-marine" : "border-bordure-forte", (projet || depuisAffaire) && entite !== e.code && "opacity-50")}>
                  <div className="font-semibold">{e.label}</div>
                  <div className="font-display text-[12px] text-secondaire">{e.code} · TVA 20 %</div>
                </button>
              ))}
            </div>
            {err("entite") && <span className="mt-1 block text-[12px] text-rouge-texte">{entite ? err("entite") : "Choisissez l'entité émettrice."}</span>}
            <p className="mt-1.5 text-[12px] text-attenue">
              {projet ? "L'entité émettrice ne peut plus être modifiée : elle figure dans le code du projet."
                : "Le logo, la raison sociale et les mentions légales de l'entité figureront sur tous les documents du projet."}
            </p>
          </div>

          <Field label="Activité" required error={err("activite")}>
            <Select value={activite} aria-invalid={!!err("activite")} onChange={(e) => setActivite(e.target.value)}>
              {activites.map((a) => <option key={a.code} value={a.code}>{a.libelle}{!a.actif ? " (n'est plus proposée)" : ""}</option>)}
            </Select>
            <p className="mt-1.5 text-[12px] text-attenue">
              {activite === POST_TENSION ? "Suivi des dalles en 11 étapes." : "Suivi zone par zone dans les étapes de l'activité (Paramétrage, « Activités et étapes »)."}
              {projet ? " L'activité ne change plus après la validation d'un devis." : ""}
            </p>
          </Field>

          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Type de construction" required error={err("typeConstruction")}>
              <div className="flex gap-2">
                <Select value={type} aria-invalid={!!err("typeConstruction")} onChange={(e) => setType(e.target.value)}>
                  {types.map((t) => <option key={t.code} value={t.code}>{t.label}{t.actif === false ? " (n'est plus proposé)" : ""}</option>)}
                </Select>
                {peutEcrire(user, "types_construction") && <BoutonGerer libelle="Gérer les types de construction" onClick={() => setGestion("types")} />}
              </div>
            </Field>
            <Field label="Commercial" error={err("commercialId")}>
              <div className="flex gap-2">
                <Select value={commercialId} aria-invalid={!!err("commercialId")} onChange={(e) => setCommercialId(e.target.value)}>
                  <option value="">Aucun</option>
                  {referentiel.commerciaux.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
                  {projet?.commercialId && !referentiel.commerciaux.some((c) => c.id === projet.commercialId) && <option value={projet.commercialId}>{projet.commercial} (inactif)</option>}
                </Select>
                {peutEcrire(user, "commerciaux") && <BoutonGerer libelle="Gérer les commerciaux" onClick={() => setGestion("commerciaux")} />}
              </div>
            </Field>
          </div>
          <p className="-mt-3 text-[12px] text-attenue">Types de construction et commerciaux se gèrent avec le bouton à côté du champ. Le commercial du projet est repris sur ses devis ; le forfait se règle sur la fiche du projet.</p>

          {affecteIngenieurs && chargeDevis && (
            <>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <Field label="Ingénieur du devis" error={err("ingenieurDevisId")}>
                  <Select value={ingenieurDevisId} aria-invalid={!!err("ingenieurDevisId")} onChange={(e) => setIngenieurDevisId(e.target.value)}>
                    <option value="">Plus tard</option>{optionsIngenieurs(chargeDevis)}
                  </Select>
                </Field>
                <Field label="Ingénieur d'exécution" error={err("ingenieurExecutionId")}>
                  <Select value={ingenieurExecutionId} aria-invalid={!!err("ingenieurExecutionId")} onChange={(e) => setIngenieurExecutionId(e.target.value)}>
                    <option value="">Plus tard</option>{optionsIngenieurs(chargeExe)}
                  </Select>
                </Field>
              </div>
              <p className="-mt-3 text-[12px] text-attenue">L&apos;ingénieur d&apos;exécution suit aussi la pré-exécution ; le même ingénieur peut tenir les deux. {AIDE_CHARGE}.</p>
            </>
          )}

          <Field label="Description">
            <textarea rows={4} value={description} onChange={(e) => setDescription(e.target.value)}
              className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
          </Field>
        </div>
      </Sheet>
      {gestion === "types" && <GererTypes onClose={() => setGestion(null)} onChange={rechargerListes} />}
      {gestion === "commerciaux" && <GererCommerciaux onClose={() => setGestion(null)} onChange={rechargerListes} />}
      {nouveauClient && (
        <PartenaireSheet id={null} ecriture types={nouveauClient} onClose={() => setNouveauClient(null)}
          onSaved={(p) => { setNouveauClient(null); if (p) setClient({ id: p.id, texte: p.nom }); }} />
      )}
    </>
  );
}
