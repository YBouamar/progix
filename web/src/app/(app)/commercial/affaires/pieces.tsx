"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { FileText, Link2, Plus, Unlink } from "lucide-react";
import { api } from "@/lib/api";
import { peutEcrire, peutGererProjets, peutLire, useAuth } from "@/lib/auth";
import { cn, filtrerDecimal, formatDate, formatDH, formatSurface, lireNombre } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { BandeauMessage, Carte, texteErreur, useEnvoi } from "../parametres/utilitaires";
import { ETATS_LIEN, ETATS_PIECE, LIBELLES_TYPE_PIECE, MOIS, STATUTS_PROJET, type Candidats, type DetailAffaire, type LienLu, type PieceLue } from "./types";

/** État d'une pièce : une commande de vente « annule » est annulée (le devis de projet « annule » est rejeté). */
function EtatPiece({ p }: { p: { type: string; etat: string } }) {
  const e = p.type === "commande_vente"
    ? (p.etat === "annule" ? { label: "Annulée", ton: "rouge" as const } : { label: "En cours", ton: "orange" as const })
    : ETATS_PIECE[p.etat] ?? { label: p.etat, ton: "neutre" as const };
  return <Badge ton={e.ton}>{e.label}</Badge>;
}

/** Devis et commandes d'un lien, avec le devis signé et cacheté par le client quand il a été déposé (D8). */
function TablePieces({ affaireId, pieces }: { affaireId: string; pieces: PieceLue[] }) {
  if (pieces.length === 0) return <p className="mt-2 text-[13px] text-attenue">Aucun devis sorti du brouillon pour le moment.</p>;
  return (
    <div className="mt-3 overflow-x-auto">
      <table className="tableau-cartes w-full min-w-[620px] border-collapse text-[13px]">
        <thead>
          <tr className="border-b border-bordure text-left text-[12px] uppercase tracking-wide text-attenue">
            <th className="py-2 pr-3 font-semibold">Pièce</th><th className="py-2 pr-3 font-semibold">État</th>
            <th className="py-2 pr-3 text-right font-semibold">HT</th><th className="py-2 pr-3 text-right font-semibold">TTC</th>
            <th className="py-2 pr-3 font-semibold">Envoyé ou signé</th><th className="py-2 pr-3 font-semibold">Validé</th><th className="whitespace-nowrap py-2 font-semibold">Devis signé</th>
          </tr>
        </thead>
        <tbody>
          {pieces.map((p) => (
            <tr key={p.id} className="border-b border-bordure last:border-0">
              <td className="py-2 pr-3">
                <span className="font-display font-semibold">{p.numero}</span>
                {p.type === "devis" && p.version > 1 && <span className="text-attenue"> v{p.version}</span>}
                {p.type !== "devis" && <div className="text-[12px] text-attenue">{LIBELLES_TYPE_PIECE[p.type] ?? p.type}</div>}
              </td>
              <td className="py-2 pr-3"><EtatPiece p={p} /></td>
              <td className="whitespace-nowrap py-2 pr-3 text-right font-display">{formatDH(p.montantHT)}</td>
              <td className="whitespace-nowrap py-2 pr-3 text-right font-display">{formatDH(p.montantTTC)}</td>
              <td className="py-2 pr-3 text-secondaire">{formatDate(p.envoyeLe) || "-"}</td>
              <td className="py-2 pr-3 text-secondaire">{formatDate(p.valideLe) || "-"}</td>
              <td className="whitespace-nowrap py-2">
                {p.devisSigne ? (
                  <a href={`/api/commercial/affaires/${affaireId}/pieces/${p.id}/pdf`} target="_blank" rel="noopener noreferrer"
                    className="inline-flex items-center gap-1 font-semibold text-marine hover:underline">
                    <FileText className="h-3.5 w-3.5" aria-hidden />Télécharger
                  </a>
                ) : <span className="text-attenue">{p.type === "devis" && p.etat === "valide" ? "Non déposé" : "-"}</span>}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Un lien de l'affaire : projet (devis, commandé, livré) ou vente directe (devis, commandes et livraisons). */
function CarteLien({ affaireId, lien: l, peutRetirer, onRetirer }: { affaireId: string; lien: LienLu; peutRetirer: boolean; onRetirer: () => void }) {
  const { user } = useAuth();
  const actif = l.etat === "actif";
  const titre = l.type === "projet" ? l.projet?.code ?? l.numero : l.numero;
  return (
    <li className={cn("rounded-xl border p-4", actif ? "border-bordure" : "border-dashed border-bordure-forte bg-fond")}>
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <p className="flex flex-wrap items-center gap-2">
            <span className="text-[12px] font-semibold uppercase tracking-wide text-attenue">{LIBELLES_TYPE_PIECE[l.type] ?? l.type}</span>
            {l.type === "projet" && peutLire(user, "projets") && actif
              ? <Link href={`/projets/${l.cibleId}`} className="font-display font-bold text-marine hover:underline">{titre}</Link>
              : <span className="font-display font-bold">{titre}</span>}
            {!actif && <Badge ton={l.etat === "supprime" ? "neutre" : "orange"}>{ETATS_LIEN[l.etat] ?? l.etat}</Badge>}
          </p>
          {l.type === "projet" && (l.projet?.libelle ?? l.libelle) && (
            <p className="text-[13px] text-secondaire">{l.projet?.libelle ?? l.libelle}{l.projet?.ville ? ` · ${l.projet.ville}` : ""}</p>
          )}
          <p className="text-[12px] text-attenue">Lié{l.liePar ? ` par ${l.liePar}` : ""} le {formatDate(l.lieLe)}</p>
        </div>
        {peutRetirer && (
          <Button size="sm" variant="ghost" onClick={onRetirer}><Unlink className="h-3.5 w-3.5" aria-hidden />Retirer le lien</Button>
        )}
      </div>

      {l.type === "projet" && actif && (l.commande || l.livraisons) && (
        <dl className="mt-3 grid gap-3 text-[13px] sm:grid-cols-4">
          <div><dt className="text-[12px] text-attenue">Commandé HT</dt><dd className="font-display font-semibold">{l.commande ? formatDH(l.commande.netHT) : "-"}</dd></div>
          <div><dt className="text-[12px] text-attenue">Validé le</dt><dd className="font-semibold">{formatDate(l.commande?.premiereValidation) || "-"}</dd></div>
          <div><dt className="text-[12px] text-attenue">Livré HT</dt><dd className="font-display font-semibold">{l.livraisons ? formatDH(l.livraisons.livreHT) : "-"}</dd></div>
          <div>
            <dt className="text-[12px] text-attenue">Dalles livrées</dt>
            <dd className="font-semibold">{l.livraisons?.dallesLivrees ?? 0} sur {l.commande?.dalles ?? 0}</dd>
          </div>
        </dl>
      )}
      <TablePieces affaireId={affaireId} pieces={l.pieces} />
      {l.commandesVente.length > 0 && (
        <div className="mt-3 overflow-x-auto">
          <table className="tableau-cartes w-full min-w-[560px] border-collapse text-[13px]">
            <thead>
              <tr className="border-b border-bordure text-left text-[12px] uppercase tracking-wide text-attenue">
                <th className="py-2 pr-3 font-semibold">Commande</th><th className="py-2 pr-3 font-semibold">Date</th>
                <th className="py-2 pr-3 text-right font-semibold">Total HT</th><th className="py-2 pr-3 text-right font-semibold">Livré HT</th>
                <th className="py-2 pr-3 text-right font-semibold">Facturé HT</th><th className="py-2 font-semibold">Livraison</th>
              </tr>
            </thead>
            <tbody>
              {l.commandesVente.map((c) => (
                <tr key={c.id} className="border-b border-bordure last:border-0">
                  <td className="py-2 pr-3 font-display font-semibold">{c.numero}</td>
                  <td className="py-2 pr-3 text-secondaire">{formatDate(c.date)}</td>
                  <td className="whitespace-nowrap py-2 pr-3 text-right font-display">{formatDH(c.totalHT)}</td>
                  <td className="whitespace-nowrap py-2 pr-3 text-right font-display">{formatDH(c.livreHT)}</td>
                  <td className="whitespace-nowrap py-2 pr-3 text-right font-display">{formatDH(c.factureHT)}</td>
                  <td className="py-2">{c.etat === "annule" ? <Badge ton="rouge">Annulée</Badge> : c.entierementLivree ? <Badge ton="vert">Livrée</Badge> : <Badge ton="orange">En cours</Badge>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </li>
  );
}

/**
 * Pièces de l'affaire : liens vers un projet ou une vente directe, lecture des devis et commandes (brouillons masqués au technico-commercial),
 * devis signé téléchargeable, création du projet ou du devis de vente depuis l'affaire, lien d'une pièce existante du client.
 */
export function Pieces({ vue, recharger }: { vue: DetailAffaire; recharger: () => Promise<void> }) {
  const { user } = useAuth();
  const { affaire: a, fiche, droits, liens, pieces } = vue;
  const { envoi, message, agir } = useEnvoi(recharger);
  const [lier, setLier] = useState(false);
  const [retrait, setRetrait] = useState<LienLu | null>(null);
  const rattachee = !!fiche.partenaireId;
  const ouverte = a.statut !== "ratee";
  const creerProjet = rattachee && ouverte && peutGererProjets(user);
  const creerVente = rattachee && ouverte && peutEcrire(user, "negoce_devis");
  const sansProjet = !liens.some((l) => l.type === "projet");

  const resume = [
    pieces.remisLe && `devis remis le ${formatDate(pieces.remisLe)}`,
    pieces.accrocheeLe && `accrochée le ${formatDate(pieces.accrocheeLe)}`,
    pieces.commandes > 0 && `${pieces.commandes} commande${pieces.commandes > 1 ? "s" : ""}, ${pieces.livrees} entièrement livrée${pieces.livrees > 1 ? "s" : ""}`,
  ].filter(Boolean).join(" · ");

  return (
    <Carte titre={`Pièces liées (${liens.length})`}>
      <BandeauMessage message={message} />
      {(droits.peutLier || creerProjet || creerVente) && (
        <div className="-mt-1 mb-4 flex flex-wrap gap-2">
          {droits.peutLier && <Button size="sm" variant="outline" onClick={() => setLier(true)}><Link2 className="h-3.5 w-3.5" aria-hidden />Lier une pièce existante</Button>}
          {creerProjet && (
            <Button size="sm" variant="outline" asChild>
              <Link href={`/projets?nouveau=1&affaire=${a.id}`}><Plus className="h-3.5 w-3.5" aria-hidden />Créer le projet</Link>
            </Button>
          )}
          {creerVente && (
            <>
              <Button size="sm" variant="outline" asChild>
                <Link href={`/ventes-directes/devis?nouveau=devis&affaire=${a.id}`}><Plus className="h-3.5 w-3.5" aria-hidden />Devis de vente</Link>
              </Button>
              <Button size="sm" variant="outline" asChild>
                <Link href={`/ventes-directes/devis?nouveau=commandes&affaire=${a.id}`}><Plus className="h-3.5 w-3.5" aria-hidden />Commande de vente</Link>
              </Button>
            </>
          )}
        </div>
      )}
      {!rattachee && (
        <p className="mb-4 rounded-lg bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
          Ce prospect n&apos;est pas encore un client de PROGIX : <Link href={`/commercial/fiches/${fiche.id}`} className="font-semibold underline">rattachez sa fiche</Link> à
          un partenaire pour créer ou lier un projet, un devis ou une commande.
        </p>
      )}
      {a.etudeDemandeeLe && sansProjet && droits.peutLier && (
        <p className="mb-4 text-[13px] text-secondaire">Devis demandé : le projet créé à la validation de la demande se lie seul ; un projet créé autrement se retrouve avec « Lier une pièce existante ».</p>
      )}
      {resume && <p className="mb-3 text-[13px] text-secondaire">D&apos;après les pièces : {resume}.</p>}
      {liens.length === 0 ? (
        <p className="text-[13px] text-secondaire">
          Aucune pièce liée.{a.statut === "accrochee" || a.statut === "concretisee" ? " Le CA de cette affaire est estimé, à relier à un projet ou une commande." : ""}
        </p>
      ) : (
        <ul className="flex flex-col gap-3">
          {liens.map((l) => <CarteLien key={l.id} affaireId={a.id} lien={l} peutRetirer={droits.peutModifier} onRetirer={() => setRetrait(l)} />)}
        </ul>
      )}

      {lier && <LierPiece affaireId={a.id} onFermer={() => setLier(false)} onLie={async () => { setLier(false); await recharger(); }} />}
      <Modal open={!!retrait} onOpenChange={(o) => { if (!o && !envoi) setRetrait(null); }} title="Retirer ce lien ?"
        description={retrait ? `${LIBELLES_TYPE_PIECE[retrait.type] ?? retrait.type} ${retrait.numero ?? ""} ne comptera plus pour cette affaire ; son statut sera recalculé d'après les liens restants.` : ""}
        footer={<>
          <Button variant="outline" disabled={envoi} onClick={() => setRetrait(null)}>Annuler</Button>
          <Button variant="danger" disabled={envoi} onClick={async () => {
            const l = retrait!;
            if (await agir(() => api(`/commercial/affaires/${a.id}/liens/${l.id}`, { method: "DELETE" }), "Lien retiré.")) setRetrait(null);
          }}>{envoi ? "Retrait..." : "Retirer le lien"}</Button>
        </>} />
    </Carte>
  );
}

/** Pièces du client et de la société de l'affaire qui peuvent se lier (projets, commandes de vente), cherchées par le serveur. */
function LierPiece({ affaireId, onFermer, onLie }: { affaireId: string; onFermer: () => void; onLie: () => Promise<void> }) {
  const [candidats, setCandidats] = useState<Candidats | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState<string | null>(null);

  useEffect(() => {
    api<Candidats>(`/commercial/affaires/${affaireId}/candidats`).then(setCandidats).catch((e) => setErreur(texteErreur(e, "Les pièces n'ont pas pu être chargées.")));
  }, [affaireId]);

  const lier = async (type: string, cibleId: string) => {
    setEnvoi(cibleId); setErreur("");
    try {
      await api(`/commercial/affaires/${affaireId}/liens`, { method: "POST", body: JSON.stringify({ type, cibleId }) });
      await onLie();
    } catch (e) { setErreur(texteErreur(e, "Le lien n'a pas pu être créé.")); }
    finally { setEnvoi(null); }
  };

  const vide = candidats && candidats.projets.length === 0 && candidats.commandes.length === 0;
  return (
    <Modal open large onOpenChange={(o) => { if (!o && !envoi) onFermer(); }} title="Lier une pièce existante"
      description="Projets et commandes de vente du client, chez la société de l'affaire, qui ne sont liés à aucune affaire."
      footer={<Button variant="outline" disabled={!!envoi} onClick={onFermer}>Fermer</Button>}>
      {erreur && <div role="alert" className="mb-3 rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
      {!candidats ? (!erreur && <p role="status" className="text-[13px] text-secondaire">Chargement...</p>)
        : !candidats.rattachee ? <p className="text-[13px] text-secondaire">Rattachez d&apos;abord la fiche du prospect à un partenaire.</p>
        : vide ? <p className="text-[13px] text-secondaire">Aucune pièce de ce client n&apos;attend d&apos;être liée. Un devis de vente se lie à sa création depuis l&apos;affaire.</p>
        : (
          <div className="flex flex-col gap-4">
            {candidats.projets.length > 0 && (
              <section>
                <h3 className="mb-2 text-[13px] font-bold">Projets</h3>
                <ul className="flex flex-col gap-2">
                  {candidats.projets.map((p) => (
                    <li key={p.id} className="flex flex-wrap items-center gap-3 rounded-lg border border-bordure px-3 py-2">
                      <span className="min-w-0 flex-1">
                        <span className="font-display font-bold text-marine">{p.code}</span> <span className="font-semibold">{p.libelle}</span>
                        <span className="block text-[12px] text-secondaire">{[p.ville, formatSurface(p.surface), STATUTS_PROJET[p.statut] ?? p.statut].filter(Boolean).join(" · ")}</span>
                      </span>
                      <Button size="sm" disabled={!!envoi} onClick={() => lier("projet", p.id)}>{envoi === p.id ? "Lien..." : "Lier"}</Button>
                    </li>
                  ))}
                </ul>
              </section>
            )}
            {candidats.commandes.length > 0 && (
              <section>
                <h3 className="mb-2 text-[13px] font-bold">Commandes de vente</h3>
                <ul className="flex flex-col gap-2">
                  {candidats.commandes.map((c) => (
                    <li key={c.id} className="flex flex-wrap items-center gap-3 rounded-lg border border-bordure px-3 py-2">
                      <span className="min-w-0 flex-1">
                        <span className="font-display font-bold text-marine">{c.numero}</span>
                        <span className="block text-[12px] text-secondaire">{formatDate(c.date)} · {formatDH(c.totalHT)} HT</span>
                      </span>
                      <Button size="sm" disabled={!!envoi} onClick={() => lier("commande_vente", c.id)}>{envoi === c.id ? "Lien..." : "Lier"}</Button>
                    </li>
                  ))}
                </ul>
              </section>
            )}
          </div>
        )}
    </Modal>
  );
}

/** Mois proposés : les douze à venir, plus ceux déjà prévus en dehors. */
function moisProposes(existants: { annee: number; mois: number }[]) {
  const d = new Date();
  const liste: { annee: number; mois: number }[] = [];
  for (let i = 0; i < 12; i++) {
    const m = new Date(d.getFullYear(), d.getMonth() + i, 1);
    liste.push({ annee: m.getFullYear(), mois: m.getMonth() + 1 });
  }
  for (const e of existants) if (!liste.some((x) => x.annee === e.annee && x.mois === e.mois)) liste.push({ annee: e.annee, mois: e.mois });
  return liste.sort((x, y) => x.annee - y.annee || x.mois - y.mois);
}

const cleMois = (annee: number, mois: number) => `${annee}-${mois}`;

/**
 * Livraisons prévues HT par mois d'une affaire accrochée (règle d'Accroch') : elles alimentent le carnet. Un montant vide retire la prévision.
 * Le technico-commercial les règle sur ses affaires, la direction et la logistique sur toutes.
 */
export function LivraisonsPrevues({ vue, recharger }: { vue: DetailAffaire; recharger: () => Promise<void> }) {
  const { affaire: a, droits, livraisonsPrevues } = vue;
  const gagnee = a.statut === "accrochee" || a.statut === "concretisee";
  const { envoi, message, agir } = useEnvoi(recharger);
  const initial = () => Object.fromEntries(livraisonsPrevues.map((l) => [cleMois(l.annee, l.mois), String(l.montant).replace(".", ",")]));
  const [saisie, setSaisie] = useState<Record<string, string>>(initial);
  useEffect(() => { setSaisie(Object.fromEntries(livraisonsPrevues.map((l) => [cleMois(l.annee, l.mois), String(l.montant).replace(".", ",")]))); }, [livraisonsPrevues]);
  if (!gagnee && livraisonsPrevues.length === 0) return null;

  const modifiable = droits.peutPrevoir && gagnee;
  const mois = modifiable ? moisProposes(livraisonsPrevues) : livraisonsPrevues;
  const total = mois.reduce((s, m) => s + lireNombre(saisie[cleMois(m.annee, m.mois)] ?? ""), 0);

  const enregistrer = () => agir(() => api(`/commercial/affaires/${a.id}/livraisons-prevues`, {
    method: "PUT",
    body: JSON.stringify({ lignes: mois.map((m) => { const v = (saisie[cleMois(m.annee, m.mois)] ?? "").trim(); return { annee: m.annee, mois: m.mois, montant: v ? lireNombre(v) : null }; }) }),
  }), "Livraisons prévues enregistrées.");

  return (
    <Carte titre="Livraisons prévues" aide={gagnee ? "Montants HT par mois de livraison, repris par le carnet de commandes." : "Prévisions saisies quand l'affaire était accrochée."}>
      <BandeauMessage message={message} />
      {mois.length === 0 ? <p className="text-[13px] text-secondaire">Aucune livraison prévue.</p> : (
        <div className="grid gap-3 sm:grid-cols-3 xl:grid-cols-4">
          {mois.map((m) => {
            const k = cleMois(m.annee, m.mois);
            return (
              <label key={k} className="block">
                <span className="mb-1 block text-[12px] font-semibold capitalize text-secondaire">{MOIS[m.mois - 1]} {m.annee}</span>
                {modifiable
                  ? <Input inputMode="decimal" value={saisie[k] ?? ""} placeholder="0" onChange={(e) => setSaisie((s) => ({ ...s, [k]: filtrerDecimal(e.target.value, true) }))} />
                  : <span className="font-display text-sm font-semibold">{formatDH(lireNombre(saisie[k] ?? ""))}</span>}
              </label>
            );
          })}
        </div>
      )}
      <div className="mt-4 flex flex-wrap items-center justify-between gap-3">
        <p className="text-[13px] text-secondaire">Total prévu : <span className="font-display font-semibold text-texte">{formatDH(total)}</span> HT</p>
        {modifiable && <Button size="sm" disabled={envoi} onClick={enregistrer}>{envoi ? "Enregistrement..." : "Enregistrer les prévisions"}</Button>}
      </div>
    </Carte>
  );
}
