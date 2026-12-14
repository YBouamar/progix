"use client";

import { Suspense, useEffect, useRef, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { ArrowLeft, FileUp, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { envoyerFichier } from "@/lib/fichiers";
import { cn, filtrerDecimal, formatDH, formatNombre, formatTaille, lireNombre } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { BadgeEntite } from "@/components/badge-entite";
import { BASES, type Estimation, type Libelle } from "../types";

type Options = { types: Libelle[]; activites: Libelle[]; societes: Libelle[]; societeParDefaut: string };
type Client = { id: string; nom: string; statut: string; ville: string | null; rattache: boolean };
type AffaireCourte = { id: string; code: string; projet: string; entite: string; statut: string };
type DetailAffaire = { affaire: { id: string; code: string; entite: string; ficheId: string; projet: string; ville: string | null; surface: number | null; produits: string[] }; fiche: { id: string; raisonSociale: string; statut: string } };

const CONTEXTE_PLANS = "commercial_demande_devis";

/** Estimation indicative, recalculée à chaque changement de surface, de type ou de prestations. */
function CarteEstimation({ e, activites, surface }: { e: Estimation | null; activites: Libelle[]; surface: number }) {
  const libelle = (c: string) => activites.find((a) => a.code === c)?.libelle ?? c;
  return (
    <aside className="rounded-xl border border-bordure bg-white p-5" aria-live="polite">
      <div className="flex items-center justify-between gap-2">
        <h2 className="text-[15px] font-bold">Estimation</h2>
        <span className="rounded-full bg-orange-fond px-2 py-0.5 text-[11px] font-bold uppercase tracking-wide text-orange-texte">Indicatif</span>
      </div>
      {!e || surface <= 0 || e.activites.length === 0 ? (
        <p className="mt-3 text-[13px] text-secondaire">Renseignez le type de construction, la surface et au moins une prestation.</p>
      ) : (
        <>
          {e.disponible ? (
            <div className="mt-3">
              <div className="font-display text-3xl font-bold">{formatDH(e.montantHT!)}</div>
              <div className="text-[13px] text-secondaire">HT · {formatDH(e.montantTTC!)} TTC</div>
              <div className="mt-1 text-[12px] text-attenue">Sur {e.devis} devis validé{e.devis > 1 ? "s" : ""} des 12 derniers mois</div>
            </div>
          ) : <p className="mt-3 font-display text-lg font-bold text-secondaire">Pas assez d&apos;historique</p>}
          <ul className="mt-4 space-y-2 border-t border-bordure pt-3">
            {e.activites.map((a) => (
              <li key={a.activite} className="text-[13px]">
                <div className="flex justify-between gap-2"><span className="font-semibold">{libelle(a.activite)}</span>
                  <span className="font-display">{a.montantHT === null ? "-" : formatDH(a.montantHT)}</span></div>
                <div className="text-[12px] text-attenue">
                  {a.prixM2 === null ? BASES.aucune : `${formatNombre(a.prixM2)} DH/m² · ${a.devis} devis · ${BASES[a.base]}`}
                </div>
              </li>
            ))}
          </ul>
        </>
      )}
      <p className="mt-4 text-[12px] text-attenue">Surface × prix moyen au m² des devis validés de la même activité ; jamais repris dans le devis.</p>
    </aside>
  );
}

function Formulaire() {
  const router = useRouter();
  const parametres = useSearchParams();
  const affaireDemandee = parametres.get("affaire");
  const [options, setOptions] = useState<Options | null>(null);
  const [recherche, setRecherche] = useState("");
  const [clients, setClients] = useState<Client[]>([]);
  const [client, setClient] = useState<{ id: string; nom: string } | null>(null);
  const [affaires, setAffaires] = useState<AffaireCourte[]>([]);
  const [affaireId, setAffaireId] = useState("");
  const [entite, setEntite] = useState("");
  const [libelle, setLibelle] = useState("");
  const [ville, setVille] = useState("");
  const [type, setType] = useState("");
  const [surface, setSurface] = useState("");
  const [prestations, setPrestations] = useState<string[]>([]);
  const [note, setNote] = useState("");
  const [plans, setPlans] = useState<File[]>([]);
  const [estimation, setEstimation] = useState<Estimation | null>(null);
  const [erreurs, setErreurs] = useState<Record<string, string>>({});
  const [message, setMessage] = useState("");
  const [envoi, setEnvoi] = useState<string | null>(null);
  const champPlans = useRef<HTMLInputElement>(null);

  useEffect(() => {
    api<Options>("/commercial/demandes-devis/options").then((o) => { setOptions(o); setEntite((e) => e || o.societeParDefaut); }).catch(() => setMessage("Les listes du formulaire n'ont pas pu être chargées."));
  }, []);

  // Demande ouverte depuis une affaire : client, société, libellé, ville, surface et prestations repris.
  useEffect(() => {
    if (!affaireDemandee) return;
    api<DetailAffaire>(`/commercial/affaires/${affaireDemandee}`).then((r) => {
      setClient({ id: r.fiche.id, nom: r.fiche.raisonSociale });
      setAffaireId(r.affaire.id);
      setEntite(r.affaire.entite);
      setLibelle(r.affaire.projet ?? "");
      setVille(r.affaire.ville ?? "");
      if (r.affaire.surface) setSurface(String(r.affaire.surface).replace(".", ","));
      setPrestations(r.affaire.produits ?? []);
    }).catch(() => setMessage("L'affaire n'a pas pu être lue : choisissez le client à la main."));
  }, [affaireDemandee]);

  // Prestations de l'affaire : seules celles qui sont des activités proposées restent cochées.
  useEffect(() => { if (options) setPrestations((p) => p.filter((c) => options.activites.some((a) => a.code === c))); }, [options]);

  useEffect(() => {
    if (client) return;
    const t = setTimeout(() => {
      api<Client[]>(`/commercial/demandes-devis/clients?q=${encodeURIComponent(recherche.trim())}`).then(setClients).catch(() => setClients([]));
    }, 250);
    return () => clearTimeout(t);
  }, [recherche, client]);

  useEffect(() => {
    if (!client) { setAffaires([]); return; }
    api<{ items: AffaireCourte[] }>(`/commercial/affaires?ficheId=${client.id}`)
      .then((r) => setAffaires(r.items.filter((a) => a.statut !== "ratee"))).catch(() => setAffaires([]));
  }, [client]);

  const m2 = lireNombre(surface);
  useEffect(() => {
    if (!type || m2 <= 0 || prestations.length === 0) { setEstimation(null); return; }
    const t = setTimeout(() => {
      api<Estimation>("/commercial/demandes-devis/estimation", { method: "POST", body: JSON.stringify({ surface: m2, typeConstruction: type, activites: prestations }) })
        .then(setEstimation).catch(() => setEstimation(null));
    }, 300);
    return () => clearTimeout(t);
  }, [type, m2, prestations]);

  const affaire = affaires.find((a) => a.id === affaireId);
  const basculer = (code: string) => setPrestations((p) => (p.includes(code) ? p.filter((c) => c !== code) : [...p, code]));

  async function envoyer() {
    setErreurs({}); setMessage("");
    try {
      setEnvoi("Envoi de la demande");
      const r = await api<{ id: string; code: string }>("/commercial/demandes-devis", {
        method: "POST",
        body: JSON.stringify({
          ficheId: client?.id ?? null, affaireId: affaireId || null, entite: affaire?.entite ?? entite, libelle: libelle.trim() || null, ville: ville.trim() || null,
          typeConstruction: type || null, surface: m2, activites: prestations, note: note.trim() || null,
        }),
      });
      // La demande existe : un plan refusé par le stockage se redépose depuis sa fiche, qui s'ouvre dans tous les cas.
      let plansManquants = false;
      for (const [n, f] of plans.entries()) {
        setEnvoi(`Plan ${n + 1} sur ${plans.length} : ${f.name}`);
        try { await envoyerFichier(CONTEXTE_PLANS, r.id, undefined, f, undefined, (pct) => setEnvoi(`Plan ${n + 1} sur ${plans.length} : ${f.name} · ${pct} %`)); }
        catch { plansManquants = true; }
      }
      router.push(`/demandes-devis/${r.id}${plansManquants ? "?plans=incomplets" : ""}`);
    } catch (e) {
      setEnvoi(null);
      if (e instanceof ApiError && e.errors) {
        setErreurs(Object.fromEntries(Object.entries(e.errors).map(([k, v]) => [k, v[0]])));
        setMessage("Vérifiez les champs signalés.");
      } else setMessage(e instanceof ApiError ? e.message : "La demande n'a pas pu être envoyée.");
    }
  }

  if (!options) return message ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{message}</div> : null;
  return (
    <div>
      <button type="button" onClick={() => router.push("/demandes-devis")} className="mb-3 inline-flex cursor-pointer items-center gap-1.5 text-[13px] font-semibold text-marine hover:underline">
        <ArrowLeft className="h-4 w-4" aria-hidden />Demandes de devis
      </button>
      <h1 className="font-display text-2xl font-bold">Nouvelle demande de devis</h1>
      <p className="mt-1 max-w-3xl text-[13px] text-secondaire">Le chef de projet la reçoit dans sa cloche ; s&apos;il la valide, le projet est créé avec ses ingénieurs et un devis brouillon.</p>

      <div className="mt-5 grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_340px]">
        <div className="space-y-5">
          <section className="rounded-xl border border-bordure bg-white p-5 sm:p-6">
            <h2 className="text-[15px] font-bold">Client</h2>
            <div className="mt-4 grid gap-4 sm:grid-cols-2">
              <Field label="Prospect ou client" required error={erreurs.ficheId}>
                {client ? (
                  <div className="flex h-10 items-center justify-between gap-2 rounded-lg border border-bordure-forte bg-fond px-3 text-sm">
                    <span className="truncate font-semibold">{client.nom}</span>
                    {!affaireDemandee && <button type="button" aria-label="Changer de client" onClick={() => { setClient(null); setAffaireId(""); }} className="cursor-pointer text-attenue hover:text-texte"><X className="h-4 w-4" /></button>}
                  </div>
                ) : (
                  <div className="relative">
                    <Input value={recherche} onChange={(e) => setRecherche(e.target.value)} placeholder="Rechercher dans votre portefeuille" aria-invalid={!!erreurs.ficheId} />
                    {clients.length > 0 && (
                      <ul className="absolute z-20 mt-1 max-h-64 w-full overflow-auto rounded-lg border border-bordure bg-white py-1 shadow-lg">
                        {clients.map((c) => (
                          <li key={c.id}><button type="button" onClick={() => { setClient({ id: c.id, nom: c.nom }); if (!ville && c.ville) setVille(c.ville); }}
                            className="flex w-full cursor-pointer items-center justify-between gap-2 px-3 py-2 text-left text-sm hover:bg-fond">
                            <span className="truncate">{c.nom}{c.ville && <span className="text-attenue"> · {c.ville}</span>}</span>
                            <span className="shrink-0 text-[11px] font-semibold uppercase text-attenue">{c.statut === "client" ? "Client" : "Prospect"}</span>
                          </button></li>
                        ))}
                      </ul>
                    )}
                  </div>
                )}
              </Field>
              <Field label="Affaire commerciale (facultatif)">
                <Select value={affaireId} disabled={!client || !!affaireDemandee} onChange={(e) => setAffaireId(e.target.value)}>
                  <option value="">{client ? (affaires.length ? "Sans affaire" : "Aucune affaire ouverte pour ce client") : "Choisissez d'abord le client"}</option>
                  {affaires.map((a) => <option key={a.id} value={a.id}>{a.code} · {a.projet}</option>)}
                </Select>
              </Field>
              <div className="sm:col-span-2">
                <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Société</span>
                {affaire || options.societes.length < 2 ? (
                  <div className="flex items-center gap-2 text-[13px] text-secondaire"><BadgeEntite entite={affaire?.entite ?? entite} long />{affaire && "celle de l'affaire"}</div>
                ) : (
                  <div className="flex flex-wrap gap-2" role="group" aria-label="Société">
                    {options.societes.map((s) => (
                      <button key={s.code} type="button" aria-pressed={entite === s.code} onClick={() => setEntite(s.code)}
                        className={cn("flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2 text-[13px] font-semibold",
                          entite === s.code ? "border-marine bg-marine/5 ring-1 ring-marine" : "border-bordure-forte bg-white hover:bg-fond")}>
                        <BadgeEntite entite={s.code} />{s.libelle}
                      </button>
                    ))}
                  </div>
                )}
              </div>
            </div>
          </section>

          <section className="rounded-xl border border-bordure bg-white p-5 sm:p-6">
            <h2 className="text-[15px] font-bold">Besoin</h2>
            <div className="mt-4 grid gap-4 sm:grid-cols-2">
              <Field label="Libellé du projet" error={erreurs.libelle} className="sm:col-span-2">
                <Input value={libelle} onChange={(e) => setLibelle(e.target.value)} placeholder="Résidence Les Orangers, R+4 (sinon : client et type)" maxLength={200} />
              </Field>
              <Field label="Type de construction" required error={erreurs.typeConstruction}>
                <Select value={type} aria-invalid={!!erreurs.typeConstruction} onChange={(e) => setType(e.target.value)}>
                  <option value="">Choisir</option>
                  {options.types.map((t) => <option key={t.code} value={t.code}>{t.libelle}</option>)}
                </Select>
              </Field>
              <Field label="Surface estimée, m²" required error={erreurs.surface}>
                <Input inputMode="decimal" value={surface} aria-invalid={!!erreurs.surface} onChange={(e) => setSurface(filtrerDecimal(e.target.value))} placeholder="1 200" />
              </Field>
              <Field label="Ville" error={erreurs.ville}>
                <Input value={ville} onChange={(e) => setVille(e.target.value)} maxLength={100} />
              </Field>
            </div>
            <fieldset className="mt-5">
              <legend className="mb-2 text-[13px] font-semibold text-secondaire">Types de prestation<span className="text-rouge-vif"> *</span></legend>
              <div className="flex flex-wrap gap-2">
                {options.activites.map((a) => (
                  <label key={a.code} className={cn("flex cursor-pointer items-center gap-2 rounded-lg border px-3 py-2 text-[13px] font-semibold",
                    prestations.includes(a.code) ? "border-marine bg-marine/5 text-marine" : "border-bordure-forte bg-white hover:bg-fond")}>
                    <input type="checkbox" className="h-4 w-4 accent-marine" checked={prestations.includes(a.code)} onChange={() => basculer(a.code)} />{a.libelle}
                  </label>
                ))}
              </div>
              {erreurs.activites && <span className="mt-1 block text-[12px] text-rouge-texte">{erreurs.activites}</span>}
            </fieldset>
            <Field label="Note pour le chef de projet" error={erreurs.note} className="mt-5">
              <textarea value={note} onChange={(e) => setNote(e.target.value)} rows={3} maxLength={2000}
                className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15"
                placeholder="Délais du client, niveaux, contraintes de chantier..." />
            </Field>
          </section>

          <section className="rounded-xl border border-bordure bg-white p-5 sm:p-6">
            <h2 className="text-[15px] font-bold">Plans du client</h2>
            <p className="mt-1 text-[13px] text-secondaire">PDF, DWG ou images ; ils sont repris dans les documents du projet à la validation.</p>
            <input ref={champPlans} type="file" multiple className="sr-only" onChange={(e) => { setPlans((p) => [...p, ...Array.from(e.target.files ?? [])]); if (champPlans.current) champPlans.current.value = ""; }} />
            <Button variant="outline" className="mt-3" onClick={() => champPlans.current?.click()}><FileUp className="h-4 w-4" aria-hidden />Ajouter des plans</Button>
            {plans.length > 0 && (
              <ul className="mt-3 divide-y divide-bordure rounded-lg border border-bordure">
                {plans.map((f, n) => (
                  <li key={`${f.name}-${n}`} className="flex items-center justify-between gap-2 px-3 py-2 text-[13px]">
                    <span className="truncate">{f.name} <span className="text-attenue">· {formatTaille(f.size)}</span></span>
                    <button type="button" aria-label={`Retirer ${f.name}`} onClick={() => setPlans((p) => p.filter((_, i) => i !== n))} className="cursor-pointer text-attenue hover:text-texte"><X className="h-4 w-4" /></button>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </div>

        <div className="space-y-4 xl:sticky xl:top-4">
          <CarteEstimation e={estimation} activites={options.activites} surface={m2} />
          {message && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{message}</div>}
          <Button className="w-full" disabled={!!envoi} onClick={envoyer}>{envoi ?? "Envoyer au chef de projet"}</Button>
        </div>
      </div>
    </div>
  );
}

/** Création d'une demande de devis par le commercial (décidée le 2026-12-14), depuis le menu ou depuis une affaire (`?affaire=`). */
export default function NouvelleDemandePage() {
  return <Suspense fallback={null}><Formulaire /></Suspense>;
}
