"use client";

import { useEffect, useState } from "react";
import { api } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { formatDate, formatDH, filtrerDecimal, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { SOCIETES } from "../../commun/libelles";
import { BandeauMessage, Carte, texteErreur, useEnvoi } from "../../parametres/utilitaires";
import type { Referentiels } from "../../prospects/types";
import type { ConditionsFiche, DetailFiche } from "./identite";

const aujourdhui = () => new Date().toISOString().slice(0, 10);

const Valeur = ({ label, children }: { label: string; children?: React.ReactNode }) => (
  <div>
    <dt className="text-[12px] font-semibold uppercase tracking-wide text-attenue">{label}</dt>
    <dd className="mt-0.5 text-sm">{children || <span className="text-attenue">-</span>}</dd>
  </div>
);

/**
 * Conditions commerciales par société (D13) : commercial titulaire, région, tarif, paiement, assurance crédit, plafond. Le plafond et le code
 * client viennent des circuits d'ouverture de compte et de plafond : ils ne se saisissent pas ici. Région et assurance crédit se règlent par la
 * direction commerciale. L'historique du portefeuille garde chaque titulaire avec ses dates.
 */
export function Conditions({ vue, referentiels, recharger }: { vue: DetailFiche; referentiels: Referentiels | null; recharger: () => Promise<void> }) {
  const { user } = useAuth();
  const { envoi, message, agir } = useEnvoi(recharger);
  const societes = user?.entite ? [user.entite] : Object.keys(SOCIETES);
  const { droits } = vue;
  const [edition, setEdition] = useState<string | null>(null);
  const [affectation, setAffectation] = useState<string | null>(null);

  return (
    <Carte titre="Conditions et portefeuille par société" aide="Un commercial titulaire par société, avec l'historique de ses affectations.">
      <BandeauMessage message={message} />
      <div className="grid gap-4 lg:grid-cols-2">
        {societes.map((entite) => {
          const c = vue.conditions.find((x) => x.entite === entite);
          const historique = vue.historique.filter((h) => h.entite === entite);
          return (
            <div key={entite} className="rounded-xl border border-bordure p-4">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h3 className="text-[14px] font-bold">{SOCIETES[entite] ?? entite}</h3>
                <span className="flex flex-wrap gap-2">
                  {droits.peutAffecter && <Button size="sm" variant="outline" disabled={envoi} onClick={() => setAffectation(entite)}>{c?.commercialNom ? "Changer de commercial" : "Affecter un commercial"}</Button>}
                  {droits.peutConditions && <Button size="sm" variant="outline" disabled={envoi} onClick={() => setEdition(entite)}>Modifier</Button>}
                </span>
              </div>
              <dl className="mt-3 grid gap-3 sm:grid-cols-2">
                <Valeur label="Commercial titulaire">{c?.commercialNom ?? <span className="font-semibold text-orange-texte">À affecter</span>}</Valeur>
                <Valeur label="Région">{c?.regionNom}</Valeur>
                <Valeur label="Code tarifaire">{c?.codeTarifaire}</Valeur>
                <Valeur label="Mode de paiement">{c?.modePaiement}</Valeur>
                <Valeur label="Délai de paiement">{c?.delaiPaiement}</Valeur>
                <Valeur label="Assurance crédit">{c?.assuranceCredit != null ? formatDH(c.assuranceCredit) : null}</Valeur>
                <Valeur label="Plafond de crédit">
                  {c?.plafondCredit != null ? <>{formatDH(c.plafondCredit)}{c.plafondModalite && <span className="text-secondaire"> · {c.plafondModalite}</span>}</> : null}
                </Valeur>
                <Valeur label="Code client">{c?.codeClient}</Valeur>
                <Valeur label="Compte">
                  {c?.compteOuvertLe ? <Badge ton="vert">Ouvert le {formatDate(c.compteOuvertLe)}</Badge> : <Badge ton="neutre">Non ouvert</Badge>}
                </Valeur>
              </dl>
              {historique.length > 0 && (
                <details className="mt-3 text-[13px]">
                  <summary className="cursor-pointer font-semibold text-secondaire">Historique des titulaires ({historique.length})</summary>
                  <ul className="mt-2 flex flex-col gap-1">
                    {historique.map((h, n) => (
                      <li key={n} className="flex flex-wrap justify-between gap-2 border-b border-bordure py-1 last:border-0">
                        <span>{h.commercialNom ?? "Non affecté"}</span>
                        <span className="text-secondaire">du {formatDate(h.du)}{h.au ? ` au ${formatDate(h.au)}` : " à ce jour"}</span>
                      </li>
                    ))}
                  </ul>
                </details>
              )}
            </div>
          );
        })}
      </div>

      {edition && <EditionConditions vue={vue} referentiels={referentiels} entite={edition} onFermer={() => setEdition(null)} agir={agir} envoi={envoi} />}
      {affectation && <Affectation ficheId={vue.fiche.id} entite={affectation} courant={vue.conditions.find((x) => x.entite === affectation)?.commercialId ?? null}
        referentiels={referentiels} onFermer={() => setAffectation(null)} agir={agir} envoi={envoi} />}
    </Carte>
  );
}

type Agir = (action: () => Promise<unknown>, reussite?: string) => Promise<boolean>;

function EditionConditions({ vue, referentiels, entite, onFermer, agir, envoi }: { vue: DetailFiche; referentiels: Referentiels | null; entite: string; onFermer: () => void; agir: Agir; envoi: boolean }) {
  const c: ConditionsFiche | undefined = vue.conditions.find((x) => x.entite === entite);
  const direction = vue.droits.peutAffecter;
  const [s, setS] = useState({
    codeTarifaire: c?.codeTarifaire ?? "", modePaiement: c?.modePaiement ?? "", delaiPaiement: c?.delaiPaiement ?? "",
    regionId: c?.regionId ?? "", assurance: c?.assuranceCredit != null ? String(c.assuranceCredit).replace(".", ",") : "",
  });
  const [erreur, setErreur] = useState("");
  const nul = (v: string) => v.trim() || null;

  const enregistrer = async (e: React.FormEvent) => {
    e.preventDefault();
    setErreur("");
    const ok = await agir(async () => {
      try {
        await api(`/commercial/fiches/${vue.fiche.id}/conditions/${entite}`, {
          method: "PUT",
          body: JSON.stringify({
            codeTarifaire: nul(s.codeTarifaire), modePaiement: nul(s.modePaiement), delaiPaiement: nul(s.delaiPaiement),
            regionId: s.regionId || null, assuranceCredit: s.assurance.trim() ? lireNombre(s.assurance) : null,
          }),
        });
      } catch (err) { setErreur(texteErreur(err)); throw err; }
    }, `Conditions de ${SOCIETES[entite] ?? entite} enregistrées.`);
    if (ok) onFermer();
  };

  return (
    <Modal open onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} large title={`Conditions chez ${SOCIETES[entite] ?? entite}`}
      description="Le plafond de crédit et le code client viennent des circuits d'ouverture de compte et de plafond."
      footer={<>
        <Button variant="outline" type="button" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button type="submit" form="form-conditions" disabled={envoi}>{envoi ? "Enregistrement..." : "Enregistrer"}</Button>
      </>}>
      <form id="form-conditions" onSubmit={enregistrer} className="grid gap-4 sm:grid-cols-2">
        {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte sm:col-span-2">{erreur}</div>}
        <Field label="Code tarifaire"><Input value={s.codeTarifaire} maxLength={40} onChange={(e) => setS({ ...s, codeTarifaire: e.target.value })} /></Field>
        <Field label="Mode de paiement"><Input value={s.modePaiement} maxLength={60} onChange={(e) => setS({ ...s, modePaiement: e.target.value })} /></Field>
        <Field label="Délai de paiement"><Input value={s.delaiPaiement} maxLength={60} placeholder="30 jours fin de mois..." onChange={(e) => setS({ ...s, delaiPaiement: e.target.value })} /></Field>
        <Field label="Région commerciale">
          <Select value={s.regionId} disabled={!direction} onChange={(e) => setS({ ...s, regionId: e.target.value })}>
            <option value="">Non définie</option>
            {(referentiels?.regions ?? []).filter((r) => r.actif || r.id === c?.regionId).map((r) => <option key={r.id} value={r.id}>{r.nom}</option>)}
          </Select>
        </Field>
        <Field label="Assurance crédit (DH)">
          <Input inputMode="decimal" value={s.assurance} disabled={!direction} onChange={(e) => setS({ ...s, assurance: filtrerDecimal(e.target.value, true) })} />
        </Field>
        {!direction && <p className="self-end text-[12px] text-attenue">La région et l&apos;assurance crédit se règlent par la direction commerciale.</p>}
      </form>
    </Modal>
  );
}

type CommercialPropose = { id: string; nom: string; entite: string | null };

function Affectation({ ficheId, entite, courant, referentiels, onFermer, agir, envoi }: {
  ficheId: string; entite: string; courant: string | null; referentiels: Referentiels | null; onFermer: () => void; agir: Agir; envoi: boolean;
}) {
  const [commerciaux, setCommerciaux] = useState<CommercialPropose[] | null>(null);
  const [choix, setChoix] = useState(courant ?? "");
  const [date, setDate] = useState(aujourdhui());
  const [erreur, setErreur] = useState("");

  // Commerciaux proposés par l'écran des prospects ; à défaut (droit absent), l'équipe commerciale des paramètres.
  useEffect(() => {
    api<{ commerciaux: CommercialPropose[] }>("/commercial/prospects/options")
      .then((o) => setCommerciaux(o.commerciaux))
      .catch(() => setCommerciaux((referentiels?.equipe ?? []).map((m) => ({ id: m.userId, nom: m.nom, entite: null }))));
  }, [referentiels]);

  const enregistrer = async () => {
    setErreur("");
    const ok = await agir(async () => {
      try { await api(`/commercial/fiches/${ficheId}/affecter`, { method: "POST", body: JSON.stringify({ entite, commercialId: choix || null, date }) }); }
      catch (err) { setErreur(texteErreur(err)); throw err; }
    }, `Portefeuille ${SOCIETES[entite] ?? entite} mis à jour.`);
    if (ok) onFermer();
  };

  return (
    <Modal open onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} title={`Commercial chez ${SOCIETES[entite] ?? entite}`}
      description="Le changement est historisé : l'ancien titulaire est clos la veille de la date d'effet."
      footer={<>
        <Button variant="outline" disabled={envoi} onClick={onFermer}>Annuler</Button>
        <Button disabled={envoi || !commerciaux} onClick={enregistrer}>{envoi ? "Enregistrement..." : "Enregistrer"}</Button>
      </>}>
      <div className="flex flex-col gap-4">
        {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
        <Field label="Commercial">
          <Select value={choix} onChange={(e) => setChoix(e.target.value)}>
            <option value="">Aucun (à affecter)</option>
            {(commerciaux ?? []).filter((c) => !c.entite || c.entite === entite).map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
          </Select>
        </Field>
        <Field label="Date d'effet"><Input type="date" value={date} max={aujourdhui()} onChange={(e) => setDate(e.target.value)} /></Field>
      </div>
    </Modal>
  );
}
