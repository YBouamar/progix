"use client";

import { useFicheFermee } from "@/lib/fiche";
import { useEffect, useMemo, useRef, useState } from "react";
import { FileDown } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { montantDe, partDe } from "@/lib/calcul-devis";
import { cn, filtrerDecimal, formatDate, formatDateHeure, formatDH, formatNombre, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { AttenteLignes } from "@/components/ui/attente";
import { citerDalle, niveauDalle, NomDalle } from "@/components/dalle";

type Ligne = { libelle: string; surface: number | null; surfaceOrigine?: number | null; prixM2: number | null; montantHT: number };
type Reajustement = { reference: string; emplacement?: string | null; surfaceOrigine: number; surfaceReajustee: number; ecart: number; type: string; typeLabel: string; motif: string; par: string; le: string };
export type Facture = {
  id: string; numero: string; ancienNumero: string | null;
  /** Facture émise sans numéro (société réglée ainsi, BECOMAR) : « numero » porte sa référence interne SN-… jusqu'à la saisie du numéro. */
  sansNumero: boolean; referenceInterne: string | null; numeroteLe: string | null; numerotePar: string | null;
  /** Société à numérotation manuelle (BECOMAR) : le numéro définitif se saisit, il ne vient pas du compteur. */
  numerotationManuelle: boolean; reajustements: Reajustement[] | null; entite: string; type: string; projetId: string; projetCode: string; projet: string;
  client: string; clientIdentifiants: string | null; clientAdresse: string | null; dateFacture: string; echeance: string; origine: string;
  totalHT: number; acompteDeduit: number; netHT: number; tauxTva: number; tva: number; totalTTC: number; regle: number;
  reste: number; statut: string; statutLabel: string; emisPar: string; emisLe: string; lignes: Ligne[] | null;
  signePar: string | null; signeLe: string | null;
  /** Projet Poutre : lignes à la quantité 1, sans surface. */
  parPoutres?: boolean;
  encaissements: Encaissement[] | null; plafondEspeces: number; avoirsTTC: number; du: number; avoirs: Avoir[] | null; effetsEnAttente: number; aCouvrir: number;
};
type Avoir = {
  id: string; numero: string; ancienNumero: string | null; dateAvoir: string;
  /** Avoir émis sans numéro (société à numérotation manuelle) : « numero » porte sa référence interne SN-AV-… jusqu'à la saisie du numéro. */
  sansNumero: boolean; referenceInterne: string | null; numeroteLe: string | null; numerotePar: string | null; motif: string; total: boolean; montantHT: number; tva: number; totalTTC: number; emisPar: string; signePar: string | null; signeLe: string | null; annule: boolean; motifAnnulation: string | null; annulePar: string | null;
};

const ANNULATION_AVOIR = ["directeur", "chef_projet", "responsable_administratif"];
type Encaissement = {
  id: string; datePaiement: string; mode: string; modeLabel: string; montant: number; reference: string | null; banque: string | null; numeroRecu: string | null; echeanceEffet: string | null; enAttente: boolean; remboursement: boolean;
  saisiPar: string; annule: boolean; motifAnnulation: string | null; annulePar: string | null; dalles?: { reference: string; emplacement?: string | null; montant: number }[];
};
export const TON: Record<string, "neutre" | "orange" | "vert" | "rouge" | "violet"> = { impayee: "neutre", partielle: "orange", retard: "rouge", payee: "vert", annulee: "violet" };
/** Ligne d'un bon à facturer : « surface » est celle du bon (exécution), facturée par défaut ; « surfaceDalle » celle de la dalle. */
type LigneBon = { dalleId: string; reference: string; emplacement: string; surface: number; surfaceDalle: number; ecartDalle: number; prixM2: number | null; montantHT: number; acomptePct: number; /** Se facture à la quantité 1, sans surface ni réajustement. */ auForfait?: boolean };
type Bon = { id: string; numero: string; dateLivraison: string; parPoutres?: boolean; surface: number; surfaceDalle: number; facturable: boolean; totalHT: number; acompte: number; lignes: LigneBon[] };
/** Réajustement saisi à la création : nouvelle surface (texte saisi), type et motif. */
type SaisieReajustement = { surface: string; type: string; motif: string };
type Preparation = {
  projetId: string; code: string; libelle: string; entite: string; client: string; clientIdentifiants: string | null; exonereTva: boolean;
  refus: string | null; tauxTva: number; delaiMaxJours: number; sansNumero: boolean; typesReajustement: { code: string; libelle: string }[];
  devis: { id: string; numero: string; version: number; netHT: number; acompteDejaFacture: number }[]; bons: Bon[];
};
type ProjetOption = { id: string; code: string; libelle: string; client: string };

const ENTITES: Record<string, string> = { APT: "Africa PT / MK4", BBR: "BECOMAR" };
const iso = (d: Date) => d.toLocaleDateString("fr-CA");
const plus = (date: string, jours: number) => { const d = new Date(date); d.setDate(d.getDate() + jours); return iso(d); };

function Apercu({ entite, numero, date, echeance, client, identifiants, projet, lignes, totalHT, acompte, tauxTva, acompteSeul, parPoutres }: {
  entite: string; numero: string; date: string; echeance: string; client: string; identifiants: string | null; projet: string;
  lignes: Ligne[]; totalHT: number; acompte: number; tauxTva: number; acompteSeul: boolean; parPoutres?: boolean;
}) {
  const net = totalHT - acompte, tva = Math.round(net * tauxTva) / 100;
  return (
    <div className="rounded-lg border border-bordure p-5">
      <div className="flex items-start justify-between gap-4">
        <div className="font-display text-lg font-bold text-marine">{ENTITES[entite] ?? entite}</div>
        <div className="text-right">
          <div className="font-display font-bold">Facture</div>
          <div className="font-display text-[13px] text-secondaire">{numero} · {formatDate(date)}</div>
          <div className="text-[12px] text-secondaire">Échéance le {formatDate(echeance)}</div>
        </div>
      </div>
      <dl className="mt-4 space-y-1 text-[13px]">
        <div><dt className="inline text-secondaire">Client : </dt><dd className="inline font-semibold">{client}{identifiants ? ` · ${identifiants}` : ""}</dd></div>
        <div><dt className="inline text-secondaire">Projet : </dt><dd className="inline font-semibold">{projet}</dd></div>
      </dl>
      <table className="tableau-cartes mt-4 w-full text-left text-[13px]">
        <thead className="border-b border-bordure-forte text-[11px] text-secondaire">
          <tr><th className="py-1.5 font-semibold">Désignation</th><th className="py-1.5 pl-4 text-right whitespace-nowrap font-semibold">{parPoutres ? "Qté" : "m²"}</th><th className="py-1.5 text-right font-semibold">{parPoutres ? "P.U. HT" : "DH/m²"}</th><th className="py-1.5 text-right font-semibold">HT</th></tr>
        </thead>
        <tbody>
          {lignes.map((l, i) => (
            <tr key={i} className="border-b border-bordure">
              <td className="py-1.5">{l.libelle}</td>
              <td className="py-1.5 pl-4 text-right whitespace-nowrap font-display">
                {l.surfaceOrigine != null && l.surfaceOrigine !== l.surface && <span className="mr-1.5 text-[11px] text-attenue line-through" title="Surface du bon, avant réajustement">{formatNombre(l.surfaceOrigine)}</span>}
                {l.surface === null ? (l.prixM2 === null ? "" : "1") : formatNombre(l.surface)}
              </td>
              <td className="py-1.5 pl-4 text-right whitespace-nowrap font-display">{l.prixM2 === null ? "" : formatNombre(l.prixM2)}</td>
              <td className="py-1.5 pl-4 text-right whitespace-nowrap font-display">{formatNombre(l.montantHT)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {lignes.length === 0 && <div className="mt-3 text-[13px] text-attenue">Sélectionnez au moins un bon de livraison.</div>}
      <dl className="ml-auto mt-4 w-full max-w-xs space-y-1 text-[13px]">
        {!acompteSeul && <div className="flex justify-between"><dt className="text-secondaire">Total HT des dalles</dt><dd className="font-display">{formatDH(totalHT)}</dd></div>}
        {acompte > 0 && <div className="flex justify-between"><dt className="text-secondaire">Acompte déduit au prorata</dt><dd className="font-display">− {formatDH(acompte)}</dd></div>}
        <div className="flex justify-between"><dt className="text-secondaire">Net HT</dt><dd className="font-display">{formatDH(net)}</dd></div>
        <div className="flex justify-between"><dt className="text-secondaire">{tauxTva === 0 ? "TVA 0 %, client exonéré" : `TVA ${tauxTva} %`}</dt><dd className="font-display">{formatDH(tva)}</dd></div>
        <div className="flex justify-between border-t border-bordure pt-1.5 text-[15px] font-bold"><dt>Total TTC</dt><dd className="font-display">{formatDH(net + tva)}</dd></div>
      </dl>
    </div>
  );
}

/** Facture émise : numéro, aperçu, signature et impression, avoirs et règlements. */
export function FicheFacture({ facture, onClose, onChange }: { facture: Facture; onClose: () => void; onChange: (f: Facture) => void }) {
  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title={facture.sansNumero ? `Facture sans numéro · ${facture.numero}` : facture.numero}
      description={`Émise le ${formatDate(facture.emisLe)} par ${facture.emisPar}${facture.ancienNumero ? ` · ancien numéro ${facture.ancienNumero}` : ""}${!facture.sansNumero && facture.referenceInterne && facture.numeroteLe ? ` · émise sans numéro (${facture.referenceInterne}), numéro ${facture.numerotationManuelle ? "saisi" : "attribué"} le ${formatDateHeure(facture.numeroteLe)} par ${facture.numerotePar}` : ""}`}>
      {facture.sansNumero && <NumeroterFacture facture={facture} onChange={onChange} />}
      <Apercu entite={facture.entite} numero={facture.sansNumero ? `Sans numéro (réf. interne ${facture.numero})` : facture.numero} date={facture.dateFacture} echeance={facture.echeance} client={facture.client}
        identifiants={facture.clientIdentifiants} projet={`${facture.projetCode} · ${facture.projet}`} lignes={facture.lignes ?? []}
        totalHT={facture.totalHT} acompte={facture.acompteDeduit} tauxTva={facture.tauxTva} acompteSeul={facture.type === "acompte"} parPoutres={facture.parPoutres} />
      <HistoriqueReajustements liste={facture.reajustements ?? []} />
      <SignatureDoc signePar={facture.signePar} signeLe={facture.signeLe} quoi="la facture" url={`/factures/${facture.id}`} onSigne={onChange} />
      <Avoirs facture={facture} onChange={onChange} />
      <Reglements facture={facture} />
    </Sheet>
  );
}

/**
 * Nouvelle facture, sur bons de livraison seulement. Depuis la fiche d'un projet, `projetId` est donné : le projet ne se change pas,
 * et `dalles` coche d'avance les bons facturables qui portent les dalles d'où l'on part.
 */
export function CreationFacture({ projetId, dalles: initiales, onClose, onEmise }: { projetId?: string; dalles?: string[]; onClose: () => void; onEmise: (f: Facture) => void }) {
  const [recherche, setRecherche] = useState("");
  const [options, setOptions] = useState<ProjetOption[]>([]);
  const [prep, setPrep] = useState<Preparation | null>(null);
  const [choix, setChoix] = useState<string[]>([]);
  const [date, setDate] = useState(iso(new Date()));
  const [echeance, setEcheance] = useState(plus(iso(new Date()), 30));
  const [modeReglement, setModeReglement] = useState("virement");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  // Réajustements de surface par dalle, saisis avant l'émission.
  const [reaj, setReaj] = useState<Record<string, SaisieReajustement>>({});

  // Projet déjà choisi (fiche du projet) : ses bons se chargent aussitôt.
  const depart = useRef(initiales ?? []);
  useEffect(() => {
    if (!projetId) return;
    api<Preparation>(`/factures/preparation?projetId=${projetId}`)
      .then((r) => { setPrep(r); setChoix(r.refus ? [] : r.bons.filter((b) => b.facturable && b.lignes.some((l) => depart.current.includes(l.dalleId))).map((b) => b.id)); })
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "Chargement impossible."));
  }, [projetId]);

  useEffect(() => {
    if (prep || projetId) return;
    const t = setTimeout(() => {
      api<{ items: ProjetOption[] }>(`/projets?pageSize=8${recherche.trim() ? `&q=${encodeURIComponent(recherche.trim())}` : ""}`).then((r) => setOptions(r.items)).catch(() => setOptions([]));
    }, 200);
    return () => clearTimeout(t);
  }, [recherche, prep, projetId]);

  const choisir = (p: ProjetOption) => api<Preparation>(`/factures/preparation?projetId=${p.id}`)
    .then((r) => { setPrep(r); setChoix([]); setReaj({}); setErreur(""); }).catch(() => setErreur("Chargement impossible."));

  const calcul = useMemo(() => {
    if (!prep) return { lignes: [] as Ligne[], totalHT: 0, acompte: 0 };
    const bons = prep.bons.filter((b) => choix.includes(b.id));
    // Même calcul que le serveur : montant = prix × surface réajustée, acompte déduit au même pourcentage.
    const lignes = bons.flatMap((b) => b.lignes.map((l) => {
      const s = reaj[l.dalleId] ? lireNombre(reaj[l.dalleId].surface) : null;
      const surface = s !== null && s > 0 ? s : l.surface;
      const montant = s !== null && s > 0 && l.prixM2 !== null ? montantDe(l.prixM2, surface) : l.montantHT;
      return {
        libelle: `${l.reference} · ${l.emplacement}`, surface: l.auForfait ? null : surface, surfaceOrigine: !l.auForfait && surface !== l.surface ? l.surface : null, prixM2: l.prixM2, montantHT: montant,
        acompte: partDe(montant, l.acomptePct),
      };
    }));
    return { lignes, totalHT: lignes.reduce((s, l) => s + l.montantHT, 0), acompte: lignes.reduce((s, l) => s + l.acompte, 0) };
  }, [prep, choix, reaj]);
  const reajustements = prep ? prep.bons.filter((b) => choix.includes(b.id)).flatMap((b) => b.lignes).filter((l) => reaj[l.dalleId])
    .map((l) => ({ dalleId: l.dalleId, surface: lireNombre(reaj[l.dalleId].surface), type: reaj[l.dalleId].type, motif: reaj[l.dalleId].motif })) : [];
  const reajIncomplet = reajustements.some((r) => r.surface === null || r.surface <= 0 || !r.motif.trim());

  async function emettre() {
    if (!prep) return;
    setEnvoi(true); setErreur("");
    try {
      onEmise(await api<Facture>("/factures", {
        method: "POST",
        body: JSON.stringify({ projetId: prep.projetId, type: "livraison", bonIds: choix, dateFacture: date, echeance, modeReglement, reajustements }),
      }));
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Émission impossible."); setEnvoi(false); }
  }

  return (
    <Sheet open onOpenChange={(o) => !o && onClose()} title="Nouvelle facture" description={projetId ? "1. Bons de livraison · 2. Aperçu avant émission" : "1. Projet · 2. Bons de livraison · 3. Aperçu avant émission"}
      footer={<><Button variant="outline" onClick={onClose}>Annuler</Button><Button disabled={envoi || !prep || !!prep.refus || calcul.lignes.length === 0 || reajIncomplet} onClick={emettre}>{prep?.sansNumero ? "Émettre la facture sans numéro" : "Émettre la facture"}</Button></>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {!prep ? (projetId ? (!erreur && <AttenteLignes />) : (
        <Field label="Projet">
          <Input autoFocus placeholder="Rechercher par code, libellé ou client" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
          <ul className="mt-2 divide-y divide-bordure rounded-lg border border-bordure">
            {options.map((p) => (
              <li key={p.id}><button type="button" onClick={() => choisir(p)} className="flex w-full cursor-pointer items-center gap-3 px-3 py-2 text-left hover:bg-fond">
                <span className="font-display font-bold text-marine">{p.code}</span><span className="flex-1 truncate">{p.libelle}</span><span className="text-[12px] text-secondaire">{p.client}</span>
              </button></li>
            ))}
            {options.length === 0 && <li className="px-3 py-2 text-[13px] text-attenue">Aucun projet.</li>}
          </ul>
        </Field>
      )) : (
        <div className="space-y-5">
          <div className="flex items-center justify-between gap-3 rounded-lg bg-fond px-4 py-3">
            <div><span className="font-display font-bold text-marine">{prep.code}</span> · {prep.libelle}<div className="text-[13px] text-secondaire">{prep.client}{prep.exonereTva ? " · exonéré de TVA" : ""}</div></div>
            {!projetId && <Button variant="ghost" size="sm" onClick={() => setPrep(null)}>Changer</Button>}
          </div>
          {prep.refus ? <div role="alert" className="rounded-lg bg-orange-fond px-4 py-3 text-orange-texte">{prep.refus}</div> : (
            <>
              <div>
                  <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Bons de livraison non facturés</div>
                  <ul className="divide-y divide-bordure rounded-lg border border-bordure">
                    {prep.bons.map((b) => {
                      const coche = choix.includes(b.id);
                      return (
                        <li key={b.id}>
                          <label className={cn("flex items-center gap-3 px-3 py-2.5", b.facturable ? "cursor-pointer" : "bg-fond text-secondaire", coche && "bg-marine/5")}>
                            <input type="checkbox" className="h-4 w-4 accent-marine" disabled={!b.facturable} checked={coche} onChange={(e) => setChoix(e.target.checked ? [...choix, b.id] : choix.filter((x) => x !== b.id))} />
                            <span className="font-display font-bold">{b.numero}</span>
                            <span className="min-w-0 flex-1 text-[13px]">{formatDate(b.dateLivraison)} · {b.lignes.map((l) => niveauDalle(l)).join(", ")} · {b.parPoutres ? `${b.lignes.length} dalle${b.lignes.length > 1 ? "s" : ""}` : <>{formatNombre(b.surface)} m²{b.surfaceDalle !== b.surface ? ` (dalles ${formatNombre(b.surfaceDalle)} m²)` : ""}</>}</span>
                            <span className="font-display text-[13px]">{b.facturable ? `${formatDH(b.totalHT)} HT` : "Dalle absente du devis validé"}</span>
                          </label>
                        </li>
                      );
                    })}
                    {prep.bons.length === 0 && <li className="px-3 py-2 text-[13px] text-attenue">Aucun bon de livraison à facturer pour ce projet.</li>}
                  </ul>
                  <p className="mt-1.5 text-[12px] text-attenue">Une facture s&apos;établit uniquement à partir de bons de livraison. Un bon ne peut être facturé qu&apos;une fois ; plusieurs bons peuvent être regroupés sur une facture. {prep.bons.some((b) => b.parPoutres) ? "Projet Poutre : chaque dalle se facture à la quantité 1, au montant du devis validé." : "Le prix au m² est repris du devis validé ; la surface facturée est celle du bon, la surface d\u2019exécution (commandes usine). Un écart avec la surface de la dalle est signalé et se réajuste si besoin."}</p>
                </div>

              {choix.length > 0 && (
                <ReajustementsSaisie lignes={prep.bons.filter((b) => choix.includes(b.id)).flatMap((b) => b.lignes)} types={prep.typesReajustement} valeurs={reaj} onChange={setReaj} />
              )}

              <div className="grid grid-cols-2 gap-4">
                <Field label="Date de facture"><Input type="date" value={date} onChange={(e) => { setDate(e.target.value); if (e.target.value) setEcheance(plus(e.target.value, 30)); }} /></Field>
                <Field label="Échéance de paiement"><Input type="date" value={echeance} onChange={(e) => setEcheance(e.target.value)} /></Field>
                <p className="col-span-2 -mt-2 text-[12px] text-attenue">Délai légal : moins de {prep.delaiMaxJours} jours, soit le {date ? formatDate(plus(date, prep.delaiMaxJours - 1)) : ""} au plus tard. Une date au-delà est refusée.</p>
                <Field label="Mode de règlement, imprimé sur la facture" className="col-span-2">
                  <Select value={modeReglement} onChange={(e) => setModeReglement(e.target.value)}><option value="virement">Virement bancaire</option><option value="cheque">Chèque</option><option value="effet">Effet</option><option value="especes">Espèces</option></Select>
                </Field>
                {modeReglement === "especes" && (
                  <p className={cn("col-span-2 text-[12px]", (calcul.totalHT - calcul.acompte) * (1 + prep.tauxTva / 100) > 5000 ? "font-semibold text-rouge-texte" : "text-secondaire")}>
                    Espèces : 5 000 DH TTC au plus par client et par mois, toutes factures en espèces du mois comprises.
                    {(calcul.totalHT - calcul.acompte) * (1 + prep.tauxTva / 100) > 5000 && " Cette facture dépasse le plafond : choisissez un autre mode de règlement."}
                  </p>
                )}
              </div>

              <div>
                <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Aperçu avant émission</div>
                {prep.sansNumero && (
                  <div role="note" className="mb-2 rounded-lg bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
                    Cette société émet ses factures sans numéro : la facture recevra une référence interne (SN-…) et s&apos;imprimera sans information juridique.
                    Son numéro définitif se saisit ensuite à la main depuis la facture (« Saisir le numéro ») ; il n&apos;est pas tiré du compteur de PROGIX.
                  </div>
                )}
                <Apercu entite={prep.entite} numero={prep.sansNumero ? "Sans numéro, référence interne attribuée à l'émission" : "Numéro attribué à l'émission"} date={date} echeance={echeance} client={prep.client} identifiants={prep.clientIdentifiants}
                  projet={`${prep.code} · ${prep.libelle}`} lignes={calcul.lignes} totalHT={calcul.totalHT} acompte={calcul.acompte} tauxTva={prep.tauxTva} acompteSeul={false} parPoutres={prep.bons.some((b) => choix.includes(b.id) && b.parPoutres)} />
                <p className="mt-1.5 text-[12px] text-attenue">Une fois émise, la facture ne peut plus être modifiée ni supprimée. Une erreur se corrige par un avoir.</p>
              </div>
            </>
          )}
        </div>
      )}
    </Sheet>
  );
}

/** Pièce sans numéro dans une liste : badge, référence interne et, si le numéro se saisit à la main, lien « Saisir le numéro ». */
export function NumeroSans({ reference, saisir, onSaisir }: { reference: string; saisir: boolean; onSaisir: () => void }) {
  const { user } = useAuth();
  const ecritFactures = !useFicheFermee() && peutEcrire(user, "facturation");
  return (
    <div>
      <span className="rounded bg-orange-fond px-1.5 py-0.5 text-[12px] font-semibold text-orange-texte">Sans numéro</span>
      <div className="mt-0.5 font-display text-[12px] text-secondaire">Réf. interne {reference}</div>
      {saisir && ecritFactures && (
        <button type="button" className="mt-0.5 cursor-pointer text-[12px] font-semibold text-marine hover:underline" onClick={(e) => { e.stopPropagation(); onSaisir(); }}>Saisir le numéro</button>
      )}
    </div>
  );
}

/** Numéro d'une facture dans les listes : « Sans numéro » et sa référence interne tant que le numéro définitif n'est pas porté. */
export function NumeroFacture({ f, onSaisir }: { f: Facture; onSaisir: () => void }) {
  if (!f.sansNumero) return <div className="font-display font-bold text-marine">{f.numero}</div>;
  return <NumeroSans reference={f.numero} saisir={f.numerotationManuelle && f.statut !== "annulee"} onSaisir={onSaisir} />;
}

/**
 * Numérotation d'une pièce émise sans numéro. Société à numérotation manuelle (BECOMAR, décision du 2026-12-17) : le numéro se saisit,
 * unique par société et par type de pièce, puis il est figé. Autre société (pièce restée sans numéro après une réaffectation) : numéro du compteur.
 */
function SaisieNumero({ piece, url, manuelle, annee, onChange }: { piece: "facture" | "avoir"; url: string; manuelle: boolean; annee: string; onChange: (f: Facture) => void }) {
  const [ouvert, setOuvert] = useState(false);
  const [numero, setNumero] = useState("");
  const [confirmer, setConfirmer] = useState(false);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const de = piece === "facture" ? "de la facture" : "de l'avoir";
  const fermer = () => { setOuvert(false); setConfirmer(false); setNumero(""); setErreur(""); };
  const valider = async () => {
    setEnvoi(true); setErreur("");
    try { onChange(await api<Facture>(`${url}/numeroter`, { method: "POST", body: JSON.stringify(manuelle ? { numero: numero.trim() } : {}) })); fermer(); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Numérotation impossible."); setConfirmer(false); }
    finally { setEnvoi(false); }
  };
  if (!ouvert) return <Button className="mt-3" size="sm" onClick={() => setOuvert(true)}>{manuelle ? "Saisir le numéro" : "Attribuer le numéro"}</Button>;
  return (
    <div className="mt-3">
      {manuelle ? (
        <div className="flex flex-wrap items-end gap-2">
          <Field label={`Numéro ${de}`} required className="w-56">
            <Input autoFocus maxLength={20} value={numero} disabled={confirmer} placeholder="Numéro définitif" onChange={(e) => setNumero(e.target.value)} />
          </Field>
          {!confirmer ? (
            <>
              <Button size="sm" variant="outline" onClick={fermer}>Fermer</Button>
              <Button size="sm" disabled={!numero.trim()} onClick={() => setConfirmer(true)}>Enregistrer</Button>
            </>
          ) : (
            <>
              <Button size="sm" variant="outline" onClick={() => setConfirmer(false)}>Corriger</Button>
              <Button size="sm" disabled={envoi} onClick={valider}>{envoi ? "Enregistrement..." : `Confirmer ${numero.trim()}`}</Button>
            </>
          )}
          <p className="w-full text-[12px] text-secondaire">
            {confirmer ? `Le numéro ${numero.trim()} sera porté par ${piece === "facture" ? "la facture" : "l'avoir"}, sans retour possible.` : "Saisissez le numéro tenu par la société : il doit être unique et ne se modifie plus ensuite."}
          </p>
        </div>
      ) : (
        <div className="flex flex-wrap items-center gap-2 text-[13px]">
          <span>Le prochain numéro {piece === "facture" ? "FAC" : "AV"} de l&apos;année {annee} sera attribué, sans retour possible.</span>
          <Button size="sm" variant="outline" onClick={fermer}>Annuler</Button>
          <Button size="sm" disabled={envoi} onClick={valider}>{envoi ? "Attribution..." : "Confirmer"}</Button>
        </div>
      )}
      {erreur && <div role="alert" className="mt-2 rounded-lg bg-rouge-fond px-3 py-2 text-[12px] text-rouge-texte">{erreur}</div>}
    </div>
  );
}

/** Encadré d'une facture émise sans numéro, avec la saisie (ou l'attribution) de son numéro définitif. */
function NumeroterFacture({ facture, onChange }: { facture: Facture; onChange: (f: Facture) => void }) {
  const { user } = useAuth();
  const ecritFactures = !useFicheFermee() && peutEcrire(user, "facturation");
  const annulee = facture.statut === "annulee";
  return (
    <div className="mb-4 rounded-lg border border-orange-texte/30 bg-orange-fond p-4 text-[13px]">
      <div className="font-semibold text-orange-texte">Facture émise sans numéro · référence interne {facture.numero}</div>
      <p className="mt-1 text-secondaire">
        Elle s&apos;imprime sans information juridique, avec seulement le nom de la société en en-tête. Paiements, avoirs et recouvrement s&apos;appliquent normalement.
        {annulee ? " Annulée par un avoir total, elle ne reçoit plus de numéro." : " Une fois le numéro porté, l'impression devient complète (en-tête, mentions et pied de page)."}
      </p>
      {!annulee && ecritFactures && <SaisieNumero piece="facture" url={`/factures/${facture.id}`} manuelle={facture.numerotationManuelle} annee={facture.dateFacture.slice(0, 4)} onChange={onChange} />}
    </div>
  );
}

/** Saisie des réajustements de surface avant l'émission : une ligne par dalle, en plus ou en moins, type et motif obligatoires. */
function ReajustementsSaisie({ lignes, types, valeurs, onChange }: {
  lignes: LigneBon[]; types: { code: string; libelle: string }[]; valeurs: Record<string, SaisieReajustement>; onChange: (v: Record<string, SaisieReajustement>) => void;
}) {
  const auM2 = lignes.filter((l) => l.prixM2 !== null && !l.auForfait);
  if (auM2.length === 0) return null;
  const maj = (id: string, v: SaisieReajustement | null) => {
    const n = { ...valeurs };
    if (v) n[id] = v; else delete n[id];
    onChange(n);
  };
  const ecarts = auM2.filter((l) => l.ecartDalle !== 0).length;
  return (
    <div>
      <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Surface facturée et réajustement (facultatif)</div>
      {ecarts > 0 && <p className="mb-1.5 text-[12px] text-orange-texte">La surface d&apos;exécution du bon diffère de celle de la dalle sur {ecarts} dalle(s) : vérifiez avant d&apos;émettre.</p>}
      <ul className="divide-y divide-bordure rounded-lg border border-bordure">
        {auM2.map((l) => {
          const v = valeurs[l.dalleId];
          const s = v ? lireNombre(v.surface) : null;
          return (
            <li key={l.dalleId} className="px-3 py-2.5 text-[13px]">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span><span className="block"><NomDalle enLigne reference={l.reference} emplacement={l.emplacement} /></span>{formatNombre(l.surface)} m² au bon (exécution)
                  {l.ecartDalle !== 0 && <span className="text-orange-texte"> · dalle {formatNombre(l.surfaceDalle)} m², écart {l.ecartDalle > 0 ? "+" : "−"} {formatNombre(Math.abs(l.ecartDalle))} m²</span>}</span>
                {v
                  ? <button type="button" className="cursor-pointer text-[12px] font-semibold text-rouge-texte hover:underline" onClick={() => maj(l.dalleId, null)}>Retirer le réajustement</button>
                  : <button type="button" className="cursor-pointer text-[12px] font-semibold text-marine hover:underline"
                    onClick={() => maj(l.dalleId, { surface: String(l.ecartDalle !== 0 ? l.surfaceDalle : l.surface).replace(".", ","), type: types[0]?.code ?? "", motif: "" })}>Réajuster la surface</button>}
              </div>
              {v && (
                <div className="mt-2 grid gap-2 sm:grid-cols-[8rem_12rem_1fr]">
                  <Field label="Surface facturée, m²" required><Input inputMode="decimal" value={v.surface} onChange={(e) => maj(l.dalleId, { ...v, surface: filtrerDecimal(e.target.value) })} /></Field>
                  <Field label="Type" required>
                    <Select value={v.type} onChange={(e) => maj(l.dalleId, { ...v, type: e.target.value })}>{types.map((t) => <option key={t.code} value={t.code}>{t.libelle}</option>)}</Select>
                  </Field>
                  <Field label="Motif" required><Input value={v.motif} maxLength={500} onChange={(e) => maj(l.dalleId, { ...v, motif: e.target.value })} /></Field>
                  {s !== null && s > 0 && s !== l.surface && (
                    <p className="text-[12px] text-secondaire sm:col-span-3">Écart : {s > l.surface ? "+" : "−"} {formatNombre(Math.abs(s - l.surface))} m², soit {formatDH(montantDe(l.prixM2 ?? 0, s) - montantDe(l.prixM2 ?? 0, l.surface))} HT.</p>
                  )}
                </div>
              )}
            </li>
          );
        })}
      </ul>
      <p className="mt-1.5 text-[12px] text-attenue">Le réajustement change le montant de la ligne et l&apos;acompte déduit ; il est tracé (qui, quand, surface du bon et surface facturée). Le motif reste à l&apos;écran, il n&apos;est pas imprimé.</p>
    </div>
  );
}

/** Réajustements de surface d'une facture émise : historique figé avec la facture. */
function HistoriqueReajustements({ liste }: { liste: Reajustement[] }) {
  if (liste.length === 0) return null;
  return (
    <div className="mt-4">
      <h3 className="mb-2 font-display font-bold">Réajustements de surface</h3>
      <ul className="divide-y divide-bordure rounded-lg border border-bordure">
        {liste.map((r) => (
          <li key={r.reference} className="px-3 py-2.5 text-[13px]">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span><span className="block"><NomDalle enLigne reference={r.reference} emplacement={r.emplacement} /></span>{formatNombre(r.surfaceOrigine)} m² → {formatNombre(r.surfaceReajustee)} m²
                <span className={cn("ml-1 font-semibold", r.ecart > 0 ? "text-vert-texte" : "text-rouge-texte")}>({r.ecart > 0 ? "+" : "−"} {formatNombre(Math.abs(r.ecart))} m²)</span></span>
              <Badge ton="neutre">{r.typeLabel}</Badge>
            </div>
            <div className="text-[12px] text-secondaire">{r.motif} · par {r.par} le {formatDateHeure(r.le)}</div>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** Règlement d'une facture : imputé depuis les paiements de ses dalles, saisis sur le projet. */
function Reglements({ facture }: { facture: Facture }) {
  const liste = facture.encaissements ?? [];
  return (
    <div className="mt-6">
      <div className="mb-3 flex items-center justify-between gap-3">
        <h3 className="font-display font-bold">Règlements</h3>
        <Badge ton={TON[facture.statut] ?? "neutre"}>{facture.statutLabel}</Badge>
      </div>
      <div className="mb-4 grid grid-cols-3 gap-3 text-[13px]">
        {([[facture.avoirsTTC > 0 ? "Dû après avoirs" : "Total TTC", facture.du, ""], ["Réglé", facture.regle, "text-vert-texte"], ["Reste à payer", Math.max(0, facture.reste), facture.reste > 0 ? "" : "text-vert-texte"]] as [string, number, string][]).map(([l, v, c]) => (
          <div key={l} className="rounded-lg border border-bordure px-3 py-2"><div className="text-secondaire">{l}</div><div className={cn("font-display font-bold", c)}>{formatDH(v)}</div></div>
        ))}
      </div>
      {facture.effetsEnAttente > 0 && <p className="mb-4 text-[12px] text-orange-texte">Effets en attente d&apos;échéance : {formatDH(facture.effetsEnAttente)}. Ils seront comptés comme réglés à leur date d&apos;échéance.</p>}
      <p className="mb-3 text-[12px] text-secondaire">
        Les paiements se saisissent sur le projet, par dalle (onglet « Paiements et dépenses ») ; ils sont imputés aux factures de leurs dalles, les plus anciennes d&apos;abord.{" "}
        <a href={`/projets/${facture.projetId}#paiements`} className="font-semibold text-marine hover:underline">Ouvrir les paiements du projet</a>
      </p>
      {liste.length === 0 ? <p className="text-[13px] text-secondaire">Aucun paiement reçu sur les dalles de cette facture.</p> : (
        <ul className="divide-y divide-bordure rounded-lg border border-bordure">
          {liste.map((e) => (
            <li key={e.id} className="px-3 py-2.5 text-[13px]">
              <div className="flex items-center justify-between gap-3">
                <div className={cn(e.annule && "text-attenue line-through")}>
                  <span className="font-display">{formatDate(e.datePaiement)}</span> · <span className="font-semibold">{e.remboursement ? `Remboursement, ${e.modeLabel.toLowerCase()}` : e.modeLabel}</span>
                  {e.reference ? ` · ${e.reference}` : ""}{e.numeroRecu ? ` · ${e.numeroRecu}` : ""}
                </div>
                <div className="flex items-center gap-3">
                  <span className={cn("whitespace-nowrap font-display font-bold", e.annule && "text-attenue line-through", e.enAttente && "text-orange-texte")}>{formatDH(e.remboursement ? -e.montant : e.montant)}</span>
                  {e.numeroRecu && <a href={`/api/encaissements/${e.id}/recu`} target="_blank" rel="noreferrer" className="text-[12px] font-semibold text-marine hover:underline">Reçu</a>}
                </div>
              </div>
              {e.dalles && e.dalles.length > 0 && <div className="text-[12px] text-secondaire">{e.dalles.map((x) => `${citerDalle(x)} : ${formatDH(x.montant)}`).join(" · ")}</div>}
              {e.annule && <div className="text-[12px] text-attenue">Annulé par {e.annulePar} : {e.motifAnnulation}</div>}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function Avoirs({ facture, onChange }: { facture: Facture; onChange: (f: Facture) => void }) {
  const ferme = useFicheFermee();
  const [ouvert, setOuvert] = useState(false);
  const [total, setTotal] = useState(true);
  const [montant, setMontant] = useState("");
  const [date, setDate] = useState(iso(new Date()));
  const [motif, setMotif] = useState("");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const liste = facture.avoirs ?? [];
  const annulee = facture.statut === "annulee";
  const { user } = useAuth();
  const ecritFactures = !useFicheFermee() && peutEcrire(user, "facturation");
  const peutAnnuler = !!user && ANNULATION_AVOIR.includes(user.role);
  const [aAnnuler, setAAnnuler] = useState<string | null>(null);
  const [aSigner, setASigner] = useState<string | null>(null);
  const [motifAnnulation, setMotifAnnulation] = useState("");
  const [erreurAnnulation, setErreurAnnulation] = useState("");
  const annuler = async () => {
    setErreurAnnulation("");
    try { onChange(await api<Facture>(`/avoirs/${aAnnuler}/annuler`, { method: "POST", body: JSON.stringify({ motif: motifAnnulation }) })); setAAnnuler(null); }
    catch (e) { setErreurAnnulation(e instanceof ApiError ? e.message : "Annulation impossible."); }
  };

  const emettre = async () => {
    setEnvoi(true); setErreur("");
    try {
      onChange(await api<Facture>(`/factures/${facture.id}/avoirs`, { method: "POST", body: JSON.stringify({ total, montantHT: total ? null : lireNombre(montant), dateAvoir: date, motif }) }));
      setOuvert(false); setMotif(""); setMontant("");
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Émission impossible."); }
    finally { setEnvoi(false); }
  };
  const ht = lireNombre(montant) ?? 0;

  return (
    <div className="mt-6">
      <div className="mb-3 flex items-center justify-between gap-3">
        <h3 className="font-display font-bold">Avoirs</h3>
        {!annulee && !ouvert && !ferme && <Button variant="outline" size="sm" onClick={() => setOuvert(true)}>Émettre un avoir</Button>}
      </div>
      {liste.length === 0 && !ouvert && <p className="text-[13px] text-secondaire">Aucun avoir sur cette facture.</p>}
      {liste.length > 0 && (
        <ul className="divide-y divide-bordure rounded-lg border border-bordure">
          {liste.map((a) => (
            <li key={a.id} className="px-3 py-2.5 text-[13px]">
              <div className="flex items-center justify-between gap-3">
                <div className={cn(a.annule && "text-attenue line-through")}>
                  {a.sansNumero
                    ? <><span className="rounded bg-orange-fond px-1.5 py-0.5 text-[12px] font-semibold text-orange-texte">Sans numéro</span> <span className="font-display text-secondaire">réf. {a.numero}</span></>
                    : <span className="font-display font-bold text-marine">{a.numero}</span>}
                  {" "}· <span className="font-display">{formatDate(a.dateAvoir)}</span> · {a.total ? "avoir total" : "avoir partiel"}
                </div>
                <div className="flex items-center gap-3">
                  <span className={cn("whitespace-nowrap font-display font-bold", a.annule && "text-attenue line-through")}>{formatDH(-a.totalTTC)}</span>
                  {a.signePar
                    ? <a href={`/api/avoirs/${a.id}/pdf`} target="_blank" rel="noreferrer" className="text-[12px] font-semibold text-marine hover:underline">PDF</a>
                    : <button className="cursor-pointer text-[12px] font-semibold text-marine hover:underline" onClick={() => setASigner(aSigner === a.id ? null : a.id)}>Signer</button>}
                  {!a.annule && peutAnnuler && <button className="cursor-pointer text-[12px] font-semibold text-rouge-texte hover:underline" onClick={() => { setAAnnuler(a.id); setMotifAnnulation(""); setErreurAnnulation(""); }}>Annuler</button>}
                </div>
              </div>
              <div className="text-[12px] text-attenue">{a.motif} · {formatDH(a.montantHT)} HT, TVA {formatDH(a.tva)} · émis par {a.emisPar}{a.ancienNumero ? ` · ancien numéro ${a.ancienNumero}` : ""}{!a.sansNumero && a.referenceInterne && a.numeroteLe ? ` · émis sans numéro (${a.referenceInterne}), numéro porté le ${formatDateHeure(a.numeroteLe)} par ${a.numerotePar}` : ""}{a.signePar ? ` · signé par ${a.signePar}` : " · non signé"}{a.annule ? ` · annulé par ${a.annulePar} : ${a.motifAnnulation}` : ""}</div>
              {a.sansNumero && !a.annule && ecritFactures && (
                <SaisieNumero piece="avoir" url={`/avoirs/${a.id}`} manuelle={facture.numerotationManuelle} annee={a.dateAvoir.slice(0, 4)} onChange={onChange} />
              )}
              {aSigner === a.id && !a.signePar && <SignatureDoc signePar={null} signeLe={null} quoi="l'avoir" url={`/avoirs/${a.id}`} onSigne={(f) => { setASigner(null); onChange(f); }} />}
              {aAnnuler === a.id && (
                <div className="mt-2">
                  <div className="flex items-end gap-2">
                    <Field label="Motif de l'annulation" required className="flex-1"><Input autoFocus value={motifAnnulation} onChange={(ev) => setMotifAnnulation(ev.target.value)} /></Field>
                    <Button variant="outline" onClick={() => setAAnnuler(null)}>Fermer</Button>
                    <Button disabled={!motifAnnulation.trim()} onClick={annuler}>Confirmer</Button>
                  </div>
                  {erreurAnnulation && <div role="alert" className="mt-2 rounded-lg bg-rouge-fond px-3 py-2 text-[12px] text-rouge-texte">{erreurAnnulation}</div>}
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
      {annulee && <p className="mt-2 text-[12px] text-secondaire">Facture annulée par un avoir total : ses bons de livraison ou son acompte peuvent être refacturés.</p>}
      {ouvert && (
        <div className="mt-3 rounded-lg border border-bordure p-4">
          <div className="mb-3 flex gap-2">
            {([[true, "Avoir total"], [false, "Avoir partiel"]] as [boolean, string][]).map(([v, l]) => (
              <button key={l} aria-pressed={total === v} onClick={() => setTotal(v)}
                className={cn("cursor-pointer rounded-full border px-3.5 py-1.5 text-[13px] font-semibold", total === v ? "border-marine bg-marine text-white" : "border-bordure-forte bg-white hover:bg-fond")}>{l}</button>
            ))}
          </div>
          <div className="grid grid-cols-2 gap-3">
            <Field label="Date de l'avoir"><Input type="date" value={date} onChange={(e) => setDate(e.target.value)} /></Field>
            {total
              ? <Field label="Montant TTC"><Input disabled value={formatDH(facture.du)} /></Field>
              : <Field label="Montant hors taxes, en DH" required><Input inputMode="decimal" value={montant} onChange={(e) => setMontant(e.target.value)} /></Field>}
            <Field label="Motif" required className="col-span-2"><Input value={motif} onChange={(e) => setMotif(e.target.value)} /></Field>
          </div>
          <p className="mt-3 text-[12px] text-secondaire">
            {total
              ? "L'avoir total annule la facture. Ses bons de livraison, ou son acompte, redeviennent facturables."
              : ht > 0 ? `Soit ${formatDH(Math.round(ht * (100 + facture.tauxTva)) / 100)} TTC avec la TVA à ${formatNombre(facture.tauxTva)} %.` : "La TVA de la facture s'applique à l'avoir."}
            {" "}Un avoir émis ne se modifie pas.
          </p>
          {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
          <div className="mt-4 flex justify-end gap-2">
            <Button variant="outline" onClick={() => { setOuvert(false); setErreur(""); }}>Fermer</Button>
            <Button disabled={envoi || !motif.trim() || (!total && ht <= 0)} onClick={emettre}>Émettre l&apos;avoir</Button>
          </div>
        </div>
      )}
    </div>
  );
}

/** Signature électronique au nom de la personne connectée : tant qu'un document n'est pas signé, il ne peut être ni imprimé ni envoyé. */
function SignatureDoc({ signePar, signeLe, quoi, url, onSigne }: { signePar: string | null; signeLe: string | null; quoi: string; url: string; onSigne: (f: Facture) => void }) {
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  if (signePar) return (
    <div className="mt-3 flex flex-wrap items-center justify-between gap-3">
      <span className="text-[12px] text-secondaire">Signé électroniquement par {signePar}{signeLe ? ` le ${new Date(signeLe).toLocaleString("fr-FR", { dateStyle: "short", timeStyle: "short" })}` : ""}</span>
      <a href={`/api${url}/pdf`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2 rounded-lg border border-bordure-forte px-3.5 py-2 text-[13px] font-semibold hover:bg-fond"><FileDown size={15} />Télécharger en PDF</a>
    </div>
  );
  const signer = async () => {
    setEnvoi(true); setErreur("");
    try { onSigne(await api<Facture>(`${url}/signer`, { method: "POST", body: "{}" })); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Signature impossible."); }
    finally { setEnvoi(false); }
  };
  return (
    <div className="mt-3 rounded-lg border border-bordure bg-fond p-4">
      <div className="text-[13px] font-semibold">Signer {quoi}</div>
      <p className="text-[12px] text-secondaire">Un document se signe avant de pouvoir être imprimé ou envoyé. Votre nom, la date et un QR code de vérification y figureront. La signature ne s&apos;annule pas.</p>
      <Button className="mt-3" disabled={envoi} onClick={signer}>{envoi ? "Signature..." : `Signer ${quoi}`}</Button>
      {erreur && <div role="alert" className="mt-2 rounded-lg bg-rouge-fond px-3 py-2 text-[12px] text-rouge-texte">{erreur}</div>}
    </div>
  );
}
