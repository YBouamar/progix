"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { useParams, useRouter, useSearchParams } from "next/navigation";
import { ArrowLeft, Check, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useActivites } from "@/lib/activites";
import { AIDE_CHARGE, libelleCharge, trierParCharge, useCharge } from "@/lib/charge";
import { cn, formatDate, formatDateHeure, formatDH, formatNombre, formatSurface } from "@/lib/utils";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { BadgeEntite } from "@/components/badge-entite";
import { BadgeActivite } from "@/components/badge-activite";
import { Documents } from "@/components/documents";
import { BASES, STATUTS, jours, type Demande, type Estimation } from "../types";

type Detail = {
  demande: Demande; note: string | null; ficheStatut: string | null; rattache: boolean; creeParNom: string;
  affaire: { id: string; code: string; projet: string } | null;
  estimation: Estimation;
  decision: {
    decideLe: string | null; decideParNom: string | null; motif: string | null; activiteProjet: string | null; ingenieurDevis: string | null; ingenieurExecution: string | null;
    projetId: string | null; projetCode: string | null; devisId: string | null; devisNumero: string | null;
  };
  droits: { decider: boolean; plans: boolean };
};
type Personne = { id: string; nom: string };
type Doublon = { id: string; nom: string; type: string; ville: string | null; motif: string };

function Ligne({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="flex justify-between gap-4 border-b border-bordure py-2 text-[13px] last:border-0">
      <span className="text-secondaire">{label}</span><span className="text-right font-semibold">{children}</span>
    </div>
  );
}

/** Décision du chef de projet : ingénieurs (avec leur charge), activité du projet, ou annulation motivée. */
function Decision({ d, recharger }: { d: Detail; recharger: () => Promise<void> }) {
  const [ingenieurs, setIngenieurs] = useState<Personne[]>([]);
  const [chargeDevis] = useCharge("ingenieur_devis");
  const [chargeExe] = useCharge("ingenieur");
  const [ingDevis, setIngDevis] = useState("");
  const [ingExe, setIngExe] = useState("");
  const [limite, setLimite] = useState("");
  const [activite, setActivite] = useState(d.demande.activites[0]?.code ?? "");
  const [annulation, setAnnulation] = useState(false);
  const [motif, setMotif] = useState("");
  const [doublons, setDoublons] = useState<Doublon[] | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);

  useEffect(() => { api<{ ingenieurs: Personne[] }>("/commercial/demandes-devis/options").then((o) => setIngenieurs(o.ingenieurs)).catch(() => undefined); }, []);

  async function valider(partenaireId?: string, malgreDoublons?: boolean) {
    setErreur(""); setEnvoi(true);
    try {
      await api(`/commercial/demandes-devis/${d.demande.id}/valider`, {
        method: "POST", body: JSON.stringify({ ingenieurDevisId: ingDevis || null, ingenieurExecutionId: ingExe || null, dateLimite: limite || null, activite, partenaireId: partenaireId ?? null, malgreDoublons: !!malgreDoublons }),
      });
      setDoublons(null);
      await recharger();
    } catch (e) {
      const corps = e instanceof ApiError ? (e.data as { doublons?: Doublon[] } | undefined) : undefined;
      if (corps?.doublons?.length) setDoublons(corps.doublons);
      setErreur(e instanceof ApiError ? (e.errors ? Object.values(e.errors)[0][0] : e.message) : "La validation a échoué.");
    } finally { setEnvoi(false); }
  }

  async function annuler() {
    setErreur(""); setEnvoi(true);
    try {
      await api(`/commercial/demandes-devis/${d.demande.id}/annuler`, { method: "POST", body: JSON.stringify({ motif }) });
      await recharger();
    } catch (e) { setErreur(e instanceof ApiError ? (e.errors ? Object.values(e.errors)[0][0] : e.message) : "L'annulation a échoué."); }
    finally { setEnvoi(false); }
  }

  const options = (charges: typeof chargeDevis) => trierParCharge(ingenieurs, charges).map((p) => <option key={p.id} value={p.id}>{libelleCharge(p.nom, charges?.get(p.id))}</option>);
  return (
    <section className="rounded-xl border-2 border-marine/30 bg-white p-5 sm:p-6">
      <h2 className="text-[15px] font-bold">Décision</h2>
      {!annulation ? (
        <>
          <p className="mt-1 text-[13px] text-secondaire">
            La validation crée le projet {d.rattache ? "" : "(le prospect devient un client de PROGIX) "}avec une zone de {formatSurface(d.demande.surface)}, affecte les ingénieurs
            lancés aujourd&apos;hui, ouvre un devis brouillon et reprend les plans dans les documents du projet.
          </p>
          <div className="mt-4 grid gap-4 md:grid-cols-2">
            <Field label="Ingénieur du devis" required>
              <Select value={ingDevis} onChange={(e) => setIngDevis(e.target.value)}><option value="">Choisir</option>{options(chargeDevis)}</Select>
            </Field>
            <Field label="Ingénieur d'exécution">
              <Select value={ingExe} onChange={(e) => setIngExe(e.target.value)}><option value="">Plus tard</option>{options(chargeExe)}</Select>
            </Field>
            <Field label="Date limite d'envoi au client"><Input type="date" value={limite} onChange={(e) => setLimite(e.target.value)} /></Field>
            {d.demande.activites.length > 1 && (
              <Field label="Activité du projet">
                <Select value={activite} onChange={(e) => setActivite(e.target.value)}>{d.demande.activites.map((a) => <option key={a.code} value={a.code}>{a.libelle}</option>)}</Select>
              </Field>
            )}
          </div>
          <p className="mt-2 text-[12px] text-attenue">{AIDE_CHARGE}. Le même ingénieur peut tenir les deux rôles. La date limite, facultative, se suit et se change dans le planning.</p>
          {limite && limite < d.demande.creeLe.slice(0, 10) && <p role="status" className="mt-2 text-[13px] text-orange-texte">Cette date précède la demande ({formatDate(d.demande.creeLe)}). Vous pouvez quand même valider.</p>}
          {doublons && (
            <div className="mt-4 rounded-lg border border-orange-texte/30 bg-orange-fond px-4 py-3 text-[13px]">
              <p className="font-semibold text-orange-texte">Ce prospect ressemble à un client ou partenaire existant : rattachez-le, ou confirmez la création.</p>
              <ul className="mt-2 space-y-1.5">
                {doublons.map((x) => (
                  <li key={x.id} className="flex flex-wrap items-center justify-between gap-2">
                    <span>{x.nom}{x.ville && ` · ${x.ville}`} <span className="text-secondaire">({x.motif})</span></span>
                    <Button size="sm" variant="outline" disabled={envoi} onClick={() => valider(x.id)}>Rattacher et valider</Button>
                  </li>
                ))}
              </ul>
              <Button size="sm" variant="ghost" className="mt-2" disabled={envoi} onClick={() => valider(undefined, true)}>Créer un nouveau client malgré tout</Button>
            </div>
          )}
          {erreur && !doublons && <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-2 text-[13px] text-rouge-texte">{erreur}</div>}
          <div className="mt-5 flex flex-wrap gap-2">
            <Button disabled={envoi || !ingDevis} onClick={() => valider()}><Check className="h-4 w-4" aria-hidden />Valider la demande</Button>
            <Button variant="outline" disabled={envoi} onClick={() => { setAnnulation(true); setErreur(""); }}><X className="h-4 w-4" aria-hidden />Annuler la demande</Button>
          </div>
        </>
      ) : (
        <>
          <Field label="Motif de l'annulation" required className="mt-3">
            <textarea value={motif} onChange={(e) => setMotif(e.target.value)} rows={3} maxLength={1000} autoFocus
              className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15" />
          </Field>
          <p className="mt-1 text-[12px] text-attenue">Le commercial est averti avec ce motif.</p>
          {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-2 text-[13px] text-rouge-texte">{erreur}</div>}
          <div className="mt-4 flex flex-wrap gap-2">
            <Button variant="danger" disabled={envoi || !motif.trim()} onClick={annuler}>Confirmer l&apos;annulation</Button>
            <Button variant="ghost" disabled={envoi} onClick={() => setAnnulation(false)}>Revenir</Button>
          </div>
        </>
      )}
    </section>
  );
}

function Fiche() {
  const { id } = useParams<{ id: string }>();
  const router = useRouter();
  const plansIncomplets = useSearchParams().get("plans") === "incomplets";
  const activites = useActivites();
  const [d, setD] = useState<Detail | null>(null);
  const [erreur, setErreur] = useState("");
  const charger = useCallback(async () => {
    try { setD(await api<Detail>(`/commercial/demandes-devis/${id}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? (e.status === 404 ? "Cette demande de devis n'existe pas ou ne vous est pas visible." : e.message) : "Chargement impossible."); }
  }, [id]);
  useEffect(() => { charger(); }, [charger]);

  if (!d) return erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div> : <AttenteFiche />;
  const x = d.demande;
  const s = STATUTS[x.statut];
  return (
    <div>
      <button type="button" onClick={() => router.push("/demandes-devis")} className="mb-3 inline-flex cursor-pointer items-center gap-1.5 text-[13px] font-semibold text-marine hover:underline">
        <ArrowLeft className="h-4 w-4" aria-hidden />Demandes de devis
      </button>
      <div className="flex flex-wrap items-center gap-2">
        <h1 className="font-display text-2xl font-bold">{x.code}</h1>
        <BadgeEntite entite={x.entite} long />
        <Badge plein={x.statut !== "en_attente"} ton={s.ton}>{s.label}</Badge>
        {x.enRetard && <Badge ton="rouge">En retard · depuis {x.joursAttente} j</Badge>}
      </div>
      <p className="mt-1 text-[15px] font-semibold">{x.client} <span className="font-normal text-secondaire">· {x.libelle}</span></p>
      {plansIncomplets && <div role="alert" className="mt-3 rounded-lg bg-orange-fond px-4 py-2 text-[13px] text-orange-texte">La demande est envoyée, mais un plan n&apos;a pas pu être déposé : ajoutez-le ci-dessous.</div>}

      <div className="mt-5 grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_380px]">
        <div className="space-y-5">
          {d.droits.decider && <Decision d={d} recharger={charger} />}
          {x.statut !== "en_attente" && (
            <section className={cn("rounded-xl border bg-white p-5 sm:p-6", x.statut === "validee" ? "border-vert-texte/30" : "border-bordure")}>
              <h2 className="text-[15px] font-bold">{x.statut === "validee" ? "Validée" : "Annulée"} le {formatDateHeure(d.decision.decideLe)} par {d.decision.decideParNom}</h2>
              <p className="mt-1 text-[13px] text-secondaire">Réponse en {jours(x.delaiReponseJours)}.</p>
              {x.statut === "annulee" ? <p className="mt-3 text-[13px]"><span className="font-semibold">Motif : </span>{d.decision.motif}</p> : (
                <div className="mt-3">
                  <Ligne label="Projet">{d.decision.projetId ? <Link className="text-marine hover:underline" href={`/projets/${d.decision.projetId}`}>{d.decision.projetCode}</Link> : "-"}</Ligne>
                  <Ligne label="Devis brouillon">{d.decision.devisId ? <Link className="text-marine hover:underline" href={`/devis/${d.decision.devisId}`}>{d.decision.devisNumero}</Link> : "-"}</Ligne>
                  <Ligne label="Ingénieur du devis">{d.decision.ingenieurDevis ?? "-"}</Ligne>
                  <Ligne label="Ingénieur d'exécution">{d.decision.ingenieurExecution ?? "À affecter"}</Ligne>
                </div>
              )}
            </section>
          )}

          <section className="rounded-xl border border-bordure bg-white p-5 sm:p-6">
            <h2 className="text-[15px] font-bold">Besoin du client</h2>
            <div className="mt-3">
              <Ligne label="Client">{x.client} <span className="font-normal text-secondaire">({d.ficheStatut === "client" ? "client" : "prospect"})</span></Ligne>
              <Ligne label="Type de construction">{x.typeLibelle}</Ligne>
              <Ligne label="Surface estimée">{formatSurface(x.surface)}</Ligne>
              <Ligne label="Prestations"><span className="inline-flex flex-wrap justify-end gap-1">{x.activites.map((a) => <BadgeActivite key={a.code} code={a.code} activites={activites} />)}</span></Ligne>
              {x.ville && <Ligne label="Ville">{x.ville}</Ligne>}
              <Ligne label="Affaire">{d.affaire ? <Link className="text-marine hover:underline" href={`/commercial/affaires/${d.affaire.id}`}>{d.affaire.code} · {d.affaire.projet}</Link> : "Aucune"}</Ligne>
              <Ligne label="Commercial">{x.commercialNom}</Ligne>
              <Ligne label="Demandée le">{formatDate(x.creeLe)}{d.creeParNom !== x.commercialNom ? ` par ${d.creeParNom}` : ""}</Ligne>
            </div>
            {d.note && <p className="mt-4 whitespace-pre-line rounded-lg bg-fond px-4 py-3 text-[13px]">{d.note}</p>}
          </section>

          <Documents contexte="commercial_demande_devis" cibleId={x.id} lectureSeule={!d.droits.plans} titre="Plans du client"
            aide="Copiés dans les documents du projet à la validation." />
        </div>

        <aside className="rounded-xl border border-bordure bg-white p-5 xl:sticky xl:top-4">
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-[15px] font-bold">Estimation</h2>
            <span className="rounded-full bg-orange-fond px-2 py-0.5 text-[11px] font-bold uppercase tracking-wide text-orange-texte">Indicatif</span>
          </div>
          {d.estimation.disponible ? (
            <div className="mt-3">
              <div className="font-display text-3xl font-bold">{formatDH(d.estimation.montantHT!)}</div>
              <div className="text-[13px] text-secondaire">HT · {formatDH(d.estimation.montantTTC!)} TTC</div>
              <div className="mt-1 text-[12px] text-attenue">Sur {d.estimation.devis} devis validé{d.estimation.devis > 1 ? "s" : ""} des 12 mois précédant la demande</div>
            </div>
          ) : <p className="mt-3 font-display text-lg font-bold text-secondaire">Pas assez d&apos;historique</p>}
          <ul className="mt-4 space-y-2 border-t border-bordure pt-3">
            {d.estimation.activites.map((a) => (
              <li key={a.activite} className="text-[13px]">
                <div className="flex justify-between gap-2"><span className="font-semibold">{a.libelle ?? a.activite}</span><span className="font-display">{a.montantHT === null ? "-" : formatDH(a.montantHT)}</span></div>
                <div className="text-[12px] text-attenue">{a.prixM2 === null ? BASES.aucune : `${formatNombre(a.prixM2)} DH/m² · ${a.devis} devis · ${BASES[a.base]}`}</div>
              </li>
            ))}
          </ul>
        </aside>
      </div>
    </div>
  );
}

/** Fiche d'une demande de devis : besoin, plans, estimation indicative, décision du chef de projet. */
export default function DemandeDevisPage() {
  return <Suspense fallback={<AttenteFiche />}><Fiche /></Suspense>;
}
