"use client";

import { use, useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { AlertTriangle, ArrowLeft, Mail, MapPin, Phone } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth, voitMontants } from "@/lib/auth";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDate, formatDH, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { AttenteFiche } from "@/components/ui/attente";
import { Carte } from "../../tableau-de-bord/carte";
import { TauxPaiement } from "../../projets/[id]/paiements";
import { NomDalle } from "@/components/dalle";

type Indicateurs = {
  projets: number; projetsEnCours: number; dalles: number; dallesTerminees: number;
  surfaceTotale: number; surfaceCoulee: number; surfaceTerminee: number; tauxRealisation: number | null;
  contractuel: number; facture: number; encaisse: number; resteAPayer: number; effetsEnAttente: number;
  tauxRecouvrement: number | null; tauxPaiement: number | null; resteFactures: number;
  facturesEnRetard: number; montantEnRetard: number; chequesImpayes: number; montantImpaye: number;
  depenses: number; dernierPaiement: string | null;
};
type ProjetClient = {
  id: string; code: string; libelle: string; entite: string; statut: string | null; ville: string | null; typeLabel: string | null;
  dalles: number; surface: number; surfaceCoulee: number; surfaceTerminee: number; tauxRealisation: number | null;
  du: number; paye: number; reste: number; tauxPaiement: number | null;
};
type DalleNonSoldee = { projetId: string; projetCode: string; dalleId: string; reference: string; emplacement: string; etape: number; du: number; paye: number; effetsEnAttente: number; reste: number; taux: number | null };
type FactureClient = { id: string; numero: string; projetId: string; projetCode: string; date: string; echeance: string; du: number; regle: number; reste: number; statut: string; statutLabel: string };
type PaiementClient = { id: string; projetId: string; projetCode: string; date: string; modeLabel: string; montant: number; reference: string | null; banque: string | null; enAttente: boolean; annule: boolean; retourneImpaye: boolean; remboursement: boolean };
type Impaye = { id: string; projetId: string; projetCode: string; date: string; retourneLe: string | null; modeLabel: string; montant: number; reference: string | null; banque: string | null; motif: string | null };
type Synthese = {
  client: { id: string; nom: string; nature: string; identifiants: string | null; adresse: string | null; exonereTva: boolean };
  indicateurs: Indicateurs; projets: ProjetClient[]; dallesNonSoldees: DalleNonSoldee[]; factures: FactureClient[];
  paiements: PaiementClient[]; impayes: Impaye[];
  depenses: { parProjet: { projetCode: string; montant: number; nombre: number }[]; parCategorie: { categorie: string; montant: number }[] };
};
type Coordonnees = { supprime: boolean; ville: string | null; telephone: string | null; email: string | null; contacts: { nom: string; fonction: string | null; telephone: string | null; email: string | null }[] };

const STATUT_PROJET: Record<string, string> = { cree: "Créé", etude: "En étude", realisation: "En réalisation", termine: "Terminé" };
const TON_FACTURE: Record<string, "neutre" | "orange" | "vert" | "rouge"> = { payee: "vert", partielle: "orange", retard: "rouge", impayee: "neutre", annulee: "neutre" };
const pct = (n: number | null) => (n === null ? "-" : `${n.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} %`);

/** Barre d'avancement simple (réalisation) : surface terminée sur la surface totale. */
function Barre({ taux }: { taux: number | null }) {
  if (taux === null) return <span className="text-[12px] text-attenue">-</span>;
  return (
    <span className="inline-flex items-center gap-2" title={`${pct(taux)} de la surface à la réception finale`}>
      <span className="block h-1.5 w-20 overflow-hidden rounded-full bg-bordure">
        <span className={cn("block h-full", taux >= 100 ? "bg-[#1e9e58]" : "bg-marine")} style={{ width: `${Math.min(100, taux)}%` }} />
      </span>
      <span className="font-display text-[13px] font-semibold">{pct(taux)}</span>
    </span>
  );
}

type Onglet = "projets" | "dalles" | "factures" | "paiements" | "impayes" | "depenses";

/**
 * Fiche 360° d'un client : sa situation en un coup d'œil (réalisation, facturation, encaissements, impayés, dépenses),
 * puis le détail par projet, dalle, facture et règlement. Réservée aux rôles qui voient les montants.
 */
export default function FicheClient({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const { user } = useAuth();
  const [s, setS] = useState<Synthese | null>(null);
  const [coord, setCoord] = useState<Coordonnees | null>(null);
  const [erreur, setErreur] = useState("");
  const [onglet, setOnglet] = useState<Onglet>("projets");

  const charger = useCallback(() => {
    if (!voitMontants(user)) return;
    api<Synthese>(`/clients/${id}/synthese`).then(setS).catch((e) => setErreur(e instanceof ApiError ? e.message : "Fiche indisponible."));
    api<Coordonnees>(`/partenaires/${id}`).then(setCoord).catch(() => setCoord(null));
  }, [id, user]);
  useEffect(() => { charger(); }, [charger]);

  // Mises à jour en direct : le client, ses projets (dalles, factures, règlements, dépenses) et l'avancement des chantiers.
  const projetsIds = s?.projets.map((p) => `projet:${p.id}`) ?? [];
  useActualisation((sujets) => sujets.some((x) => x === `client:${id}` || x === "type:EtapeDalle" || projetsIds.includes(x)), charger, { forcer: true, delai: 1500 });

  if (user && !voitMontants(user)) return <p className="p-8 text-secondaire">La fiche 360° d&apos;un client est réservée aux fonctions qui voient les montants.</p>;
  if (erreur) return <p role="alert" className="p-8 text-rouge-texte">{erreur}</p>;
  if (!s) return <AttenteFiche />;

  const i = s.indicateurs;
  const onglets: { code: Onglet; label: string; nb: number; alerte?: boolean }[] = [
    { code: "projets", label: "Projets", nb: s.projets.length },
    { code: "dalles", label: "Dalles coulées non soldées", nb: s.dallesNonSoldees.length, alerte: s.dallesNonSoldees.length > 0 },
    { code: "factures", label: "Factures", nb: s.factures.length },
    { code: "paiements", label: "Règlements", nb: s.paiements.length },
    { code: "impayes", label: "Chèques impayés", nb: s.impayes.length, alerte: s.impayes.length > 0 },
    { code: "depenses", label: "Dépenses", nb: s.depenses.parProjet.reduce((n, x) => n + x.nombre, 0) },
  ];

  return (
    <div className="mx-auto max-w-[1200px] px-4 py-6 sm:px-6">
      <Link href="/clients" className="inline-flex items-center gap-1.5 text-[13px] font-semibold text-secondaire hover:text-marine"><ArrowLeft size={15} />Clients et partenaires</Link>

      <header className="mt-4 rounded-xl border border-bordure bg-white p-6">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <h1 className="text-2xl font-bold">{s.client.nom}</h1>
            <div className="mt-1 text-[13px] text-secondaire">
              {s.client.nature === "physique" ? "Personne physique" : s.client.nature === "morale" ? "Personne morale" : "Autre"}
              {s.client.identifiants ? ` · ${s.client.identifiants}` : ""}
            </div>
            {coord?.supprime && <Badge ton="rouge" className="mr-1.5 mt-2">Fiche supprimée</Badge>}
            {s.client.exonereTva && <Badge ton="orange" className="mt-2">Exonéré de TVA</Badge>}
          </div>
          <div className="space-y-1 text-[13px] text-secondaire">
            {(s.client.adresse || coord?.ville) && (
              <div className="flex items-center gap-2"><MapPin size={14} aria-hidden />
                {/* La ville n'est ajoutée que si l'adresse ne la contient pas déjà. */}
                {[s.client.adresse, coord?.ville && !(s.client.adresse ?? "").toLowerCase().includes(coord.ville.toLowerCase()) ? coord.ville : null].filter(Boolean).join(", ")}
              </div>
            )}
            {coord?.telephone && <div className="flex items-center gap-2"><Phone size={14} aria-hidden /><a className="hover:text-marine" href={`tel:${coord.telephone}`}>{coord.telephone}</a></div>}
            {coord?.email && <div className="flex items-center gap-2"><Mail size={14} aria-hidden /><a className="hover:text-marine" href={`mailto:${coord.email}`}>{coord.email}</a></div>}
          </div>
        </div>
        {coord && coord.contacts.length > 0 && (
          <div className="mt-4 flex flex-wrap gap-x-6 gap-y-1 border-t border-bordure pt-3 text-[13px]">
            {coord.contacts.map((c, n) => (
              <span key={n}><span className="font-semibold">{c.nom}</span>{c.fonction ? `, ${c.fonction}` : ""}{c.telephone ? ` · ${c.telephone}` : ""}</span>
            ))}
          </div>
        )}
      </header>

      {(i.chequesImpayes > 0 || i.facturesEnRetard > 0) && (
        <div role="alert" className="mt-4 flex items-start gap-3 rounded-xl border border-rouge-texte/20 bg-rouge-fond px-5 py-3 text-[14px] text-rouge-texte">
          <AlertTriangle size={18} className="mt-0.5 shrink-0" aria-hidden />
          <div>
            {i.chequesImpayes > 0 && <div>{i.chequesImpayes} chèque{i.chequesImpayes > 1 ? "s" : ""} ou effet{i.chequesImpayes > 1 ? "s" : ""} retourné{i.chequesImpayes > 1 ? "s" : ""} impayé{i.chequesImpayes > 1 ? "s" : ""}, pour {formatDH(i.montantImpaye)}.</div>}
            {i.facturesEnRetard > 0 && <div>{i.facturesEnRetard} facture{i.facturesEnRetard > 1 ? "s" : ""} en retard de paiement, {formatDH(i.montantEnRetard)} à recouvrer.</div>}
          </div>
        </div>
      )}

      <h2 className="mt-6 mb-3 text-[15px] font-bold">Situation</h2>
      <div className="grid grid-cols-2 gap-3 md:grid-cols-3 lg:grid-cols-5">
        <Carte label="Taux de réalisation" valeur={pct(i.tauxRealisation)} aide={`${formatSurface(i.surfaceTerminee)} terminés sur ${formatSurface(i.surfaceTotale)}`} />
        <Carte label="Taux de recouvrement" valeur={pct(i.tauxRecouvrement)} ton={i.tauxRecouvrement !== null && i.tauxRecouvrement < 80 ? "orange" : undefined} aide="Réglé sur facturé" />
        <Carte label="Encaissé" valeur={formatDH(i.encaisse)} aide={i.dernierPaiement ? `Dernier règlement le ${formatDate(i.dernierPaiement)}` : "Aucun règlement"} />
        <Carte label="Reste à payer" valeur={formatDH(i.resteAPayer)} ton={i.resteAPayer > 0 ? "orange" : undefined} aide={`Sur ${formatDH(i.contractuel)} des devis validés`} />
        <Carte label="Chèques impayés" valeur={formatDH(i.montantImpaye)} ton={i.chequesImpayes > 0 ? "rouge" : undefined} aide={`${i.chequesImpayes} retourné${i.chequesImpayes > 1 ? "s" : ""} par la banque`} />
        <Carte label="Facturé" valeur={formatDH(i.facture)} aide={`${formatDH(i.resteFactures)} reste à régler`} />
        <Carte label="Factures en retard" valeur={String(i.facturesEnRetard)} ton={i.facturesEnRetard > 0 ? "rouge" : undefined} aide={i.facturesEnRetard > 0 ? formatDH(i.montantEnRetard) : "Aucune"} />
        <Carte label="Effets en attente" valeur={formatDH(i.effetsEnAttente)} aide="Encaissés à leur échéance" />
        <Carte label="Projets" valeur={String(i.projets)} aide={`${i.projetsEnCours} en cours · ${i.dallesTerminees} dalle${i.dallesTerminees > 1 ? "s" : ""} terminée${i.dallesTerminees > 1 ? "s" : ""} sur ${i.dalles}`} />
        <Carte label="Dépenses des projets" valeur={formatDH(i.depenses)} aide={`Surface coulée : ${formatSurface(i.surfaceCoulee)}`} />
      </div>

      <div className="mt-8 flex gap-1 overflow-x-auto border-b border-bordure" role="tablist" aria-label="Détail du client">
        {onglets.map((o) => (
          <button key={o.code} role="tab" aria-selected={onglet === o.code} onClick={() => setOnglet(o.code)}
            className={cn("-mb-px flex shrink-0 cursor-pointer items-center gap-2 border-b-2 px-4 py-2.5 text-[14px] font-semibold",
              onglet === o.code ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {o.label}
            <span className={cn("rounded-full px-1.5 font-display text-[12px]", o.alerte ? "bg-rouge-fond text-rouge-texte" : "bg-neutre-fond text-neutre-texte")}>{o.nb}</span>
          </button>
        ))}
      </div>

      <section className="mt-4 overflow-x-auto rounded-xl border border-bordure bg-white">
        {onglet === "projets" && (s.projets.length === 0 ? <Vide texte="Aucun projet pour ce client." /> : (
          <table className="tableau-cartes w-full text-sm">
            <thead><tr className="border-b border-bordure text-left text-[12px] text-secondaire">
              <th className="px-4 py-3 font-semibold">Projet</th><th className="px-4 py-3 font-semibold">Statut</th>
              <th className="px-4 py-3 text-right font-semibold">Surface</th><th className="px-4 py-3 font-semibold">Réalisation</th>
              <th className="px-4 py-3 text-right font-semibold">Dû TTC</th><th className="px-4 py-3 text-right font-semibold">Reste</th><th className="px-4 py-3 font-semibold">Paiement</th>
            </tr></thead>
            <tbody>
              {s.projets.map((p) => (
                <tr key={p.id} className="border-b border-bordure last:border-0">
                  <td className="px-4 py-3">
                    <Link href={`/projets/${p.id}`} className="font-display font-semibold text-marine hover:underline">{p.code}</Link>
                    <div className="text-[12px] text-secondaire">{p.libelle}{p.ville ? ` · ${p.ville}` : ""}</div>
                  </td>
                  <td className="px-4 py-3 text-secondaire">{p.statut ? STATUT_PROJET[p.statut] ?? p.statut : "-"}</td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display">{formatSurface(p.surface)}<div className="text-[12px] text-attenue">{p.dalles} dalle{p.dalles > 1 ? "s" : ""}</div></td>
                  <td className="px-4 py-3"><Barre taux={p.tauxRealisation} /></td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display">{formatDH(p.du)}</td>
                  <td className={cn("whitespace-nowrap px-4 py-3 text-right font-display font-semibold", p.reste > 0 && "text-orange-texte")}>{formatDH(p.reste)}</td>
                  <td className="px-4 py-3">{p.du > 0 ? <TauxPaiement taux={p.tauxPaiement} /> : <span className="text-[12px] text-attenue">Pas de devis validé</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        ))}

        {onglet === "dalles" && (s.dallesNonSoldees.length === 0 ? <Vide texte="Toutes les dalles coulées sont entièrement payées." /> : (
          <table className="tableau-cartes w-full text-sm">
            <thead><tr className="border-b border-bordure text-left text-[12px] text-secondaire">
              <th className="px-4 py-3 font-semibold">Dalle</th><th className="px-4 py-3 font-semibold">Étape</th>
              <th className="px-4 py-3 text-right font-semibold">Dû TTC</th><th className="px-4 py-3 text-right font-semibold">Payé</th>
              <th className="px-4 py-3 text-right font-semibold">Reste</th><th className="px-4 py-3 font-semibold">Paiement</th>
            </tr></thead>
            <tbody>
              {s.dallesNonSoldees.map((d) => (
                <tr key={d.dalleId} className="border-b border-bordure last:border-0">
                  <td className="px-4 py-3">
                    <NomDalle href={`/projets/${d.projetId}`} reference={d.reference} emplacement={d.emplacement} />
                  </td>
                  <td className="px-4 py-3 text-secondaire">{d.etape >= 11 ? "Terminée" : `Étape ${d.etape} sur 11`}</td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display">{formatDH(d.du)}</td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display">{formatDH(d.paye)}{d.effetsEnAttente > 0 && <div className="text-[12px] text-orange-texte">dont {formatDH(d.effetsEnAttente)} en effets</div>}</td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display font-semibold text-orange-texte">{formatDH(d.reste)}</td>
                  <td className="px-4 py-3"><TauxPaiement taux={d.taux} /></td>
                </tr>
              ))}
            </tbody>
          </table>
        ))}

        {onglet === "factures" && (s.factures.length === 0 ? <Vide texte="Aucune facture émise pour ce client." /> : (
          <table className="tableau-cartes w-full text-sm">
            <thead><tr className="border-b border-bordure text-left text-[12px] text-secondaire">
              <th className="px-4 py-3 font-semibold">Facture</th><th className="px-4 py-3 font-semibold">Date</th><th className="px-4 py-3 font-semibold">Échéance</th>
              <th className="px-4 py-3 text-right font-semibold">Montant TTC</th><th className="px-4 py-3 text-right font-semibold">Réglé</th>
              <th className="px-4 py-3 text-right font-semibold">Reste</th><th className="px-4 py-3 font-semibold">Statut</th>
            </tr></thead>
            <tbody>
              {s.factures.map((f) => (
                <tr key={f.id} className="border-b border-bordure last:border-0">
                  <td className="px-4 py-3"><span className="font-display font-semibold">{f.numero}</span><div className="text-[12px] text-secondaire">{f.projetCode}</div></td>
                  <td className="whitespace-nowrap px-4 py-3 font-display text-secondaire">{formatDate(f.date)}</td>
                  <td className={cn("whitespace-nowrap px-4 py-3 font-display", f.statut === "retard" ? "font-semibold text-rouge-texte" : "text-secondaire")}>{formatDate(f.echeance)}</td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display">{formatDH(f.du)}</td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display">{formatDH(f.regle)}</td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display font-semibold">{formatDH(f.reste)}</td>
                  <td className="px-4 py-3"><Badge ton={TON_FACTURE[f.statut] ?? "neutre"}>{f.statutLabel}</Badge></td>
                </tr>
              ))}
            </tbody>
          </table>
        ))}

        {onglet === "paiements" && (s.paiements.length === 0 ? <Vide texte="Aucun règlement reçu de ce client." /> : (
          <table className="tableau-cartes w-full text-sm">
            <thead><tr className="border-b border-bordure text-left text-[12px] text-secondaire">
              <th className="px-4 py-3 font-semibold">Date</th><th className="px-4 py-3 font-semibold">Mode</th><th className="px-4 py-3 font-semibold">Projet</th>
              <th className="px-4 py-3 text-right font-semibold">Montant</th><th className="px-4 py-3 font-semibold">État</th>
            </tr></thead>
            <tbody>
              {s.paiements.map((e) => (
                <tr key={e.id} className="border-b border-bordure last:border-0">
                  <td className="whitespace-nowrap px-4 py-3 font-display">{formatDate(e.date)}</td>
                  <td className="px-4 py-3">{e.remboursement ? `Remboursement, ${e.modeLabel.toLowerCase()}` : e.modeLabel}<div className="text-[12px] text-attenue">{[e.reference, e.banque].filter(Boolean).join(" · ")}</div></td>
                  <td className="px-4 py-3"><Link href={`/projets/${e.projetId}`} className="font-display text-marine hover:underline">{e.projetCode}</Link></td>
                  <td className={cn("whitespace-nowrap px-4 py-3 text-right font-display font-semibold", e.annule && "text-attenue line-through")}>{formatDH(e.montant)}</td>
                  <td className="px-4 py-3">
                    {e.retourneImpaye ? <Badge ton="rouge">Retourné impayé</Badge> : e.annule ? <Badge>Annulé</Badge> : e.enAttente ? <Badge ton="orange">En attente</Badge> : <Badge ton="vert">Encaissé</Badge>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        ))}

        {onglet === "impayes" && (s.impayes.length === 0 ? <Vide texte="Aucun chèque ni effet retourné impayé." /> : (
          <table className="tableau-cartes w-full text-sm">
            <thead><tr className="border-b border-bordure text-left text-[12px] text-secondaire">
              <th className="px-4 py-3 font-semibold">Retourné le</th><th className="px-4 py-3 font-semibold">Règlement</th><th className="px-4 py-3 font-semibold">Projet</th>
              <th className="px-4 py-3 text-right font-semibold">Montant</th><th className="px-4 py-3 font-semibold">Motif</th>
            </tr></thead>
            <tbody>
              {s.impayes.map((e) => (
                <tr key={e.id} className="border-b border-bordure last:border-0">
                  <td className="whitespace-nowrap px-4 py-3 font-display font-semibold text-rouge-texte">{formatDate(e.retourneLe)}</td>
                  <td className="px-4 py-3">{e.modeLabel} du {formatDate(e.date)}<div className="text-[12px] text-attenue">{[e.reference, e.banque].filter(Boolean).join(" · ")}</div></td>
                  <td className="px-4 py-3"><Link href={`/projets/${e.projetId}`} className="font-display text-marine hover:underline">{e.projetCode}</Link></td>
                  <td className="whitespace-nowrap px-4 py-3 text-right font-display font-semibold">{formatDH(e.montant)}</td>
                  {/* Le motif enregistré commence par « Chèque retourné impayé le ... : », déjà dit par les colonnes. */}
                  <td className="px-4 py-3 text-[13px] text-secondaire">{e.motif?.replace(/^.*? impayé le [0-9/]+ : /, "")}</td>
                </tr>
              ))}
            </tbody>
          </table>
        ))}

        {onglet === "depenses" && (s.depenses.parProjet.length === 0 ? <Vide texte="Aucune dépense sur les projets de ce client." /> : (
          <div className="grid gap-6 p-5 md:grid-cols-2">
            <Repartition titre="Par projet" lignes={s.depenses.parProjet.map((x) => ({ label: x.projetCode, montant: x.montant, detail: `${x.nombre} dépense${x.nombre > 1 ? "s" : ""}` }))} />
            <Repartition titre="Par catégorie" lignes={s.depenses.parCategorie.map((x) => ({ label: x.categorie, montant: x.montant }))} />
          </div>
        ))}
      </section>
    </div>
  );
}

function Vide({ texte }: { texte: string }) {
  return <p className="px-5 py-8 text-center text-[14px] text-secondaire">{texte}</p>;
}

/** Répartition d'un total en barres horizontales proportionnelles. */
function Repartition({ titre, lignes }: { titre: string; lignes: { label: string; montant: number; detail?: string }[] }) {
  const max = Math.max(...lignes.map((l) => l.montant), 1);
  return (
    <div>
      <h3 className="mb-3 text-[13px] font-semibold text-secondaire">{titre}</h3>
      <ul className="space-y-2.5">
        {lignes.map((l) => (
          <li key={l.label}>
            <div className="flex items-baseline justify-between gap-3 text-[13px]">
              <span className="font-semibold">{l.label}{l.detail && <span className="ml-2 font-normal text-attenue">{l.detail}</span>}</span>
              <span className="font-display font-semibold">{formatDH(l.montant)}</span>
            </div>
            <span className="mt-1 block h-1.5 overflow-hidden rounded-full bg-neutre-fond"><span className="block h-full bg-marine" style={{ width: `${(l.montant / max) * 100}%` }} /></span>
          </li>
        ))}
      </ul>
    </div>
  );
}
