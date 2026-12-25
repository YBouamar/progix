"use client";

import { peut, peutEcrire, useAuth } from "@/lib/auth";
import { AvisActualisation, useActualisation } from "@/lib/temps-reel";
import { Fragment, use, useCallback, useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { ArrowLeft, ChevronDown, ChevronUp, FileDown, Plus, Trash2, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useRouter, useSearchParams } from "next/navigation";
import { cn, filtrerDecimal, formatDate, formatDateHeure, formatDH, formatNombre, lireNombre } from "@/lib/utils";
import { Modal } from "@/components/ui/modal";
import { Badge } from "@/components/ui/badge";
import { AttenteFiche } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { ForfaitProjet } from "../../projets/gestion-listes";
import { ImportDevis, type LigneImport } from "./import";
import { FichiersAdapt } from "./fichiers-adapt";
import { ImpressionDevis, type Controle } from "./impression";
import { Documents } from "@/components/documents";
import type { Adapt } from "../../projets/[id]/adapt";
import { arrondir, chiffrer, montantDe } from "@/lib/calcul-devis";
import { forfaitDe, TON_ETAT, type DevisDetail } from "../types";
import { ConfirmerSuppressionDevis } from "../suppression";
import { PropositionContrat } from "../../projets/[id]/proposition-contrat";
import { IconeRemarques, RemarquesCompactes, useRemarquesDalles } from "../../projets/[id]/remarques-dalles";

type LigneForm = { id: string; reference: string; emplacement: string; surface: string; ra: string; rp: string; rpm: string; commun: boolean; remise: string; sys: Record<number, { a: string; g: string }>; px: string; un: string; qt: string };
type EcheanceForm = { label: string; pct: string; retenue: boolean };
type Form = {
  variante: string; dateDevis: string; duree: string; ingenieurId: string; remise: string; motif: string; rpSaisi: string; remiseType: string;
  echeances: EcheanceForm[]; contrat: string; lignes: LigneForm[]; systemes: number[];
};

const fr = (n: number) => (n ? String(n).replace(".", ",") : "");
const ent = (n: number, d = 0) => n.toLocaleString("fr-FR", { minimumFractionDigits: d, maximumFractionDigits: d }).replace(/[  ]/g, " ");
/** Unités d'une ligne à prix libre (lot 5). */
const UNITES: [string, string][] = [["m2", "m²"], ["forfait", "Forfait"], ["ml", "Mètre linéaire"], ["u", "Unité"], ["h", "Heure"]];
/** Saisie d'une remise : deux décimales au plus. */
const filtrerRemise = (v: string) => filtrerDecimal(v).replace(/([.,]\d{2})\d+$/, "$1");
const CELL = "h-8 w-full min-w-0 rounded-md border border-bordure-forte bg-white px-2 text-right font-display text-[13px] focus:border-marine focus:outline-none disabled:border-transparent disabled:bg-transparent";

function versForm(d: DevisDetail): Form {
  const systemes = [...new Set(d.lignes.flatMap((l) => l.systemes.map((s) => s.torons)))].sort((a, b) => a - b);
  return {
    variante: d.variante ?? "", dateDevis: d.dateDevis, duree: String(d.dureeValidite), ingenieurId: d.ingenieurId ?? "",
    remiseType: d.remiseType ?? "m2", remise: fr(d.remiseType && d.remiseType !== "m2" ? d.remiseValeur ?? 0 : d.remiseM2) || "0", motif: d.remiseMotif ?? "", rpSaisi: fr(d.ratioPassifSaisi ?? 0),
    echeances: d.echeances.map((e) => ({ label: e.label, pct: fr(e.pourcentage), retenue: e.retenue })),
    contrat: d.modalitesContrat ?? "", systemes,
    lignes: d.lignes.map((l) => ({
      id: l.id, reference: l.reference, emplacement: l.emplacement, surface: fr(l.surface), ra: fr(l.ratioActif), rp: fr(l.ratioPassif), rpm: fr(l.ratioPassifMoyen ?? 0), commun: l.etageCommun, remise: fr(l.remiseM2),
      sys: Object.fromEntries(l.systemes.map((s) => [s.torons, { a: fr(s.ancrages), g: fr(s.gaine) }])),
      // Prix libre : le prix au m² saisi sur la zone.
      px: d.prixLibre ? fr(l.prixM2) : "", un: l.unite ?? "m2", qt: fr(l.quantite ?? 0),
    })),
  };
}

export default function DevisEditeur({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const [d, setD] = useState<DevisDetail | null>(null);
  const [f, setF] = useState<Form | null>(null);
  const [importOuvert, setImportOuvert] = useState(false);
  const [ingenieurs, setIngenieurs] = useState<{ id: string; nom: string }[]>([]);
  const [ouvert, setOuvert] = useState<string | null>(null);
  // Remise à reporter sur toutes les dalles : elles restent ajustables une par une ensuite.
  const [remiseTous, setRemiseTous] = useState("");
  const [nouveauSys, setNouveauSys] = useState("");
  const [erreurs, setErreurs] = useState<Record<string, string[]>>({});
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const [modifie, setModifie] = useState(false);
  const [annulation, setAnnulation] = useState<string | null>(null);
  const [validation, setValidation] = useState(false);
  // Devis tout juste validé : la génération du contrat est proposée à qui peut l'établir.
  const [contrat, setContrat] = useState(false);
  // Remarques du niveau devis : une icône et leur nombre à côté de chaque dalle, à l'étape du chiffrage.
  const remarques = useRemarquesDalles(d?.projetId, "devis");
  const dalleDe = (ligneId: string) => d?.lignes.find((x) => x.id === ligneId)?.dalleId;
  // Relecture interne : null, ou la décision en cours de saisie (validation, ou refus avec sa remarque).
  const [relecture, setRelecture] = useState<{ valide: boolean; remarque: string } | null>(null);
  const [suppression, setSuppression] = useState(false);
  const [documentsDevis, setDocumentsDevis] = useState(0);
  // Provenance : « projet » quand on arrive depuis l'onglet des devis de la fiche du projet ; sinon, depuis la liste des devis.
  const depuis = useSearchParams().get("depuis") === "projet" ? "projet" : "liste";
  // Étapes de la fiche : 1, fichiers ADAPT ; 2, chiffrage. Un brouillon pas encore chiffré s'ouvre sur les fichiers.
  const [etape, setEtape] = useState<1 | 2 | 3 | null>(null);
  // Données lues dans les fichiers ADAPT, par dalle : elles signalent dans le chiffrage ce qui a été modifié à la main.
  const [adapts, setAdapts] = useState<Record<string, Adapt>>({});
  const projetId = d?.projetId;
  const chargerAdapts = useCallback(() => {
    if (!projetId) return;
    api<{ dalles: { id: string; adapt: Adapt | null }[] }>(`/projets/${projetId}/dalles`)
      .then((r) => setAdapts(Object.fromEntries(r.dalles.filter((x) => x.adapt).map((x) => [x.id, x.adapt as Adapt])))).catch(() => undefined);
  }, [projetId]);
  useEffect(() => { chargerAdapts(); }, [chargerAdapts]);
  const router = useRouter();

  useEffect(() => {
    api<DevisDetail>(`/devis/${id}`).then((r) => { setD(r); setF(versForm(r)); })
      .catch((e) => setMessage({ ok: false, texte: e instanceof ApiError ? (e.status === 404 ? "Devis introuvable." : e.message) : "Chargement impossible." }));
    api<{ id: string; nom: string }[]>("/devis/ingenieurs").then(setIngenieurs).catch(() => undefined);
  }, [id]);

  // Mises à jour en direct : un enregistrement du devis (lignes, état, relecture, fichiers) par quelqu'un d'autre recharge la fiche ;
  // une saisie en cours non enregistrée n'est pas effacée, un avis propose d'actualiser.
  const { enAttente, actualiser } = useActualisation([`devis:${id}`, `cible:${id}`], (dIci) => {
    // Son propre enregistrement a déjà mis la fiche à jour.
    if (dIci) return;
    api<DevisDetail>(`/devis/${id}`).then((r) => { setD(r); setF(versForm(r)); setModifie(false); }).catch(() => undefined);
    chargerAdapts();
  }, { retenir: () => modifie });

  // Calcul en direct, identique à celui du serveur.
  // Les formules et le détail du calcul du prix sont réservés à la direction et au responsable administratif.
  const { user } = useAuth();
  // Formules : qui valide les devis (direction et responsable administratif dans les fonctions d'origine).
  const voitFormules = peut(user, "devis_validation");
  const calcul = useMemo(() => {
    if (!f || !d) return null;
    // Brouillon : forfait de la grille en vigueur selon la surface totale ; devis émis : forfait figé à son calcul.
    // Un forfait propre au projet remplace la grille.
    const forfaitPour = (surface: number) => d.prixLibre ? 0 : d.etat === "brouillon" && (d.forfaitPropre || d.forfaitType) ? (d.forfaitPropre || d.forfaitType)! : d.etat === "brouillon" && d.tranchesForfait.length > 0 ? forfaitDe(d.tranchesForfait, surface) : d.forfait;
    const c = chiffrer(f.lignes.map((l) => ({
      surface: lireNombre(l.surface), ratioActif: lireNombre(l.ra), remise: lireNombre(l.remise),
      systemes: f.systemes.map((t) => ({ torons: t, ancrages: lireNombre(l.sys[t]?.a ?? ""), gaine: lireNombre(l.sys[t]?.g ?? "") })),
    })), forfaitPour, d.exonereTva);
    const { forfait } = c;
    // Prix libre : seules les lignes au m² font la surface totale, sur laquelle porte la remise au m².
    const surfaceTotale = d.prixLibre ? arrondir(f.lignes.reduce((a, l) => a + (l.un === "m2" ? lireNombre(l.surface) : 0), 0)) : c.surfaceTotale;
    let totalLibre = 0, actif = 0, passif = 0, surfaceCommune = 0;
    const rows = f.lignes.map((l, i) => {
      const { surface: s, remise, prixNet, depasse, montantBrut } = c.rows[i];
      const ra = lireNombre(l.ra), rp = lireNombre(l.rp);
      // Prix libre (activité hors post-tension) : le prix saisi, sans formule, par la quantité de l'unité choisie.
      const prix = d.prixLibre ? arrondir(lireNombre(l.px)) : c.rows[i].prix;
      // Devis à l'ancien calcul : montants avant remise, la remise unique est retirée des totaux.
      const montant = d.prixLibre ? montantDe(prix, l.un !== "m2" ? lireNombre(l.qt) : s) : d.ancienCalcul ? montantBrut : c.rows[i].montantNet;
      let sa = 0, sg = 0;
      const detail: [string, string, boolean?][] = [];
      for (const t of f.systemes) {
        const a = lireNombre(l.sys[t]?.a ?? ""), g = lireNombre(l.sys[t]?.g ?? "");
        if (a > 0) { sa += a * 100 * t; detail.push([`Ancrages S${t} : ${ent(a)} × 100 × ${t}`, ent(a * 100 * t)]); }
        if (g > 0) { sg += g * 3 * t; detail.push([`Gaines S${t} : ${ent(g)} m × 3 × ${t}`, ent(g * 3 * t)]); }
      }
      const quotient = s > 0 ? (sa + sg) / s : 0;
      const act = ra * 12 * 1.05;
      const brut = quotient + act + forfait;
      actif += ra * s; totalLibre = arrondir(totalLibre + montant);
      // Ratio passif moyen : étages communs seulement, avec le ratio saisi pour l'offre, sinon celui d'ADAPT.
      if (l.commun) { passif += (lireNombre(l.rpm) || rp) * s; surfaceCommune += s; }
      detail.push([`Somme ÷ surface : ${ent(sa + sg)} ÷ ${ent(s, 2)}`, ent(quotient, 2)]);
      detail.push([`Ratio actif : ${ent(ra, 1)} × 12 × 1,05`, ent(act, 2)]);
      detail.push([`Forfait (surface totale de ${ent(surfaceTotale, 2)} m²)`, ent(forfait, 2)]);
      detail.push([`ENT(${ent(brut, 2)}) + 1`, `${ent(prix)} DH/m²`, true]);
      const remisee = remise > 0 && !d.ancienCalcul;
      if (remisee) detail.push([`Prix net : ${ent(prix)} − ${ent(remise, 2)} de remise`, `${ent(prixNet, 2)} DH/m²`, true]);
      detail.push([`Montant HT : ${ent(s, 2)} m² × ${remisee ? ent(prixNet, 2) : ent(prix)} DH`, formatDH(montant), true]);
      detail.push([`Acier actif : ${ent(ra, 1)} kg/m² × ${ent(s, 2)} m²`, `${ent(ra * s)} kg`]);
      detail.push([`Acier passif : ${ent(rp, 1)} kg/m² × ${ent(s, 2)} m²`, `${ent(rp * s)} kg`]);
      return { id: l.id, prix, remise, prixNet, depasse, montant, detail };
    });
    // Prix libre : remise finale au m² sur la surface totale, en pourcentage du total hors taxe, ou d'un montant (même calcul que le serveur).
    const v = lireNombre(f.remise);
    const remiseBrute = f.remiseType === "pourcentage" ? Math.round(totalLibre * v) / 100 : f.remiseType === "montant" ? Math.round(v * 100) / 100 : Math.round(v * surfaceTotale * 100) / 100;
    const remiseLibre = Math.min(totalLibre, remiseBrute), netLibre = arrondir(totalLibre - remiseLibre), tvaLibre = d.exonereTva ? 0 : Math.round(netLibre * 20) / 100;
    // Un devis à l'ancien calcul garde les totaux de son émission.
    const totaux = d.ancienCalcul ? { totalHT: d.totalHT, remiseTotale: d.remiseTotale, netHT: d.netHT, tva: d.tva, ttc: d.totalTTC }
      : d.prixLibre ? { totalHT: totalLibre, remiseTotale: remiseLibre, netHT: netLibre, tva: tvaLibre, ttc: netLibre + tvaLibre } : c;
    const totalPct = f.echeances.reduce((a, e) => a + lireNombre(e.pct), 0);
    return {
      rows, surfaceTotale, forfait, totalHT: totaux.totalHT, remiseTotale: totaux.remiseTotale, netHT: totaux.netHT, tva: totaux.tva, ttc: totaux.ttc, totalPct,
      ratioActif: surfaceTotale > 0 ? actif / surfaceTotale : 0, ratioPassif: surfaceCommune > 0 ? passif / surfaceCommune : 0,
    };
  }, [f, d]);

  if (!d || !f || !calcul) {
    return <div><Retour depuis={depuis} projetId={d?.projetId} />{message ? <div role="alert" className="rounded-xl border border-bordure bg-white p-12 text-center text-secondaire">{message.texte}</div> : <AttenteFiche />}</div>;
  }

  // Lecture seule : devis émis, ou rôle qui consulte seulement (administrateur).
  const lecture = d.etat !== "brouillon" || !d.actions.modifier;
  const lectureTechnique = lecture;
  const maj = (patch: Partial<Form>) => { setF({ ...f, ...patch }); setModifie(true); setMessage(null); };
  // Report des lignes importées dans le brouillon : surface, ratios et systèmes de chaque dalle reconnue, les autres dalles restent telles quelles.
  const importer = (lignes: LigneImport[]) => {
    const systemes = [...new Set([...f.systemes, ...lignes.flatMap((l) => l.systemes.map((x) => x.torons))])].sort((a, b) => a - b);
    maj({
      systemes,
      lignes: f.lignes.map((l) => {
        const x = lignes.find((i) => i.id === l.id);
        if (!x) return l;
        return { ...l, surface: x.surface ? fr(x.surface) : l.surface, ra: fr(x.ratioActif ?? 0), rp: x.ratioPassif === null ? l.rp : fr(x.ratioPassif), remise: x.remiseM2 === null ? l.remise : fr(x.remiseM2), sys: Object.fromEntries(x.systemes.map((y) => [y.torons, { a: fr(y.ancrages), g: fr(y.gaine) }])) };
      }),
    });
    setImportOuvert(false);
    setMessage({ ok: true, texte: `${lignes.length} dalle(s) importée(s). Vérifiez puis enregistrez le brouillon.` });
  };
  const majLigne = (lid: string, patch: Partial<LigneForm>) => maj({ lignes: f.lignes.map((l) => (l.id === lid ? { ...l, ...patch } : l)) });
  const majSys = (l: LigneForm, t: number, k: "a" | "g", v: string) =>
    majLigne(l.id, { sys: { ...l.sys, [t]: { a: l.sys[t]?.a ?? "", g: l.sys[t]?.g ?? "", [k]: v } } });
  const majEch = (i: number, patch: Partial<EcheanceForm>) => maj({ echeances: f.echeances.map((e, j) => (j === i ? { ...e, ...patch } : e)) });

  // Types d'ancrage existants (S1, S2, S3, S4, S7, S9, S12, S15) pas encore dans la grille.
  const typesLibres = d.typesAncrage.filter((t) => !f.systemes.includes(t));
  const ajouterSysteme = () => {
    const n = parseInt(nouveauSys, 10);
    if (d.typesAncrage.includes(n) && !f.systemes.includes(n)) maj({ systemes: [...f.systemes, n].sort((a, b) => a - b) });
    setNouveauSys("");
  };
  const retirerSysteme = (t: number) => maj({
    systemes: f.systemes.filter((x) => x !== t),
    lignes: f.lignes.map((l) => { const sys = { ...l.sys }; delete sys[t]; return { ...l, sys }; }),
  });

  async function transition(chemin: string, corps?: object) {
    setEnvoi(true); setMessage(null);
    try {
      const r = await api<DevisDetail>(`/devis/${id}/${chemin}`, { method: "POST", body: JSON.stringify(corps ?? {}) });
      setAnnulation(null);
      if (r.id !== id) { router.push(`/devis/${r.id}${depuis === "projet" ? "?depuis=projet" : ""}`); return true; }
      setD(r); setF(versForm(r)); setModifie(false);
      return true;
    } catch (e) {
      setAnnulation(null);
      setMessage({ ok: false, texte: e instanceof ApiError ? e.message : "Action impossible." });
      return false;
    } finally {
      setEnvoi(false);
    }
  }

  // Le nombre de documents est relu à l'ouverture : des fichiers ont pu être déposés depuis le chargement de la fiche.
  async function ouvrirSuppression() {
    const frais = await api<DevisDetail>(`/devis/${id}`).catch(() => null);
    setDocumentsDevis(frais?.documents ?? d?.documents ?? 0);
    setSuppression(true);
  }

  async function supprimerBrouillon() {
    setEnvoi(true); setMessage(null);
    try {
      await api(`/devis/${id}`, { method: "DELETE" });
      router.push(depuis === "projet" && d ? `/projets/${d.projetId}#commercial` : "/devis");
    } catch (e) {
      setSuppression(false);
      setMessage({ ok: false, texte: e instanceof ApiError ? e.message : "Suppression impossible." });
      setEnvoi(false);
    }
  }

  async function enregistrer() {
    if (!f) return;
    setEnvoi(true); setErreurs({}); setMessage(null);
    try {
      const corps = JSON.stringify({
        variante: f.variante.trim() || null, dateDevis: f.dateDevis, dureeValidite: parseInt(f.duree, 10) || 0, ingenieurId: f.ingenieurId || null,
        remiseType: f.remiseType, remiseM2: f.remiseType === "m2" ? lireNombre(f.remise) : 0, remiseValeur: f.remiseType === "m2" ? null : lireNombre(f.remise), remiseMotif: f.motif, ratioPassifSaisi: lireNombre(f.rpSaisi) || null,
        echeances: f.echeances.map((e) => ({ label: e.label, pourcentage: lireNombre(e.pct), retenue: e.retenue })),
        modalitesContrat: f.contrat,
        lignes: f.lignes.map((l) => ({
          id: l.id, surface: lireNombre(l.surface), ratioActif: lireNombre(l.ra), ratioPassif: lireNombre(l.rp), ratioPassifMoyen: lireNombre(l.rpm) || null, etageCommun: l.commun, remiseM2: lireNombre(l.remise),
          systemes: f.systemes.map((t) => ({ torons: t, ancrages: lireNombre(l.sys[t]?.a ?? ""), gaine: lireNombre(l.sys[t]?.g ?? "") })),
          prixM2: d?.prixLibre ? lireNombre(l.px) : null,
          unite: d?.prixLibre ? l.un : null, quantite: d?.prixLibre && l.un !== "m2" ? lireNombre(l.qt) : null,
        })),
      });
      const r = await api<DevisDetail>(`/devis/${id}`, { method: "PUT", body: corps });
      setD(r); setF({ ...versForm(r), systemes: f.systemes }); setModifie(false);
      setMessage({ ok: true, texte: "Devis enregistré." });
    } catch (e) {
      if (e instanceof ApiError) {
        setErreurs(e.errors ?? {});
        setMessage({ ok: false, texte: e.errors ? Object.values(e.errors).flat().join(" ") : e.message });
      }
    } finally {
      setEnvoi(false);
    }
  }

  const echeance = f.dateDevis ? (() => { const x = new Date(f.dateDevis); x.setDate(x.getDate() + (parseInt(f.duree, 10) || 0)); return formatDate(x.toISOString()); })() : "";
  const pctOk = Math.abs(calcul.totalPct - 100) < 0.001;
  const aRetenue = f.echeances.some((e) => e.retenue);
  // Remise par dalle : colonnes toujours présentes pour la saisie, et sur un devis émis seulement s'il a une remise.
  const remisees = f.lignes.filter((l) => lireNombre(l.remise) > 0);
  // Remise unique du devis : prix libre (hors post-tension), ou devis émis avant la remise par dalle.
  const remiseUnique = d.ancienCalcul || d.prixLibre;
  const colRemise = !remiseUnique && (!lecture || remisees.length > 0);
  const sansRemise = remisees.length > 0 && !remiseUnique ? f.lignes.filter((l) => lireNombre(l.remise) <= 0) : [];
  const nbCols = 7 + f.systemes.length * 2 + 3 + (colRemise ? 2 : 0);
  // Ratio passif moyen de l'offre : saisi pour le devis, sinon la moyenne calculée sur les étages communs.
  // Même règle que le PDF : les dalles sans surface ne figurent pas sur le devis remis au client.
  const visibles = f.lignes.filter((l) => lireNombre(l.surface) > 0);
  const rpCommun = Math.round((lireNombre(f.rpSaisi) > 0 ? lireNombre(f.rpSaisi) : calcul.ratioPassif) * 100) / 100;
  const horsCommun = visibles.filter((l) => !l.commun).map((l) => `${l.emplacement || l.reference} : ${ent(lireNombre(l.rpm) || lireNombre(l.rp), 2)}`);
  const ratiosOffre = [...(visibles.some((l) => l.commun) ? [`${ent(rpCommun, 2)} kg/m²`] : []), ...horsCommun].join(" ; ") || "Aucun";
  const brouillon = d.etat === "brouillon";
  // Devis à prix libre : pas d'étape des fichiers ADAPT.
  const etapeVue = etape ?? (!brouillon ? 3 : d.actions.modifier && d.totalHT === 0 && !d.prixLibre ? 1 : 2);
  const nbAdapt = d.lignes.filter((l) => l.adapt).length;
  const etapes: { n: 1 | 2 | 3; titre: string; detail: string }[] = [
    { n: 1, titre: "Fichiers ADAPT", detail: nbAdapt === 0 ? "PTTotal et RebarTotal de chaque dalle" : `${nbAdapt} dalle${nbAdapt > 1 ? "s" : ""} sur ${d.lignes.length} avec des fichiers lus` },
    { n: 2, titre: "Chiffrage", detail: calcul.ttc > 0 ? `${formatDH(calcul.ttc)} TTC` : "Prix, remise, échéances" },
    { n: 3, titre: "Impression et envoi", detail: brouillon ? "Aperçu, contrôles, envoi" : d.signePar ? "Signé, prêt à imprimer" : d.etatLabel },
  ].filter((e) => !d.prixLibre || e.n !== 1) as { n: 1 | 2 | 3; titre: string; detail: string }[];

  // Valeur lue dans les fichiers ADAPT quand la saisie s'en écarte, sinon undefined.
  const adaptDe = (l: LigneForm) => adapts[d.lignes.find((x) => x.id === l.id)?.dalleId ?? ""];
  const ecart = (saisie: string, lue: number | undefined) => (lue !== undefined && Math.abs(lireNombre(saisie) - lue) > 0.0001 ? lue : undefined);
  const ecarts = (l: LigneForm) => {
    const a = adaptDe(l);
    const pt = !!a?.fichierPt, rebar = !!a?.fichierRebar;
    const types = pt ? [...new Set([...f.systemes, ...a!.systemes.map((x) => x.torons)])] : [];
    return {
      ra: ecart(l.ra, pt ? a!.ratioActif : undefined), rp: ecart(l.rp, rebar ? a!.ratioPassif : undefined),
      sys: Object.fromEntries(types.map((t) => {
        const lu = a!.systemes.find((x) => x.torons === t);
        return [t, { a: ecart(l.sys[t]?.a ?? "", lu?.ancrages ?? 0), g: ecart(l.sys[t]?.g ?? "", lu?.gaine ?? 0) }];
      })) as Record<number, { a?: number; g?: number }>,
    };
  };
  const parLigne = f.lignes.map(ecarts);
  const nbModifs = parLigne.reduce((n, e) => n + (e.ra !== undefined ? 1 : 0) + (e.rp !== undefined ? 1 : 0) + Object.values(e.sys).reduce((m, x) => m + (x.a !== undefined ? 1 : 0) + (x.g !== undefined ? 1 : 0), 0), 0);
  const avecAdapt = f.lignes.filter((l) => adaptDe(l)).length;
  const CELL_MODIF = "border-orange-texte bg-orange-fond/40";
  const Lu = ({ v, d: dec = 2 }: { v: number | undefined; d?: number }) => (v === undefined ? null : <div className="mt-0.5 whitespace-nowrap text-right text-[10px] text-orange-texte">ADAPT : {ent(v, dec)}</div>);

  // Contrôles avant envoi (étape 3). Les bloquants sont ceux que le serveur refuse aussi.
  const sansSurface = f.lignes.filter((l) => lireNombre(l.surface) <= 0);
  const sansActif = d.prixLibre ? [] : f.lignes.filter((l) => lireNombre(l.ra) <= 0);
  const sansRebar = d.prixLibre ? [] : f.lignes.filter((l) => { const a = adaptDe(l); return a ? !a.fichierRebar : lireNombre(l.rp) <= 0; });
  const sansPrix = d.prixLibre ? f.lignes.filter((l) => lireNombre(l.px) <= 0 || (l.un !== "m2" && lireNombre(l.qt) <= 0)) : [];
  const refs = (ls: LigneForm[]) => ls.map((l) => l.reference).join(", ");
  const controles: Controle[] = [
    sansSurface.length === 0 ? { niveau: "bon", texte: d.prixLibre ? "Toutes les zones ont une surface." : "Toutes les dalles ont une surface." } : { niveau: "bloquant", texte: `Surface à renseigner : ${refs(sansSurface)}.` },
    ...(d.prixLibre ? [sansPrix.length === 0 ? { niveau: "bon", texte: "Chaque zone a un prix et une quantité." } as Controle : { niveau: "a_voir", texte: `Prix ou quantité à zéro : ${refs(sansPrix)}. La zone figure quand même sur le devis remis au client, à 0 DH.` } as Controle] : []),
    pctOk ? { niveau: "bon", texte: "Les échéances font 100 %." } : { niveau: "bloquant", texte: `Les échéances font ${ent(calcul.totalPct, calcul.totalPct % 1 ? 2 : 0)} % : il faut 100 % pour envoyer.` },
    ...(modifie ? [{ niveau: "a_voir", texte: "Des modifications ne sont pas enregistrées : l'aperçu et l'envoi portent sur la version enregistrée." } as Controle] : []),
    ...(d.prixLibre ? [] : [sansActif.length === 0 ? { niveau: "bon", texte: "Chaque dalle a un ratio actif." } as Controle : { niveau: "a_voir", texte: `Ratio actif à zéro (PTTotal manquant ou non saisi) : ${refs(sansActif)}. Le prix est calculé sans acier actif.` } as Controle]),
    ...(sansRebar.length > 0 ? [{ niveau: "a_voir", texte: `RebarTotal manquant ou ratio passif à zéro : ${refs(sansRebar)}. Il n'empêche pas l'envoi.` } as Controle] : []),
    ...(nbModifs > 0 ? [{ niveau: "a_voir", texte: `${nbModifs} valeur${nbModifs > 1 ? "s" : ""} du chiffrage modifiée${nbModifs > 1 ? "s" : ""} à la main par rapport aux fichiers ADAPT.` } as Controle] : []),
    ...(sansRemise.length > 0 ? [{ niveau: "a_voir", texte: `Sans remise, alors que d'autres dalles en ont une : ${refs(sansRemise)}.` } as Controle] : []),
    ...(!f.ingenieurId ? [{ niveau: "a_voir", texte: "L'ingénieur du devis n'est pas renseigné." } as Controle] : []),
  ];

  return (
    <div className="pb-24">
      <Retour depuis={depuis} projetId={d?.projetId} />
      <AvisActualisation visible={enAttente} onActualiser={actualiser} sujet="ce devis" />
      <div className="rounded-xl border border-bordure bg-white p-6">
        <div className="flex flex-wrap items-center gap-2">
          <span className="font-display text-xl font-bold text-marine">{d.numero}</span>
          {d.variante && !(brouillon && d.actions.modifier) && <Badge ton="violet">{d.variante}</Badge>}
          <Badge>Version {d.version}</Badge>
          <Badge ton={TON_ETAT[d.etat] ?? "neutre"}>{d.etatLabel}</Badge>
          {d.exonereTva && <Badge ton="orange">Client exonéré de TVA</Badge>}
        </div>
        {brouillon && d.actions.modifier && f && (
          <div className="mt-2 max-w-md">
            <Input aria-label="Nom de la variante" placeholder="Nom de la variante (facultatif), par exemple « Sans mezzanine »" maxLength={80} value={f.variante} onChange={(e) => maj({ variante: e.target.value })} />
          </div>
        )}
        <div className="mt-1 text-secondaire">
          <Link href={`/projets/${d.projetId}`} className="font-semibold text-texte hover:text-marine">{d.projetCode} · {d.projet}</Link> · {d.client}
        </div>
        <div className="mt-3 flex flex-wrap items-center gap-2">
          <span className="mr-auto text-[13px] text-secondaire">
            {d.info}{d.alerte && <span className="font-semibold text-orange-texte"> · {d.alerte}</span>}
            {d.annuleMotif && <> · Motif : {d.annuleMotif}</>}
            {lecture && (d.etat === "brouillon" ? " · Consultation seule pour votre rôle" : " · Lecture seule")}
          </span>
          {d.actions.trame && <a href={`/api/devis/${d.id}/import/modele`} className="inline-flex h-8 items-center gap-1.5 rounded-lg border border-bordure-forte bg-white px-3 text-[13px] font-semibold hover:bg-fond"><FileDown size={14} />Trame de calcul Excel</a>}
          {d.actions.modifier && !d.prixLibre && <Button size="sm" variant="outline" onClick={() => setImportOuvert(true)}>Importer depuis Excel</Button>}
          {d.actions.valider && <Button size="sm" disabled={envoi} onClick={() => setValidation(true)}>Valider le devis</Button>}
          {d.actions.dupliquer && <Button size="sm" variant="outline" disabled={envoi} onClick={() => transition("dupliquer")}>Dupliquer le devis</Button>}
          {d.actions.nouvelleVersion && <Button size="sm" variant="outline" disabled={envoi} onClick={() => transition("nouvelle-version")}>Nouvelle version</Button>}
          {d.actions.rejeter && <Button size="sm" variant="outline" disabled={envoi} onClick={() => setAnnulation("")}>Rejeter le devis</Button>}
          {d.actions.supprimer && <Button size="sm" variant="outline" className="text-rouge-texte" disabled={envoi} onClick={ouvrirSuppression}><Trash2 size={14} aria-hidden />Supprimer le brouillon</Button>}
        </div>
        {brouillon && d.revue?.etat === "refusee" && (
          <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">
            <span className="font-semibold">Refusé à la relecture</span> par {d.revue.par}{d.revue.le ? ` le ${formatDate(d.revue.le)}` : ""}. Remarque : {d.revue.remarque}
            <div className="mt-0.5 text-secondaire">Corrigez le brouillon : une fois modifié, il repart en relecture (changer seulement son ingénieur ne suffit pas).</div>
          </div>
        )}
        {importOuvert && <ImportDevis devisId={d.id} onClose={() => setImportOuvert(false)} onImporter={importer} />}
        {/* Les deux dossiers du devis côte à côte (l'un sous l'autre sur un petit écran). */}
        <div className="grid gap-x-6 md:grid-cols-2">
        {/* Dossier de l'offre : remis au client, il part avec le devis dans le dossier ZIP. */}
        <Documents compact key={`plans-${d.etat}`} contexte="plan_principe" cibleId={d.id} lectureSeule={d.etat !== "brouillon"} titre="Dossier de l'offre" aideVisible
          aide="Remis au client : plans de principe et autres pièces, mis avec le devis dans le dossier ZIP. Modifiable tant que le devis est en brouillon." />
        {/* Dossier Phase Devis : documents de travail internes, jamais envoyés au client. */}
        <Documents compact contexte="devis_travail" cibleId={d.id} titre="Dossier Phase Devis" aideVisible
          aide="Interne : documents de travail (notes de calcul, échanges, pièces intermédiaires), jamais envoyés au client ni mis dans le dossier ZIP." />
        </div>
        {d.etat === "valide" && (
          <div className={cn("mt-4 rounded-lg border px-4 py-3", d.pdfSigne === false ? "border-orange-texte/40 bg-orange-fond" : "border-bordure bg-fond")}>
            {d.pdfSigne === false && (
              <div role="status" className="mb-1 text-[13px] font-semibold text-orange-texte">
                Devis signé du client à importer : ce devis est validé, mais le PDF signé et cacheté par le client n&apos;est pas encore déposé.
              </div>
            )}
            <Documents compact contexte="devis_signe" cibleId={d.id} lectureSeule={!d.actions.deposerSigne} titre="Devis signé et cacheté par le client"
              aide="PDF ou image du devis signé et cacheté par le client."
              onChange={() => api<DevisDetail>(`/devis/${id}`).then(setD).catch(() => undefined)} />
          </div>
        )}
        {lecture && message && !message.ok && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{message.texte}</div>}

        <div className="mt-5 grid gap-4 sm:grid-cols-2 lg:grid-cols-6">
          <Field label="Commercial du projet"><Input disabled value={d.commercial ?? "Aucun"} title="Le commercial se choisit sur la fiche du projet." /></Field>
          <Field label="Ingénieur du devis">
            {/* Lié à l'ingénieur du devis du projet (décidé le 2026-12-14) : l'enregistrement du brouillon le règle aussi sur le projet. */}
            <Select disabled={lecture} value={f.ingenieurId} onChange={(e) => maj({ ingenieurId: e.target.value })}
              title="Ingénieur du devis du projet : le changer ici le change aussi dans l'équipe du projet et sur ses autres devis en brouillon.">
              <option value="">Non renseigné</option>
              {ingenieurs.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
              {d.ingenieurId && !ingenieurs.some((c) => c.id === d.ingenieurId) && <option value={d.ingenieurId}>{d.ingenieur} (inactif)</option>}
            </Select>
          </Field>
          <Field label="Date du devis"><Input type="date" disabled={lecture} value={f.dateDevis} onChange={(e) => maj({ dateDevis: e.target.value })} /></Field>
          <Field label="Durée de validité (jours)" error={erreurs.dureeValidite?.[0]}>
            <Input inputMode="numeric" disabled={lecture} value={f.duree} onChange={(e) => maj({ duree: e.target.value })} />
          </Field>
          <Field label="Échéance, calculée"><Input disabled value={echeance} /></Field>
          {d.prixLibre ? <Field label="Activité"><Input disabled value={d.activite ?? ""} title="Activité hors post-tension : prix au m² saisi par zone, sans forfait." /></Field> : <Field label="Type et forfait">
            <Input disabled value={`${d.typeLabel ?? ""} · ${calcul.forfait} DH/m²${d.forfaitPropre ? " (propre au projet)" : d.forfaitType ? " (fixe pour ce type)" : ""}`} title={d.forfaitPropre ? "Forfait propre au projet : il remplace la grille." : d.forfaitType ? "Forfait fixe du type de construction : même prix quelle que soit la surface." : "Forfait de la grille, selon la surface totale du devis."} />
            {!lecture && peutEcrire(user, "forfaits") && (
              <div className="mt-1.5">
                <ForfaitProjet projetId={d.projetId} forfaitPropre={d.forfaitPropre} peutGrille onSaved={() => { api<DevisDetail>(`/devis/${id}`).then(setD).catch(() => undefined); }} />
              </div>
            )}
          </Field>}
        </div>
      </div>

      <ol className="mt-5 flex flex-wrap gap-3">
        {etapes.map((e, rang) => (
          <li key={e.n} className="min-w-[220px] flex-1">
            <button type="button" onClick={() => setEtape(e.n)} aria-current={etapeVue === e.n ? "step" : undefined}
              className={cn("w-full cursor-pointer rounded-xl bg-white px-4 py-3 text-left", etapeVue === e.n ? "border-2 border-marine" : "border border-bordure hover:border-bordure-forte")}>
              <div className={cn("text-[12px] font-semibold", etapeVue === e.n ? "text-marine" : "text-secondaire")}>Étape {rang + 1}{etapeVue === e.n ? ", affichée" : ""}</div>
              <div className="font-display text-[17px] font-bold">{e.titre}</div>
              <div className="text-[13px] text-secondaire">{e.detail}</div>
            </button>
          </li>
        ))}
      </ol>

      {etapeVue === 1 && (
        <FichiersAdapt devis={d} modifiable={brouillon && d.actions.modifier} occupe={envoi}
          bloque={modifie ? "Enregistrez d'abord le brouillon" : null}
          onSaisir={() => setEtape(2)}
          onImporte={() => { chargerAdapts(); api<DevisDetail>(`/devis/${id}`).then(setD).catch(() => undefined); }}
          onGenerer={async () => { if (await transition("adapt")) { setEtape(2); setMessage({ ok: true, texte: "Chiffrage généré depuis les fichiers ADAPT. Vérifiez-le." }); } }} />
      )}

      {etapeVue === 3 && (
        <ImpressionDevis d={d} controles={controles} modifie={modifie} occupe={envoi}
          onEnvoyer={() => transition("envoyer")} onSigne={(r) => { setD(r); setF(versForm(r)); }} onRelire={(valide) => setRelecture({ valide, remarque: "" })} />
      )}

      {etapeVue === 2 && <>
      {brouillon && d.actions.modifier && avecAdapt > 0 && (
        <div className={cn("mt-5 flex flex-wrap items-center gap-3 rounded-xl px-5 py-3.5", nbModifs > 0 ? "bg-orange-fond text-orange-texte" : "bg-vert-fond text-vert-texte")}>
          <div className="min-w-[260px] flex-1 text-[13px]">
            <span className="font-bold">{nbModifs > 0 ? `${nbModifs} valeur${nbModifs > 1 ? "s" : ""} diffère${nbModifs > 1 ? "nt" : ""} des fichiers ADAPT.` : "Chiffrage conforme aux fichiers ADAPT."}</span>{" "}
            {avecAdapt} dalle{avecAdapt > 1 ? "s" : ""} sur {f.lignes.length} avec des fichiers lus.{nbModifs > 0 ? " Les cases concernées sont signalées, avec la valeur lue." : ""}
          </div>
          {nbModifs > 0 && <Button size="sm" variant="outline" className="text-texte" disabled={envoi || modifie} title={modifie ? "Enregistrez d'abord le brouillon, ou rechargez la page pour abandonner vos saisies" : "Remplace les ratios, ancrages et gaines par ceux des fichiers"}
            onClick={async () => { if (await transition("adapt")) setMessage({ ok: true, texte: "Chiffrage régénéré depuis les fichiers ADAPT." }); }}>Régénérer depuis les fichiers</Button>}
        </div>
      )}
      {d.prixLibre ? (
        <div className="mt-5 rounded-xl border border-bordure bg-white">
          <div className="px-6 py-4">
            <h3 className="text-[15px] font-bold">Prix par zone</h3>
            <p className="text-[13px] text-secondaire">
              Chaque zone se chiffre au m² (sa surface, modifiable ici et enregistrée sur la zone), au forfait ou dans une autre unité, avec son prix unitaire hors taxe.
            </p>
          </div>
          <div className="overflow-x-auto border-t border-bordure">
            <table className="w-full text-left text-[13px]">
              <thead className="bg-fond text-[11px] text-secondaire">
                <tr>
                  <th className="px-4 py-2 font-semibold">Zone</th>
                  <th className="px-2 py-2 font-semibold">Unité</th>
                  <th className="px-2 py-2 text-right font-semibold">Quantité</th>
                  <th className="px-2 py-2 text-right font-semibold">Prix unitaire HT</th>
                  <th className="px-4 py-2 text-right font-semibold">Montant HT</th>
                </tr>
              </thead>
              <tbody>
                {f.lignes.map((l, i) => (
                  <Fragment key={l.id}>
                  <tr className="border-t border-bordure">
                    <td className="whitespace-nowrap px-4 py-2">
                      <div className="flex items-center gap-2 font-display font-bold text-marine">{l.reference}<IconeRemarques dalleId={dalleDe(l.id)} reference={l.reference} emplacement={l.emplacement} niveau={remarques} /></div>
                      <div className="text-[12px] text-secondaire">{l.emplacement}</div>
                    </td>
                    <td className="w-44 px-1 py-2">
                      <Select className="h-8 text-[13px]" disabled={lecture} aria-label={`Unité, zone ${l.reference}`} value={l.un}
                        onChange={(e) => majLigne(l.id, { un: e.target.value, qt: e.target.value === "forfait" && !lireNombre(l.qt) ? "1" : l.qt })}>
                        {UNITES.map(([v, t]) => <option key={v} value={v}>{t}</option>)}
                      </Select>
                    </td>
                    <td className="w-28 px-1 py-2">
                      {l.un === "m2"
                        ? <input className={CELL} disabled={lecture} inputMode="decimal" aria-label={`Surface en m², zone ${l.reference}`} value={l.surface} onChange={(e) => majLigne(l.id, { surface: filtrerDecimal(e.target.value) })} />
                        : <input className={CELL} disabled={lecture} inputMode="decimal" aria-label={`Quantité, zone ${l.reference}`} value={l.qt} onChange={(e) => majLigne(l.id, { qt: filtrerDecimal(e.target.value) })} />}
                    </td>
                    <td className="w-32 px-1 py-2"><input className={CELL} disabled={lecture} inputMode="decimal" aria-label={`Prix unitaire, zone ${l.reference}`} value={l.px} onChange={(e) => majLigne(l.id, { px: filtrerDecimal(e.target.value) })} /></td>
                    <td className="whitespace-nowrap px-4 py-2 text-right font-display font-bold">{formatDH(calcul.rows[i].montant)}</td>
                  </tr>
                  {remarques?.remarques.some((x) => x.dalleId === dalleDe(l.id)) && (
                    <tr>
                      <td colSpan={5} className="px-4 pb-2.5">
                        <div className="sticky left-4 w-[min(40rem,calc(100vw-5rem))]"><RemarquesCompactes dalleId={dalleDe(l.id)} reference={l.reference} emplacement={l.emplacement} niveau={remarques} /></div>
                      </td>
                    </tr>
                  )}
                  </Fragment>
                ))}
              </tbody>
              <tfoot>
                <tr className="border-t-2 border-bordure-forte bg-fond font-display font-bold">
                  <td className="px-4 py-2.5 font-sans">Total</td>
                  <td className="px-2 py-2.5 font-sans text-[12px] font-normal text-secondaire">Lignes au m²</td>
                  <td className="whitespace-nowrap px-3 py-2.5 text-right">{ent(calcul.surfaceTotale, 2)} m²</td>
                  <td />
                  <td className="whitespace-nowrap px-4 py-2.5 text-right">{formatDH(calcul.totalHT)}</td>
                </tr>
              </tfoot>
            </table>
          </div>
          {erreurs.lignes?.[0] && <p role="alert" className="border-t border-bordure px-6 py-2 text-[12px] text-rouge-texte">{erreurs.lignes[0]}</p>}
        </div>
      ) : (
      <div className="mt-5 rounded-xl border border-bordure bg-white">
        <div className="flex flex-wrap items-end justify-between gap-3 px-6 py-4">
          <div>
            <h3 className="text-[15px] font-bold">Calcul du prix par dalle</h3>
            <p className="text-[13px] text-secondaire">
              Ajoutez les types d&apos;ancrage utilisés (S4 compte 4 torons). La surface modifiée ici est enregistrée sur la dalle du projet, comme depuis la fiche des dalles.
            </p>
          </div>
          {!lectureTechnique && typesLibres.length > 0 && (
            <div className="flex flex-wrap items-center gap-2">
              <Select className="h-9 w-48" aria-label="Type d'ancrage à ajouter" value={nouveauSys} onChange={(e) => setNouveauSys(e.target.value)}>
                <option value="">Type d&apos;ancrage...</option>
                {typesLibres.map((t) => <option key={t} value={t}>S{t}</option>)}
              </Select>
              <Button size="sm" variant="outline" disabled={!nouveauSys} onClick={ajouterSysteme}><Plus size={14} />Ajouter le type d&apos;ancrage</Button>
            </div>
          )}
        </div>
        <div className="overflow-x-auto border-t border-bordure">
          <table className="w-full text-left text-[13px]">
            <thead className="bg-fond text-[11px] text-secondaire">
              <tr>
                <th rowSpan={2} className="sticky left-0 z-10 bg-fond px-4 py-2 font-semibold">Dalle</th>
                <th rowSpan={2} className="px-2 py-2 text-right font-semibold">Surface m²</th>
                <th rowSpan={2} className="px-2 py-2 text-right font-semibold">Ratio actif</th>
                <th rowSpan={2} className="px-2 py-2 text-right font-semibold">Ratio passif</th>
                <th rowSpan={2} className="px-2 py-2 text-right font-semibold" title="Ratio passif de la dalle pour l'offre. Vide : celui d'ADAPT (colonne voisine).">Ratio passif<br />de l&apos;offre</th>
                <th rowSpan={2} className="px-2 py-2 text-center font-semibold" title="Coché : la dalle entre dans le ratio passif moyen. Décoché : elle est annoncée à part dans les conditions de l'offre, avec son propre ratio.">Étage<br />commun</th>
                {f.systemes.map((t) => (
                  <th key={t} colSpan={2} className="border-l border-bordure px-2 py-2 text-center font-semibold">
                    Type d&apos;ancrage <span className="font-display text-texte">S{t}</span>
                    {!lectureTechnique && (
                      <button onClick={() => retirerSysteme(t)} aria-label={`Retirer le type d'ancrage S${t}`} className="ml-1 cursor-pointer align-middle text-attenue hover:text-rouge-texte"><X size={13} /></button>
                    )}
                  </th>
                ))}
                <th rowSpan={2} className="border-l border-bordure px-3 py-2 text-right font-semibold">Prix au m²</th>
                {colRemise && <th rowSpan={2} className="px-2 py-2 text-right font-semibold" title="Remise en DH/m², déduite du prix de la dalle">Remise<br />DH/m²</th>}
                {colRemise && <th rowSpan={2} className="px-3 py-2 text-right font-semibold" title="Prix au m² remise déduite : celui du devis imprimé et de la facture">Prix net</th>}
                <th rowSpan={2} className="px-4 py-2 text-right font-semibold">Montant HT</th>
                <th rowSpan={2} />
              </tr>
              <tr>
                {f.systemes.map((t) => (
                  <Fragment key={t}>
                    <th className="border-l border-bordure px-2 pb-2 text-right font-semibold">Ancr.</th>
                    <th className="px-2 pb-2 text-right font-semibold">Gaine m</th>
                  </Fragment>
                ))}
              </tr>
            </thead>
            <tbody>
              {f.lignes.map((l, i) => {
                const r = calcul.rows[i];
                const estOuvert = ouvert === l.id;
                return (
                  <Fragment key={l.id}>
                    <tr className="border-t border-bordure">
                      <td className="sticky left-0 z-10 whitespace-nowrap bg-white px-4 py-2">
                        <div className="flex items-center gap-2 font-display font-bold text-marine">{l.reference}<IconeRemarques dalleId={dalleDe(l.id)} reference={l.reference} emplacement={l.emplacement} niveau={remarques} /></div>
                        <div className="max-w-[150px] whitespace-normal text-[12px] text-secondaire sm:max-w-[190px]">{l.emplacement}</div>
                      </td>
                      <td className="w-24 min-w-[86px] px-1 py-2"><input className={CELL} disabled={lecture} inputMode="decimal" aria-label={`Surface, dalle ${l.reference}`} value={l.surface} onChange={(e) => majLigne(l.id, { surface: filtrerDecimal(e.target.value) })} /></td>
                      <td className="w-20 min-w-[64px] px-1 py-2 align-top"><input className={cn(CELL, parLigne[i].ra !== undefined && CELL_MODIF)} disabled={lectureTechnique} inputMode="decimal" aria-label={`Ratio actif, dalle ${l.reference}`} value={l.ra} onChange={(e) => majLigne(l.id, { ra: e.target.value })} /><Lu v={parLigne[i].ra} /></td>
                      <td className="w-20 px-1 py-2 align-top"><input className={cn(CELL, parLigne[i].rp !== undefined && CELL_MODIF)} disabled={lectureTechnique} inputMode="decimal" aria-label={`Ratio passif, dalle ${l.reference}`} value={l.rp} onChange={(e) => majLigne(l.id, { rp: e.target.value })} /><Lu v={parLigne[i].rp} /></td>
                      <td className="w-20 px-1 py-2 align-top"><input className={CELL} disabled={lecture} inputMode="decimal" placeholder={l.rp || "0"} aria-label={`Ratio passif de l'offre, dalle ${l.reference}`} value={l.rpm} onChange={(e) => majLigne(l.id, { rpm: filtrerDecimal(e.target.value) })} /></td>
                      <td className="w-14 px-1 py-2 text-center align-top"><input type="checkbox" className="mt-2 h-4 w-4 cursor-pointer accent-marine" disabled={lecture} aria-label={`Étage commun, dalle ${l.reference}`} checked={l.commun} onChange={(e) => majLigne(l.id, { commun: e.target.checked })} /></td>
                      {f.systemes.map((t) => (
                        <Fragment key={t}>
                          <td className="w-20 min-w-[62px] border-l border-bordure px-1 py-2 align-top"><input className={cn(CELL, parLigne[i].sys[t]?.a !== undefined && CELL_MODIF)} disabled={lectureTechnique} inputMode="decimal" aria-label={`Ancrages S${t}, dalle ${l.reference}`} value={l.sys[t]?.a ?? ""} onChange={(e) => majSys(l, t, "a", e.target.value)} /><Lu v={parLigne[i].sys[t]?.a} d={0} /></td>
                          <td className="w-24 min-w-[78px] px-1 py-2 align-top"><input className={cn(CELL, parLigne[i].sys[t]?.g !== undefined && CELL_MODIF)} disabled={lectureTechnique} inputMode="decimal" aria-label={`Gaine S${t}, dalle ${l.reference}`} value={l.sys[t]?.g ?? ""} onChange={(e) => majSys(l, t, "g", e.target.value)} /><Lu v={parLigne[i].sys[t]?.g} /></td>
                        </Fragment>
                      ))}
                      <td className="whitespace-nowrap border-l border-bordure px-3 py-2 text-right font-display font-bold">{ent(r.prix)} DH</td>
                      {colRemise && (
                        <td className="w-24 min-w-[84px] px-1 py-2 align-top">
                          <input className={cn(CELL, r.depasse && "border-rouge-texte bg-rouge-fond text-rouge-texte")} disabled={lecture} inputMode="decimal" placeholder="0,00" aria-invalid={r.depasse || undefined}
                            aria-label={`Remise au m², dalle ${l.reference}`} value={lecture ? ent(r.remise, 2) : l.remise} onChange={(e) => majLigne(l.id, { remise: filtrerRemise(e.target.value) })} />
                          {r.depasse && <div className="mt-0.5 whitespace-nowrap text-right text-[10px] font-semibold text-rouge-texte">Prix : {ent(r.prix)} DH</div>}
                        </td>
                      )}
                      {colRemise && <td className="whitespace-nowrap px-3 py-2 text-right font-display font-bold">{ent(r.prixNet, 2)} DH</td>}
                      <td className="whitespace-nowrap px-4 py-2 text-right font-display font-bold">{formatDH(r.montant)}</td>
                      <td className="pr-3">
                        {voitFormules && <button onClick={() => setOuvert(estOuvert ? null : l.id)} aria-expanded={estOuvert} aria-label={`Détail du calcul, dalle ${l.reference}`}
                          className="cursor-pointer rounded-md p-1.5 text-secondaire hover:bg-neutre-fond">{estOuvert ? <ChevronUp size={16} /> : <ChevronDown size={16} />}</button>}
                      </td>
                    </tr>
                    {remarques?.remarques.some((x) => x.dalleId === dalleDe(l.id)) && (
                      <tr>
                        <td colSpan={nbCols} className="px-4 pb-2.5">
                          {/* Reste à l'écran quand le tableau défile en largeur. */}
                          <div className="sticky left-4 w-[min(40rem,calc(100vw-5rem))]"><RemarquesCompactes dalleId={dalleDe(l.id)} reference={l.reference} emplacement={l.emplacement} niveau={remarques} /></div>
                        </td>
                      </tr>
                    )}
                    {estOuvert && voitFormules && (
                      <tr className="bg-fond">
                        <td colSpan={nbCols} className="px-4 py-3">
                          <div className="max-w-xl">
                            <div className="mb-1 text-[12px] font-bold">Détail du calcul · {l.reference}</div>
                            {r.detail.map(([k, v, gras], j) => (
                              <div key={j} className={cn("flex justify-between gap-6 py-0.5", gras && "font-bold")}>
                                <span>{k}</span><span className="font-display">{v}</span>
                              </div>
                            ))}
                          </div>
                        </td>
                      </tr>
                    )}
                  </Fragment>
                );
              })}
            </tbody>
            <tfoot>
              <tr className="border-t-2 border-bordure-forte bg-fond font-display font-bold">
                <td className="sticky left-0 z-10 bg-fond px-4 py-2.5 font-sans">Total et ratios moyens</td>
                <td className="whitespace-nowrap px-3 py-2.5 text-right">{ent(calcul.surfaceTotale, 2)}</td>
                <td className="whitespace-nowrap px-3 py-2.5 text-right" title="Ratio actif moyen, pondéré par la surface des dalles">{ent(calcul.ratioActif, 2)}</td>
                <td className="px-3 py-2 text-right align-top" title="Ratio passif moyen calculé, pondéré par la surface des dalles">
                  <div className="whitespace-nowrap">{ent(calcul.ratioPassif, 2)}</div>
                  <div className="mt-1 font-sans text-[11px] font-normal text-secondaire">Saisi</div>
                  <input aria-label="Ratio passif moyen saisi, en kg/m²" inputMode="decimal" disabled={lecture} placeholder="—" value={f.rpSaisi}
                    onChange={(e) => maj({ rpSaisi: filtrerDecimal(e.target.value) })} className={CELL} />
                </td>
                <td className="px-3 py-2.5 text-right align-top font-sans text-[11px] font-normal text-secondaire" title="Ratio passif moyen des étages communs annoncé dans l'offre">Moyen<div className="mt-1 font-display text-[13px] font-bold text-texte">{ent(rpCommun, 2)}</div></td>
                <td className="px-2 py-2.5 text-center align-top font-sans text-[11px] font-normal text-secondaire" title="Dalles des étages communs">{f.lignes.filter((l) => l.commun).length} / {f.lignes.length}</td>
                {f.systemes.length > 0 && <td colSpan={f.systemes.length * 2} className="border-l border-bordure px-3 py-2.5 font-sans text-[12px] font-normal text-secondaire">Ratios en kg/m², pondérés par la surface</td>}
                <td className="border-l border-bordure" />
                {colRemise && <td colSpan={2} />}
                <td className="whitespace-nowrap px-4 py-2.5 text-right">{formatDH(remiseUnique ? calcul.totalHT : calcul.netHT)}</td>
                <td />
              </tr>
            </tfoot>
          </table>
        </div>
        {voitFormules && (
          <p className="border-t border-bordure px-6 py-3 text-[12px] text-attenue">
            Prix au m² = ENT( (Σ ancrages × 100 × n + Σ gaines × 3 × n) / surface + ratio actif × 12 × 1,05 + forfait ) + 1, où n est le nombre de torons du type d&apos;ancrage (S4 : n = 4)
          </p>
        )}
      </div>
      )}

      <div className="mt-5 grid gap-5 lg:grid-cols-[1fr_380px]">
        <div className="space-y-5">
          {remiseUnique ? (
            <div className="rounded-xl border border-bordure bg-white p-6">
              <h3 className="mb-4 text-[15px] font-bold">Remise finale</h3>
              <div className="grid gap-4 sm:grid-cols-[180px_140px_1fr]">
                <Field label="Forme" error={erreurs.remiseType?.[0]}>
                  <Select disabled={lecture} value={f.remiseType} onChange={(e) => maj({ remiseType: e.target.value })}>
                    <option value="m2">Au m²</option>
                    <option value="pourcentage">En pourcentage</option>
                    <option value="montant">D&apos;un montant</option>
                  </Select>
                </Field>
                <Field label={f.remiseType === "pourcentage" ? "Remise (%)" : f.remiseType === "montant" ? "Remise (DH HT)" : "Remise (DH/m²)"} error={erreurs.remiseM2?.[0]}>
                  <Input inputMode="decimal" disabled={lecture} value={f.remise} onChange={(e) => maj({ remise: filtrerDecimal(e.target.value) })} />
                </Field>
                <Field label="Motif" required={lireNombre(f.remise) > 0} error={erreurs.remiseMotif?.[0]}>
                  <Input disabled={lecture} value={f.motif} onChange={(e) => maj({ motif: e.target.value })} />
                </Field>
              </div>
              <p className="mt-2 text-[12px] text-attenue">
                {f.remiseType === "pourcentage" ? <>{ent(lireNombre(f.remise), 2)} % du total hors taxe de {formatDH(calcul.totalHT)} = {formatDH(calcul.remiseTotale)}.</>
                  : f.remiseType === "montant" ? <>Remise de {formatDH(calcul.remiseTotale)} sur le total hors taxe de {formatDH(calcul.totalHT)}.</>
                  : <>Appliquée sur la surface totale : {ent(lireNombre(f.remise), 2)} DH × {ent(calcul.surfaceTotale, 2)} m² = {formatDH(calcul.remiseTotale)}.</>}
              </p>
            </div>
          ) : (
            <div className="rounded-xl border border-bordure bg-white p-6">
              <h3 className="mb-1 text-[15px] font-bold">Remise par dalle</h3>
              <p className="mb-4 text-[13px] text-secondaire">En DH/m², déduite du prix de chaque dalle : le devis et la facture portent le même prix net.</p>
              {!lecture && (
                <div className="mb-4 flex flex-wrap items-end gap-3">
                  <Field label="Remise (DH/m²)" className="w-36">
                    <Input inputMode="decimal" placeholder="0,00" value={remiseTous} onChange={(e) => setRemiseTous(filtrerRemise(e.target.value))} />
                  </Field>
                  <Button variant="outline" disabled={remiseTous.trim() === ""} onClick={() => maj({ lignes: f.lignes.map((l) => ({ ...l, remise: fr(lireNombre(remiseTous)) })) })}>Appliquer à toutes les dalles</Button>
                </div>
              )}
              {(!lecture || remisees.length > 0) && (
                <Field label="Motif" required={remisees.length > 0 && !lecture} error={erreurs.remiseMotif?.[0]}>
                  <Input disabled={lecture} maxLength={500} value={f.motif} onChange={(e) => maj({ motif: e.target.value })} />
                </Field>
              )}
              {sansRemise.length > 0 && !lecture && (
                <p role="status" className="mt-3 rounded-lg bg-orange-fond px-3 py-2 text-[13px] text-orange-texte">
                  {sansRemise.length} dalle{sansRemise.length > 1 ? "s" : ""} sans remise, alors que d&apos;autres en ont une : {refs(sansRemise)}.
                </p>
              )}
              <p className="mt-2 text-[12px] text-attenue">
                {remisees.length === 0 ? "Aucune remise sur ce devis." : `Remise totale : ${formatDH(calcul.remiseTotale)} HT, sur ${remisees.length} dalle${remisees.length > 1 ? "s" : ""}, déjà déduite du total HT.`}
              </p>
            </div>
          )}

          <div className="rounded-xl border border-bordure bg-white p-6">
            <div className="mb-4 flex items-center justify-between gap-3">
              <h3 className="text-[15px] font-bold">Modalités de paiement</h3>
              <Badge ton={pctOk ? "vert" : "rouge"}>{ent(calcul.totalPct, calcul.totalPct % 1 ? 2 : 0)} %</Badge>
            </div>
            <div className="space-y-2">
              {f.echeances.map((e, i) => (
                <div key={i} className="flex items-center gap-2">
                  <Input disabled={lecture} value={e.label} placeholder="Libellé de l'échéance" onChange={(ev) => majEch(i, { label: ev.target.value })} />
                  <Input className="w-20 text-right" inputMode="decimal" disabled={lecture} aria-label="Pourcentage" value={e.pct} onChange={(ev) => majEch(i, { pct: ev.target.value })} />
                  <span className="text-secondaire">%</span>
                  {e.retenue && <Badge ton="violet" className="shrink-0">Retenue</Badge>}
                  {!lecture && <Button variant="ghost" size="icon" aria-label="Retirer l'échéance" onClick={() => maj({ echeances: f.echeances.filter((_, j) => j !== i) })}><Trash2 size={15} /></Button>}
                </div>
              ))}
            </div>
            {!lecture && (
              <div className="mt-3 flex flex-wrap gap-2">
                <Button size="sm" variant="outline" onClick={() => maj({ echeances: [...f.echeances, { label: "", pct: "", retenue: false }] })}><Plus size={14} />Ajouter une échéance</Button>
                {!aRetenue && <Button size="sm" variant="outline" onClick={() => maj({ echeances: [...f.echeances, { label: "Retenue de garantie, payable 6 mois après la livraison", pct: "", retenue: true }] })}><Plus size={14} />Ajouter une retenue de garantie</Button>}
              </div>
            )}
            <p className={cn("mt-2 text-[12px]", pctOk ? "text-attenue" : "text-rouge-texte")}>
              {erreurs.echeances?.[0] ?? (pctOk ? "Le total fait 100 %. La retenue de garantie est comprise dans ce total." : "Le total des échéances doit faire 100 % avant l'envoi du devis.")}
            </p>
            <Field label="Modalités du contrat" className="mt-5">
              <textarea rows={4} disabled={lecture} value={f.contrat} onChange={(e) => maj({ contrat: e.target.value })}
                className="w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm focus:border-marine focus:outline-none disabled:bg-fond" />
            </Field>
          </div>
        </div>

        <div className="h-fit rounded-xl border border-bordure bg-white p-6">
          <h3 className="mb-4 text-[15px] font-bold">Totaux</h3>
          <dl className="space-y-2">
            {([
              ["Surface totale", `${formatNombre(calcul.surfaceTotale)} m²`],
              ["Ratio actif moyen, pondéré", `${ent(calcul.ratioActif, 2)} kg/m²`],
              ["Ratio passif moyen des étages communs, calculé", `${ent(calcul.ratioPassif, 2)} kg/m²`],
              ...(lireNombre(f.rpSaisi) > 0 ? [["Ratio passif saisi", `${ent(lireNombre(f.rpSaisi), 2)} kg/m²`]] : []),
              ["Ratio passif de l'offre", ratiosOffre],
              ...(remiseUnique
                ? [["Total HT", formatDH(calcul.totalHT)], ...(calcul.remiseTotale > 0 ? [["Remise", `− ${formatDH(calcul.remiseTotale)}`], ["Net HT", formatDH(calcul.netHT)]] : [])]
                : [...(calcul.remiseTotale > 0 ? [["Remise totale, déjà déduite", formatDH(calcul.remiseTotale)]] : []), ["Total HT", formatDH(calcul.netHT)]]),
              [d.exonereTva ? "TVA 0 %, client exonéré" : "TVA 20 %", formatDH(calcul.tva)],
            ] as [string, string][]).map(([k, v]) => (
              <div key={k} className="flex justify-between gap-4">
                <dt className="text-secondaire">{k}</dt><dd className="font-display">{v}</dd>
              </div>
            ))}
            <div className="flex justify-between gap-4 border-t border-bordure pt-3 text-[16px] font-bold">
              <dt>Total TTC</dt><dd className="font-display">{formatDH(calcul.ttc)}</dd>
            </div>
          </dl>
          {d.exonereTva && <p className="mt-3 text-[12px] text-attenue">L&apos;exonération vient de la case « Client exonéré de TVA » de la fiche du client.</p>}
        </div>
      </div>
      </>}

      {contrat && <PropositionContrat projetId={d.projetId} devisId={d.id} onClose={() => setContrat(false)} />}

      <div className="mt-5 rounded-xl border border-bordure bg-white p-6">
        <h3 className="mb-3 text-[15px] font-bold">Historique</h3>
        <ul className="space-y-1.5 text-[13px]">
          {d.historique.map((h, i) => (
            <li key={i}><span className="font-display text-secondaire">{formatDateHeure(h.quand)}</span> · {h.quoi} <span className="text-secondaire">· {h.qui}</span></li>
          ))}
        </ul>
      </div>

      <Modal open={validation} onOpenChange={setValidation} title="Valider le devis"
        description="Un seul devis se valide par projet. Les autres devis du projet encore en brouillon ou envoyés seront annulés automatiquement."
        footer={
          <>
            <Button variant="outline" onClick={() => setValidation(false)}>Retour</Button>
            <Button disabled={envoi} onClick={async () => { setValidation(false); if (await transition("valider") && peutEcrire(user, "contrats")) setContrat(true); }}>Valider le devis</Button>
          </>
        } />

      <Modal open={relecture !== null} onOpenChange={(o) => !o && setRelecture(null)}
        title={relecture?.valide ? "Valider le brouillon" : "Refuser le brouillon"}
        description={relecture?.valide
          ? "Une fois validé, le brouillon peut être marqué envoyé. S'il est modifié ensuite, la validation tombe et la relecture est à refaire, sauf si seul son ingénieur change."
          : "Le brouillon reste modifiable : la remarque dit à l'ingénieur ce qu'il doit corriger avant une nouvelle relecture."}
        footer={
          <>
            <Button variant="outline" onClick={() => setRelecture(null)}>Retour</Button>
            <Button variant={relecture?.valide ? "default" : "danger"} disabled={envoi || (!relecture?.valide && !relecture?.remarque.trim())}
              onClick={async () => { const r = relecture!; setRelecture(null); await transition("relecture", { valide: r.valide, remarque: r.remarque.trim() || null }); }}>
              {relecture?.valide ? "Valider le brouillon" : "Refuser le brouillon"}
            </Button>
          </>
        }>
        <label className="block">
          <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Remarque{!relecture?.valide && <span className="text-rouge-vif"> *</span>}</span>
          <textarea rows={3} autoFocus={!relecture?.valide} value={relecture?.remarque ?? ""} onChange={(e) => setRelecture((r) => (r ? { ...r, remarque: e.target.value } : r))}
            className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none" />
        </label>
      </Modal>

      <ConfirmerSuppressionDevis ouvert={suppression} devis={d} documents={documentsDevis} envoi={envoi}
        onFermer={() => setSuppression(false)} onConfirmer={supprimerBrouillon} />

      <Modal open={annulation !== null} onOpenChange={(o) => !o && setAnnulation(null)} title="Rejeter le devis"
        description="Le devis passe à l'état Rejeté et ne pourra plus être modifié."
        footer={
          <>
            <Button variant="outline" onClick={() => setAnnulation(null)}>Retour</Button>
            <Button variant="danger" disabled={envoi || !annulation?.trim()} onClick={() => transition("annuler", { motif: annulation })}>Rejeter le devis</Button>
          </>
        }>
        <label className="block">
          <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Motif<span className="text-rouge-vif"> *</span></span>
          <textarea rows={3} autoFocus value={annulation ?? ""} onChange={(e) => setAnnulation(e.target.value)}
            className="w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm focus:border-marine focus:outline-none" />
        </label>
      </Modal>

      {!lecture && (
        <div className="fixed bottom-[calc(64px+max(env(safe-area-inset-bottom),8px))] left-0 right-0 z-20 flex flex-wrap items-center justify-end gap-x-4 gap-y-2 border-t border-bordure bg-white px-4 py-3 md:bottom-0 lg:left-[var(--largeur-menu)] lg:px-8">
          {message && <span role={message.ok ? "status" : "alert"} className={cn("text-[13px]", message.ok ? "text-vert-texte" : "text-rouge-texte")}>{message.texte}</span>}
          {modifie && !message && <span className="text-[13px] text-secondaire">Modifications non enregistrées</span>}
          <span className="font-display font-bold">{formatDH(calcul.ttc)} TTC</span>
          <Button onClick={enregistrer} disabled={envoi || !modifie}>{envoi ? "Enregistrement..." : "Enregistrer le brouillon"}</Button>
        </div>
      )}
    </div>
  );
}

/** Retour selon la provenance : la fiche du projet si on en vient, sinon la liste des devis, avec dans les deux cas un lien vers l'autre. */
function Retour({ depuis, projetId }: { depuis: "projet" | "liste"; projetId?: string }) {
  const style = "inline-flex items-center gap-1.5 text-[13px] font-semibold text-secondaire hover:text-marine";
  const fiche = projetId ? `/projets/${projetId}#commercial` : null;
  return (
    <div className="mb-4 flex flex-wrap items-center gap-x-5 gap-y-1">
      {depuis === "projet" && fiche
        ? <Link href={fiche} className={style}><ArrowLeft size={15} />Retour à la fiche du projet</Link>
        : <Link href="/devis" className={style}><ArrowLeft size={15} />Tous les devis</Link>}
      {depuis === "liste" && fiche && <Link href={fiche} className={style}>Fiche du projet</Link>}
      {depuis === "projet" && <Link href="/devis" className={style}>Tous les devis</Link>}
    </div>
  );
}
