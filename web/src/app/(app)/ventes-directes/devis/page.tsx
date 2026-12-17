"use client";

import { Suspense, useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, OPTIONS_SOCIETES, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { Plus, Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { tonEtatVente } from "@/lib/negoce";
import { formatDate, formatDH } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { Alerte, LIGNE_CLIQUABLE, TABLE_BOITE, TD, TH, THEAD, Vide, messageErreur } from "@/components/negoce/commun";
import { type DepuisAffaire, EditionDocument } from "./edition";
import { DetailDevis, DetailCommandeVente } from "./detail";
import { BadgeEntite } from "@/components/badge-entite";

export type Resume = { id: string; numero: string; entite: string; client: string; projetCode: string | null; date: string; etat: string; etatLabel: string; totalHt: number; totalTtc: number; parentNumero: string | null };

const ETATS_DEVIS: Record<string, string> = { ouvert: "Ouvert", accepte: "Accepté", refuse: "Refusé", annule: "Annulé" };
const ETATS_COMMANDE: Record<string, string> = { ouvert: "En cours", annule: "Annulée" };

/** Filtres par colonne (décidé le 2026-12-17), sur la liste chargée, en plus de la recherche et de l'état. */
const COLONNES: ColonneFiltre<Resume>[] = [
  { cle: "numero", libelle: "Numéro", type: "texte", valeur: (l) => l.numero },
  { cle: "date", libelle: "Date", type: "date", valeur: (l) => l.date },
  { cle: "societe", libelle: "Société", type: "choix", options: OPTIONS_SOCIETES, valeur: (l) => l.entite },
  { cle: "client", libelle: "Client", type: "texte", valeur: (l) => l.client },
  { cle: "nomProjet", libelle: "Projet", type: "texte", valeur: (l) => l.projetCode },
  { cle: "origine", libelle: "Depuis", type: "texte", valeur: (l) => l.parentNumero },
  { cle: "totalHt", libelle: "Total HT", type: "nombre", valeur: (l) => l.totalHt },
  { cle: "totalTtc", libelle: "Total TTC", type: "nombre", valeur: (l) => l.totalTtc },
];

/** L'adresse peut demander une création depuis une affaire commerciale : « ?nouveau=devis&affaire=... » ou « ?nouveau=commandes&affaire=... ». */
export default function DevisPage() {
  return <Suspense fallback={null}><Devis /></Suspense>;
}

function Devis() {
  const { user } = useAuth();
  const router = useRouter();
  const adresse = useSearchParams();
  const ecrit = peutEcrire(user, "negoce_devis");
  const [onglet, setOnglet] = useState<"devis" | "commandes">("devis");
  const [liste, setListe] = useState<Resume[] | null>(null);
  const [recherche, setRecherche] = useState("");
  const [etat, setEtat] = useState("");
  const [erreur, setErreur] = useState("");
  const [creation, setCreation] = useState(false);
  const [ouvert, setOuvert] = useState<string | null>(null);
  const [affaire, setAffaire] = useState<DepuisAffaire | null>(null);
  const [lienEchoue, setLienEchoue] = useState<{ affaireId: string; code: string; message: string } | null>(null);
  const barre = useFiltres(COLONNES);
  const lignes = useMemo(() => filtrerLignes(liste, barre), [liste, barre]);

  // Création depuis une affaire : client et entité repris d'elle ; la pièce se lie à l'affaire à l'enregistrement.
  const nouveau = adresse.get("nouveau");
  const affaireDemandee = adresse.get("affaire");
  useEffect(() => {
    if (!affaireDemandee || (nouveau !== "devis" && nouveau !== "commandes") || !ecrit) return;
    router.replace("/ventes-directes/devis");
    type Detail = { affaire: { id: string; code: string; entite: string }; fiche: { partenaireId: string | null; raisonSociale: string } };
    api<Detail>(`/commercial/affaires/${affaireDemandee}`).then((d) => {
      if (!d.fiche.partenaireId) { setErreur(`Le client de l'affaire ${d.affaire.code} est encore un prospect : rattachez sa fiche à un partenaire d'abord.`); return; }
      setOnglet(nouveau); setListe(null);
      setAffaire({ affaireId: d.affaire.id, code: d.affaire.code, entite: d.affaire.entite, clientId: d.fiche.partenaireId, client: d.fiche.raisonSociale });
      setCreation(true);
    }).catch((e) => setErreur(e instanceof ApiError && e.status === 404 ? "Cette affaire n'est pas accessible." : "L'affaire n'a pas pu être lue."));
  }, [affaireDemandee, nouveau, ecrit, router]);

  /** Pièce créée depuis une affaire : elle s'y lie ; si le lien échoue, la pièce existe et se liera depuis l'affaire. */
  const creee = async (id: string) => {
    const a = affaire;
    setCreation(false); setAffaire(null); charger(); setOuvert(id);
    if (!a) return;
    try {
      await api(`/commercial/affaires/${a.affaireId}/liens`, { method: "POST", body: JSON.stringify({ type: onglet === "devis" ? "devis_vente" : "commande_vente", cibleId: id }) });
    } catch (e) { setLienEchoue({ affaireId: a.affaireId, code: a.code, message: e instanceof ApiError ? e.message : "Le lien a échoué." }); }
  };

  const charger = useCallback(() => {
    const p = new URLSearchParams();
    if (etat) p.set("etat", etat);
    if (recherche.trim()) p.set("recherche", recherche.trim());
    api<Resume[]>(`/negoce/${onglet}?${p}`).then((r) => { setListe(r); setErreur(""); }).catch((e) => setErreur(messageErreur(e, "Chargement impossible.")));
  }, [onglet, etat, recherche]);
  useEffect(() => { const t = setTimeout(charger, 250); return () => clearTimeout(t); }, [charger]);

  const etats = onglet === "devis" ? ETATS_DEVIS : ETATS_COMMANDE;
  const changerOnglet = (o: "devis" | "commandes") => { setOnglet(o); setEtat(""); setListe(null); };

  return (
    <div>
      <BarreFiltres filtres={barre} className="mb-5">
        <div className="flex gap-1.5" role="tablist" aria-label="Documents">
          {(["devis", "commandes"] as const).map((o) => (
            <Button key={o} role="tab" aria-selected={onglet === o} size="sm" variant={onglet === o ? "default" : "outline"} onClick={() => changerOnglet(o)}>{o === "devis" ? "Devis" : "Commandes"}</Button>
          ))}
        </div>
        <div className="relative w-full max-w-xs">
          <Search size={16} className="pointer-events-none absolute left-3 top-3 text-attenue" />
          <Input className="pl-9" placeholder="Numéro ou client" aria-label="Recherche par numéro ou client" value={recherche} onChange={(e) => setRecherche(e.target.value)} />
        </div>
        <Select className="w-auto" aria-label="État" value={etat} onChange={(e) => setEtat(e.target.value)}>
          <option value="">Tous les états</option>{Object.entries(etats).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </Select>
        {ecrit && <Button className="ml-auto" onClick={() => setCreation(true)}><Plus size={16} />{onglet === "devis" ? "Nouveau devis" : "Nouvelle commande"}</Button>}
      </BarreFiltres>
      <Alerte message={erreur} />
      {lienEchoue && (
        <div role="alert" className="mb-4 rounded-lg border border-orange-texte/40 bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
          <p className="font-semibold">La pièce est enregistrée, mais elle n&apos;a pas pu être liée à l&apos;affaire {lienEchoue.code} : {lienEchoue.message}</p>
          <p className="mt-2 flex flex-wrap gap-4 font-semibold">
            <Link href={`/commercial/affaires/${lienEchoue.affaireId}`} className="underline">Ouvrir l&apos;affaire</Link>
            <button type="button" className="cursor-pointer underline" onClick={() => setLienEchoue(null)}>Fermer</button>
          </p>
        </div>
      )}
      {liste && lignes.length === 0 ? <Vide texte={liste.length > 0 ? "Aucune pièce ne correspond aux filtres." : onglet === "devis" ? "Aucun devis." : "Aucune commande de vente."} /> : (
        <div className={TABLE_BOITE}>
          <table className="w-full text-left">
            <thead className={THEAD}><tr><th className={TH}>Numéro</th><th className={TH}>Client</th><th className={TH}>État</th><th className={`${TH} text-right`}>Total HT</th><th className={`${TH} text-right`}>Total TTC</th></tr></thead>
            <tbody>
              {lignes.map((l) => (
                <tr key={l.id} className={LIGNE_CLIQUABLE} onClick={() => setOuvert(l.id)}>
                  <td className={TD}><div className="font-display font-bold text-marine">{l.numero}</div><div className="text-[12px] text-attenue">{formatDate(l.date)} <BadgeEntite entite={l.entite} className="ml-1 align-middle" />{l.parentNumero ? ` · depuis ${l.parentNumero}` : ""}</div></td>
                  <td className={TD}>{l.client}{l.projetCode && <div className="text-[12px] text-attenue">Projet {l.projetCode}</div>}</td>
                  <td className={TD}><Badge ton={tonEtatVente(l.etat)}>{l.etatLabel}</Badge></td>
                  <td className={`${TD} text-right font-display`}>{formatDH(l.totalHt)}</td>
                  <td className={`${TD} text-right font-display font-semibold`}>{formatDH(l.totalTtc)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {creation && <EditionDocument type={onglet} affaire={affaire} onFermer={() => { setCreation(false); setAffaire(null); }} onFait={creee} />}
      {ouvert && (onglet === "devis"
        ? <DetailDevis id={ouvert} onFermer={() => setOuvert(null)} onChange={charger} onOuvrirCommande={(id) => { changerOnglet("commandes"); setOuvert(id); }} />
        : <DetailCommandeVente id={ouvert} onFermer={() => setOuvert(null)} onChange={charger} />)}
    </div>
  );
}
