"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Download } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate, formatDH } from "@/lib/utils";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { BarresHorizontales, Colonnes, COULEUR_UNIQUE, COULEURS_SERIES } from "@/components/graphes";
import { STATUTS_AFFAIRE } from "../commercial/commun/libelles";
import { MOIS_COURTS, MOIS_LONGS } from "../commercial/objectifs/types";

/** Réponse de GET /api/commercial/tableau-de-bord (lot 9b, voir docs/commercial/regles-lot-9b.md). Un bloc nul n'est pas affiché : le droit manque. */
export type StatTdb = {
  commercialId: string; nom: string; initiales: string | null; objectif: number; attendu: number; realise: number; ecart: number; realisation: number;
  gagnees: number; ratees: number; cloturees: number; conversion: number; enCours: number; prospectsConvertis: number; caMois: number;
};
export type VueSynthese = {
  profil: "direction" | "portefeuille"; arreteAu: string; annee: number; mois: number; semaine: number; entite: string | null; peutRapport: boolean; peutCreerAffaire: boolean;
  chiffreAffaires: { caMois: number; decadesMois: number[]; caAnnee: number; mensuel: number[] } | null;
  objectifs: {
    equipe: { objectif: number; attendu: number; realise: number; ecart: number; realisation: number; gagnees: number; cloturees: number; conversion: number; caMois: number; prospectsConvertis: number; enCours: number };
    commerciaux: StatTdb[]; moi: StatTdb | null; horsEquipe: number; nonAffecte: number; total: number;
  } | null;
  pipeline: {
    etapes: { statut: string; libelle: string; nombre: number; caEstime: number }[]; enCours: number; caEnCours: number; accrocheesMois: number; suiviesMois: number;
    sources: { code: string; libelle: string; nombre: number }[]; joursActions: number;
    actions: { affaireId: string; code: string; projet: string | null; client: string; commercialNom: string; prochaineAction: string; prevueLe: string; enRetard: boolean }[];
  } | null;
  carnet: {
    affaires: number; commande: number; livre: number; reste: number; estimeARelier: { nombre: number; montant: number };
    caTroisMois: { du: string; au: string; montant: number; moyenMensuel: number }; visibilite: number | null;
  } | null;
  creances: {
    arreteAu: string; tranches: { code: string; libelle: string; montant: number }[]; total: number; plus60: number; echu: number; dontImpayes: number; dontEffets: number;
    blNonFactures: number; impayesEnCours: number; nombreImpayes: number; recouvre7j: number; effetsRecus7j: number; plafondsDepasses: number;
  } | null;
  reclamations: { horsDelai: number; enCours: number };
  validations: { ouvertures: number; plafonds: number; total: number; valideur: boolean };
};

const pct = (n: number) => `${n.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} %`;
const entier = (n: number) => n.toLocaleString("fr-FR");

function Indicateur({ label, valeur, aide, alerte, href }: { label: string; valeur: string; aide?: string; alerte?: boolean; href?: string }) {
  const corps = (
    <div className="h-full rounded-xl border border-bordure bg-white px-4 py-3">
      <div className="text-[12px] text-secondaire">{label}</div>
      <div className={cn("font-display text-xl font-bold", alerte && "text-rouge-texte")}>{valeur}</div>
      {aide && <div className="text-[11px] text-attenue">{aide}</div>}
    </div>
  );
  return href ? <Link href={href} className="block transition-opacity hover:opacity-80">{corps}</Link> : corps;
}

/** Bloc titré, avec lien vers l'écran détaillé. */
function Bloc({ titre, aide, lien, libelleLien, children, className }: { titre: string; aide?: string; lien?: string; libelleLien?: string; children: React.ReactNode; className?: string }) {
  return (
    <section className={cn("rounded-xl border border-bordure bg-white p-4 sm:p-5", className)}>
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <h2 className="font-display text-[16px] font-bold">{titre}</h2>
        {lien && <Link href={lien} className="text-[13px] font-semibold text-marine hover:underline">{libelleLien ?? "Voir le détail"}</Link>}
      </div>
      {aide ? <p className="mb-3 mt-0.5 text-[12px] text-secondaire">{aide}</p> : <div className="mb-3" />}
      {children}
    </section>
  );
}

/** Synthèse commerciale : accueil de la direction commerciale (toute l'équipe) ou du technico-commercial (son portefeuille). Les chiffres viennent tous de l'API. */
export function SyntheseCommerciale({ vue }: { vue: VueSynthese }) {
  const mien = vue.profil === "portefeuille";
  const { chiffreAffaires: ca, objectifs: ob, pipeline: pi, carnet: cn_, creances: cr, reclamations: rec, validations: val } = vue;
  const moi = ob?.moi ?? null;
  const e = ob?.equipe;
  const tauxAccroche = pi && pi.suiviesMois > 0 ? Math.round((pi.accrocheesMois / pi.suiviesMois) * 100) : 0;
  const aTraiter = rec.horsDelai > 0 || val.total > 0;

  return (
    <div className="flex flex-col gap-4">
      {/* Alertes : ce qui attend la personne. */}
      {aTraiter && (
        <div className="flex flex-wrap gap-2" role="status">
          {val.total > 0 && (
            <Link href="/commercial/validations" className="rounded-lg bg-orange-fond px-4 py-2.5 text-[13px] font-semibold text-orange-texte hover:opacity-80">
              {val.total} validation{val.total > 1 ? "s" : ""} à faire
              {(val.ouvertures > 0 || val.plafonds > 0) && <span className="font-normal"> ({val.ouvertures} ouverture{val.ouvertures > 1 ? "s" : ""} de compte, {val.plafonds} plafond{val.plafonds > 1 ? "s" : ""})</span>}
            </Link>
          )}
          {rec.horsDelai > 0 && (
            <Link href="/commercial/reclamations" className="rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] font-semibold text-rouge-texte hover:opacity-80">
              {rec.horsDelai} réclamation{rec.horsDelai > 1 ? "s" : ""} hors délai
            </Link>
          )}
        </div>
      )}

      {/* Indicateurs de tête. */}
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        {ca && <Indicateur label={`CA commercial HT, ${MOIS_LONGS[vue.mois - 1].toLowerCase()}`} valeur={formatDH(ca.caMois)} aide={`${formatDH(ca.caAnnee)} depuis janvier`} href={ob || ca ? "/commercial/chiffre-affaires" : undefined} />}
        {moi ? (
          <Indicateur label="Mon objectif à date" valeur={pct(moi.realisation)} aide={`${formatDH(moi.realise)} sur ${formatDH(moi.attendu)} attendus`} alerte={moi.ecart < 0} href="/commercial/objectifs" />
        ) : e && (
          <Indicateur label="Réalisé sur attendu à date" valeur={pct(e.realisation)} aide={`${formatDH(e.realise)} sur ${formatDH(e.attendu)} attendus`} alerte={e.ecart < 0} href="/commercial/objectifs" />
        )}
        {(moi || e) && (
          <Indicateur label={mien ? "Mon taux de conversion" : "Taux de conversion de l'équipe"} valeur={pct((moi ?? e)!.conversion)}
            aide={`${(moi ?? e)!.gagnees} accrochée(s) sur ${(moi ?? e)!.cloturees} clôturée(s) en ${vue.annee}`} href="/commercial/objectifs" />
        )}
        {cr ? (
          <Indicateur label="Créances à plus de 60 jours" valeur={formatDH(cr.plus60)} alerte={cr.plus60 > 0} aide={`Impayés ${formatDH(cr.dontImpayes)}`} href="/commercial/recouvrement" />
        ) : moi ? (
          <Indicateur label="Prospects devenus clients" valeur={entier(moi.prospectsConvertis)} aide={`en ${vue.annee}`} />
        ) : null}
      </div>

      <div className="grid gap-4 lg:grid-cols-2">
        {/* Chiffre d'affaires et objectifs */}
        {ca && (
          <Bloc titre={mien ? "Mon année" : "CA commercial HT par mois"} aide={`Année ${vue.annee}, factures moins avoirs, cessions exclues.`} lien="/commercial/chiffre-affaires" libelleLien="Détail du CA">
            <Colonnes categories={MOIS_COURTS} series={[{ id: "ca", label: "CA commercial HT", couleur: COULEURS_SERIES[0], valeurs: ca.mensuel }]} format={formatDH} surligne={vue.mois - 1}
              tableau detailCategorie={(i) => `${MOIS_LONGS[i]} ${vue.annee}`} />
            <p className="mt-2 text-[12px] text-secondaire">Par décade en {MOIS_LONGS[vue.mois - 1].toLowerCase()} : {ca.decadesMois.map((d, i) => `${i === 0 ? "1re" : `${i + 1}e`} ${formatDH(d)}`).join(", ")}.</p>
          </Bloc>
        )}
        {ob && !mien && ob.commerciaux.length > 0 && (
          <Bloc titre="Réalisation par commercial" aide="Réalisé en CA commercial HT depuis janvier." lien="/commercial/objectifs" libelleLien="Objectifs et conversion">
            <BarresHorizontales unite="Réalisé" format={formatDH}
              donnees={ob.commerciaux.map((c) => ({ id: c.commercialId, label: c.nom, valeur: c.realise, couleur: COULEUR_UNIQUE, detail: `${pct(c.realisation)} de l'attendu, conversion ${pct(c.conversion)}` }))} />
            {(ob.horsEquipe > 0 || ob.nonAffecte > 0) && (
              <p className="mt-2 text-[12px] text-secondaire">Hors équipe : {formatDH(ob.horsEquipe)}. Non affecté : {formatDH(ob.nonAffecte)}. Total : {formatDH(ob.total)}.</p>
            )}
          </Bloc>
        )}
        {moi && (
          <Bloc titre="Mes objectifs" aide={`Objectif annuel ${formatDH(moi.objectif)}.`} lien="/commercial/objectifs" libelleLien="Mes objectifs">
            <div className="grid grid-cols-2 gap-3">
              <Indicateur label="Réalisé" valeur={formatDH(moi.realise)} aide={pct(moi.realisation) + " de l'attendu"} alerte={moi.ecart < 0} />
              <Indicateur label="Affaires en cours" valeur={entier(moi.enCours)} />
              <Indicateur label="Accrochées" valeur={entier(moi.gagnees)} aide={`sur ${moi.cloturees} clôturée(s)`} />
              <Indicateur label="Prospects devenus clients" valeur={entier(moi.prospectsConvertis)} />
            </div>
          </Bloc>
        )}

        {/* Pipeline */}
        {pi && (
          <Bloc titre="Pipeline par étape" aide={`${pi.enCours} affaire(s) en cours, ${formatDH(pi.caEnCours)} de CA estimé.`} lien="/commercial/affaires" libelleLien={vue.peutCreerAffaire ? "Affaires et nouvelle affaire" : "Affaires"}>
            <BarresHorizontales unite="Affaires" format={entier}
              donnees={pi.etapes.map((x) => ({ id: x.statut, label: STATUTS_AFFAIRE[x.statut]?.label ?? x.libelle, valeur: x.nombre, couleur: COULEUR_UNIQUE, detail: `CA estimé ${formatDH(x.caEstime)}` }))} />
            <p className="mt-2 text-[12px] text-secondaire">
              Accrochées ce mois : {pi.accrocheesMois} sur {pi.suiviesMois} suivie(s), soit {tauxAccroche} %.
            </p>
          </Bloc>
        )}
        {pi && (
          <Bloc titre="Sources des affaires gagnées" aide={`Affaires accrochées ou concrétisées, clôturées en ${vue.annee}.`}>
            <BarresHorizontales unite="Affaires" format={entier} vide="Aucune affaire gagnée pour l'instant."
              donnees={pi.sources.map((x) => ({ id: x.code, label: x.libelle, valeur: x.nombre, couleur: COULEURS_SERIES[2] }))} />
          </Bloc>
        )}
      </div>

      {/* Actions à mener */}
      {pi && (
        <Bloc titre={mien ? "Mes actions" : "Actions à mener"} aide={`Prochaines actions en retard ou dans les ${pi.joursActions} jours.`} lien="/commercial/affaires" libelleLien="Toutes les affaires">
          {pi.actions.length === 0 ? <p className="py-4 text-center text-[13px] text-secondaire">Aucune action prévue. Ajoutez une prochaine action depuis la fiche d&apos;une affaire.</p> : (
            <ul className="divide-y divide-bordure">
              {pi.actions.map((a) => (
                <li key={a.affaireId} className="flex flex-wrap items-center gap-x-3 gap-y-1 py-2.5 text-[13px]">
                  <Link href={`/commercial/affaires/${a.affaireId}`} className="font-display font-bold text-marine hover:underline">{a.code}</Link>
                  <span className="min-w-0 flex-1 basis-48">
                    <span className="font-semibold">{a.client}</span>{a.projet ? <span className="text-secondaire"> · {a.projet}</span> : null}
                    <span className="block text-secondaire">{a.prochaineAction}{!mien && <span className="text-attenue"> ({a.commercialNom})</span>}</span>
                  </span>
                  <Badge ton={a.enRetard ? "rouge" : "orange"}>{a.enRetard ? "En retard, " : ""}{formatDate(a.prevueLe)}</Badge>
                </li>
              ))}
            </ul>
          )}
        </Bloc>
      )}

      <div className="grid gap-4 lg:grid-cols-2">
        {/* Carnet */}
        {cn_ && (
          <Bloc titre="Carnet de commandes" aide="Montants HT des affaires accrochées pas encore entièrement livrées." lien="/commercial/carnet" libelleLien="Carnet et prévisions">
            <div className="grid grid-cols-2 gap-3">
              <Indicateur label="Commandé HT" valeur={formatDH(cn_.commande)} aide={`${cn_.affaires} affaire${cn_.affaires > 1 ? "s" : ""}`} />
              <Indicateur label="Livré HT" valeur={formatDH(cn_.livre)} />
              <Indicateur label="Reste à livrer HT" valeur={formatDH(cn_.reste)} />
              <Indicateur label="Visibilité" valeur={cn_.visibilite == null ? "Sans CA" : `${String(cn_.visibilite).replace(".", ",")} mois`} aide={`CA moyen ${formatDH(cn_.caTroisMois.moyenMensuel)} par mois`} />
            </div>
            {cn_.estimeARelier.nombre > 0 && (
              <p className="mt-3 rounded-lg bg-orange-fond px-3 py-2 text-[12px] text-orange-texte">
                {cn_.estimeARelier.nombre} affaire{cn_.estimeARelier.nombre > 1 ? "s" : ""} accrochée{cn_.estimeARelier.nombre > 1 ? "s" : ""} sans commande retenue ({formatDH(cn_.estimeARelier.montant)}) : le CA estimé est compté.
              </p>
            )}
          </Bloc>
        )}

        {/* Créances */}
        {cr && (
          <Bloc titre="Créances" aide={`Balance âgée TTC au ${formatDate(cr.arreteAu)}.`} lien="/commercial/recouvrement" libelleLien="Balance et impayés">
            <BarresHorizontales unite="Créances TTC" format={formatDH}
              donnees={cr.tranches.map((t, i) => ({ id: t.code, label: t.libelle, valeur: t.montant, couleur: i >= cr.tranches.length - 2 ? COULEURS_SERIES[1] : COULEUR_UNIQUE }))} />
            <div className="mt-3 grid grid-cols-2 gap-3">
              <Indicateur label="Total des créances" valeur={formatDH(cr.total)} aide={`dont échu ${formatDH(cr.echu)}`} />
              <Indicateur label="Impayés en cours" valeur={formatDH(cr.impayesEnCours)} alerte={cr.nombreImpayes > 0} aide={`${cr.nombreImpayes} retour${cr.nombreImpayes > 1 ? "s" : ""} non régularisé${cr.nombreImpayes > 1 ? "s" : ""}`} />
              <Indicateur label="Recouvré en 7 jours" valeur={formatDH(cr.recouvre7j)} aide={`effets reçus ${formatDH(cr.effetsRecus7j)}`} />
              <Indicateur label="Plafonds dépassés" valeur={entier(cr.plafondsDepasses)} alerte={cr.plafondsDepasses > 0} />
            </div>
          </Bloc>
        )}

        {/* Réclamations et validations : toujours visibles */}
        <Bloc titre="Réclamations et validations">
          <div className="grid grid-cols-2 gap-3">
            <Indicateur label="Réclamations hors délai" valeur={entier(rec.horsDelai)} alerte={rec.horsDelai > 0} aide={`${rec.enCours} non clôturée${rec.enCours > 1 ? "s" : ""}`} href="/commercial/reclamations" />
            <Indicateur label="Validations à faire" valeur={val.valideur ? entier(val.total) : "Aucune"} aide={val.valideur ? `${val.ouvertures} ouverture(s), ${val.plafonds} plafond(s)` : "Pas de validation attendue de vous"} alerte={val.total > 0} href="/commercial/validations" />
          </div>
        </Bloc>
      </div>
    </div>
  );
}

// ---------------------------------------------------------------- Rapport hebdomadaire

type LigneRapport<T> = { commercialId: string | null; nom: string } & T;
type Rapport = {
  titre: string; nomFichier: string; arreteAu: string;
  chiffreAffaires: { lignes: LigneRapport<{ caMois: number; cumulAnnee: number; objectifADate: number; realisation: number; nombreClients: number; objectifAnnuel: number }>[]; total: { caMois: number; cumulAnnee: number; objectifADate: number; objectifAnnuel: number; nombreClients: number } };
  affaires: { lignes: LigneRapport<{ prospectees: number; accrochees: number; transformation: number; carnet: number; carnetEnMois: number | null }>[]; total: { prospectees: number; accrochees: number; carnet: number } };
  recouvrement: { lignes: LigneRapport<{ plus40: number; plus60: number; impayes: number; recouvreSemaine: number; total: number }>[]; total: { plus40: number; plus60: number; impayes: number; recouvreSemaine: number; total: number } };
  affairesEnCours: { commercial: string; code: string; societe: string; client: string; projet: string | null; ville: string | null; caEstime: number | null; statut: string; prochaineAction: string | null; prevueLe: string | null }[];
};

const TH = "px-3 py-2 font-semibold";
const THD = TH + " text-right";
const TD = "whitespace-nowrap px-3 py-2";
const TDD = TD + " text-right font-display";

/** Rapport hebdomadaire de la direction : les trois blocs de l'Excel (CA, affaires, recouvrement) et les affaires en cours, avec l'export Excel. */
export function RapportHebdomadaire({ entite, semaine }: { entite: string; semaine: number }) {
  const [ouvert, setOuvert] = useState(false);
  const [rapport, setRapport] = useState<Rapport | null>(null);
  const [erreur, setErreur] = useState("");
  useEffect(() => {
    if (!ouvert) return;
    let actif = true;
    api<Rapport>(`/commercial/rapport${entite ? `?entite=${entite}` : ""}`)
      .then((r) => { if (actif) { setRapport(r); setErreur(""); } })
      .catch((x) => { if (actif) setErreur(x instanceof ApiError ? x.message : "Le rapport n'a pas pu être chargé."); });
    return () => { actif = false; };
  }, [ouvert, entite]);

  const tableau = (entetes: [string, boolean][], corps: React.ReactNode) => (
    <div className="overflow-x-auto">
      <table className="w-full text-left text-[13px]">
        <thead className="border-b border-bordure bg-fond text-[11px] text-secondaire"><tr>{entetes.map(([l, d]) => <th key={l} className={d ? THD : TH}>{l}</th>)}</tr></thead>
        <tbody>{corps}</tbody>
      </table>
    </div>
  );
  const ligneTotal = "border-t-2 border-bordure-forte bg-fond font-semibold";

  return (
    <section className="rounded-xl border border-bordure bg-white p-4 sm:p-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="font-display text-[16px] font-bold">Rapport hebdomadaire</h2>
          <p className="mt-0.5 text-[12px] text-secondaire">Semaine {semaine} : chiffre d&apos;affaires, affaires et recouvrement par commercial. Mêmes chiffres que les écrans.</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <button type="button" aria-expanded={ouvert} onClick={() => setOuvert((o) => !o)}
            className="inline-flex h-10 cursor-pointer items-center rounded-lg border border-bordure-forte bg-white px-4 text-sm font-semibold hover:bg-fond">
            {ouvert ? "Masquer le rapport" : "Afficher le rapport"}
          </button>
          <a href={`/api/commercial/rapport.xlsx${entite ? `?entite=${entite}` : ""}`}
            className="inline-flex h-10 items-center gap-2 rounded-lg bg-marine px-4 text-sm font-semibold text-white hover:opacity-90">
            <Download className="h-4 w-4" aria-hidden />Exporter en Excel
          </a>
        </div>
      </div>

      {ouvert && (
        <div className="mt-4 flex flex-col gap-5">
          {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
          {!rapport ? (erreur ? null : <AttenteFiche />) : (
            <>
              <p className="text-[12px] text-attenue">{rapport.titre}, arrêté au {formatDate(rapport.arreteAu)}. Montants en DH.</p>
              <div>
                <h3 className="mb-1.5 font-display text-[14px] font-bold">Chiffre d&apos;affaires commercial HT</h3>
                {tableau([["Commercial", false], ["CA du mois", true], ["Cumul annuel", true], ["Objectif à date", true], ["Réalisation", true], ["Clients facturés", true], ["Objectif annuel", true]], (
                  <>
                    {rapport.chiffreAffaires.lignes.map((l) => (
                      <tr key={l.commercialId ?? l.nom} className="border-b border-bordure">
                        <td className={TD + " font-semibold"}>{l.nom}</td><td className={TDD}>{formatDH(l.caMois)}</td><td className={TDD}>{formatDH(l.cumulAnnee)}</td>
                        <td className={TDD}>{formatDH(l.objectifADate)}</td><td className={TDD}>{pct(l.realisation)}</td><td className={TDD}>{entier(l.nombreClients)}</td><td className={TDD}>{formatDH(l.objectifAnnuel)}</td>
                      </tr>
                    ))}
                    <tr className={ligneTotal}>
                      <td className={TD}>Total</td><td className={TDD}>{formatDH(rapport.chiffreAffaires.total.caMois)}</td><td className={TDD}>{formatDH(rapport.chiffreAffaires.total.cumulAnnee)}</td>
                      <td className={TDD}>{formatDH(rapport.chiffreAffaires.total.objectifADate)}</td>
                      <td className={TDD}>{rapport.chiffreAffaires.total.objectifADate > 0 ? pct((rapport.chiffreAffaires.total.cumulAnnee / rapport.chiffreAffaires.total.objectifADate) * 100) : "-"}</td>
                      <td className={TDD}>{entier(rapport.chiffreAffaires.total.nombreClients)}</td><td className={TDD}>{formatDH(rapport.chiffreAffaires.total.objectifAnnuel)}</td>
                    </tr>
                  </>
                ))}
              </div>
              <div>
                <h3 className="mb-1.5 font-display text-[14px] font-bold">Affaires</h3>
                {tableau([["Commercial", false], ["Prospectées", true], ["Accrochées", true], ["Transformation", true], ["Carnet HT", true], ["Carnet en mois", true]], (
                  <>
                    {rapport.affaires.lignes.map((l) => (
                      <tr key={l.commercialId ?? l.nom} className="border-b border-bordure">
                        <td className={TD + " font-semibold"}>{l.nom}</td><td className={TDD}>{entier(l.prospectees)}</td><td className={TDD}>{entier(l.accrochees)}</td>
                        <td className={TDD}>{pct(l.transformation)}</td><td className={TDD}>{formatDH(l.carnet)}</td><td className={TDD}>{l.carnetEnMois == null ? "-" : `${String(l.carnetEnMois).replace(".", ",")} mois`}</td>
                      </tr>
                    ))}
                    <tr className={ligneTotal}>
                      <td className={TD}>Total</td><td className={TDD}>{entier(rapport.affaires.total.prospectees)}</td><td className={TDD}>{entier(rapport.affaires.total.accrochees)}</td>
                      <td className={TDD}>{rapport.affaires.total.prospectees > 0 ? pct((rapport.affaires.total.accrochees / rapport.affaires.total.prospectees) * 100) : "-"}</td>
                      <td className={TDD}>{formatDH(rapport.affaires.total.carnet)}</td><td className={TDD} />
                    </tr>
                  </>
                ))}
              </div>
              <div>
                <h3 className="mb-1.5 font-display text-[14px] font-bold">Recouvrement (balance du jour, TTC)</h3>
                {tableau([["Commercial", false], ["Plus de 40 j", true], ["Plus de 60 j", true], ["Impayés", true], ["Recouvré (semaine)", true], ["Total créances", true]], (
                  <>
                    {rapport.recouvrement.lignes.map((l) => (
                      <tr key={l.commercialId ?? l.nom} className="border-b border-bordure">
                        <td className={TD + " font-semibold"}>{l.nom}</td><td className={TDD}>{formatDH(l.plus40)}</td><td className={TDD}>{formatDH(l.plus60)}</td>
                        <td className={TDD}>{formatDH(l.impayes)}</td><td className={TDD}>{formatDH(l.recouvreSemaine)}</td><td className={TDD}>{formatDH(l.total)}</td>
                      </tr>
                    ))}
                    <tr className={ligneTotal}>
                      <td className={TD}>Total</td><td className={TDD}>{formatDH(rapport.recouvrement.total.plus40)}</td><td className={TDD}>{formatDH(rapport.recouvrement.total.plus60)}</td>
                      <td className={TDD}>{formatDH(rapport.recouvrement.total.impayes)}</td><td className={TDD}>{formatDH(rapport.recouvrement.total.recouvreSemaine)}</td><td className={TDD}>{formatDH(rapport.recouvrement.total.total)}</td>
                    </tr>
                  </>
                ))}
              </div>
              <div>
                <h3 className="mb-1.5 font-display text-[14px] font-bold">Affaires en cours ({rapport.affairesEnCours.length})</h3>
                {rapport.affairesEnCours.length === 0 ? <p className="py-3 text-[13px] text-secondaire">Aucune affaire en cours.</p> : tableau(
                  [["Commercial", false], ["Affaire", false], ["Société", false], ["Client", false], ["Projet", false], ["CA estimé HT", true], ["Statut", false], ["Prochaine action", false], ["Prévue le", false]],
                  rapport.affairesEnCours.map((a) => (
                    <tr key={a.code} className="border-b border-bordure last:border-0">
                      <td className={TD}>{a.commercial}</td><td className={TD + " font-display font-bold text-marine"}>{a.code}</td><td className={TD}>{a.societe}</td>
                      <td className={TD}>{a.client}</td><td className={TD}>{a.projet ?? ""}{a.ville ? ` (${a.ville})` : ""}</td>
                      <td className={TDD}>{a.caEstime == null ? "-" : formatDH(a.caEstime)}</td><td className={TD}>{STATUTS_AFFAIRE[a.statut]?.label ?? a.statut}</td>
                      <td className={TD}>{a.prochaineAction ?? ""}</td><td className={TD}>{a.prevueLe ? formatDate(a.prevueLe) : ""}</td>
                    </tr>
                  )),
                )}
              </div>
            </>
          )}
        </div>
      )}
    </section>
  );
}
