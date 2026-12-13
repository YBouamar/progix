"use client";

import { BarresHorizontales, Colonnes, COULEUR_UNIQUE } from "@/components/graphes";
import { cn, formatDH, formatNombre } from "@/lib/utils";
import { SOCIETES } from "../commun/libelles";
import { MOIS_COURTS, MOIS_LONGS, type DetailCommercial, type StatCommercial } from "./types";

const pct = (n: number) => `${n.toLocaleString("fr-FR", { maximumFractionDigits: 1 })} %`;
const signe = (n: number) => `${n >= 0 ? "+" : "-"}${formatNombre(Math.abs(n))} DH`;

function Bloc({ label, valeur, alerte, aide }: { label: string; valeur: string; alerte?: boolean; aide?: string }) {
  return (
    <div className="rounded-lg bg-fond px-3.5 py-3">
      <div className="text-[12px] text-secondaire">{label}</div>
      <div className={cn("font-display text-xl font-bold", alerte && "text-rouge-texte")}>{valeur}</div>
      {aide && <div className="text-[11px] text-attenue">{aide}</div>}
    </div>
  );
}

function Carte({ titre, aide, children }: { titre: string; aide?: string; children: React.ReactNode }) {
  return (
    <section className="rounded-xl border border-bordure bg-white p-4 sm:p-5">
      <h3 className="font-display text-[16px] font-bold">{titre}</h3>
      {aide && <p className="mb-3 mt-0.5 text-[12px] text-secondaire">{aide}</p>}
      {!aide && <div className="mb-3" />}
      {children}
    </section>
  );
}

/** Détail d'un commercial : chiffres de l'année, CA mensuel, entonnoir de conversion et motifs de perte. */
export function DetailCommercialVue({ stat, detail, annee, mienne }: { stat: StatCommercial; detail: DetailCommercial; annee: number; mienne: boolean }) {
  const mensuel = detail.mensuel;
  return (
    <div className="flex min-w-0 flex-col gap-4">
      <section className="rounded-xl border border-bordure bg-white p-4 sm:p-5">
        <div className="flex flex-wrap items-baseline justify-between gap-2">
          <h2 className="font-display text-xl font-bold">{mienne ? "Mes objectifs" : detail.nom}</h2>
          <span className="text-[13px] text-secondaire">
            Objectif annuel {formatDH(detail.objectif)}
            {detail.objectifs.length > 1 && ` (${detail.objectifs.map((o) => `${SOCIETES[o.entite] ?? o.entite} : ${formatNombre(o.montant)}`).join(", ")})`}
          </span>
        </div>
        <div className="mt-4 grid grid-cols-2 gap-3 lg:grid-cols-4">
          <Bloc label="Attendu à date" valeur={formatDH(stat.attendu)} />
          <Bloc label="Réalisé (CA commercial HT)" valeur={formatDH(stat.realise)} />
          <Bloc label="Écart" valeur={signe(stat.ecart)} alerte={stat.ecart < 0} />
          <Bloc label="Réalisation" valeur={pct(stat.realisation)} />
          <Bloc label="Taux de conversion" valeur={pct(stat.conversion)} aide={`${stat.gagnees} accrochée(s) sur ${stat.cloturees} clôturée(s)`} />
          <Bloc label="Affaires en cours" valeur={String(stat.enCours)} />
          <Bloc label="Prospects devenus clients" valeur={String(stat.prospectsConvertis)} aide={`en ${annee}`} />
          <Bloc label="CA du mois" valeur={formatDH(stat.caMois)} />
        </div>
      </section>

      <Carte titre={`CA commercial HT par mois, ${annee}`}
        aide={`Objectif mensuel moyen : ${formatDH(detail.objectifMensuel)} (objectif annuel divisé par 12).`}>
        <Colonnes categories={MOIS_COURTS} format={(n) => `${formatNombre(n)} DH`} tableau
          series={[{ id: "ca", label: "CA commercial HT", couleur: COULEUR_UNIQUE, valeurs: mensuel }]}
          detailCategorie={(i) => `${MOIS_LONGS[i]} ${annee}`} />
      </Carte>

      <div className="grid gap-4 lg:grid-cols-2">
        <Carte titre="Entonnoir de conversion" aide={`Affaires créées en ${annee} ayant atteint chaque étape ; taux de passage depuis l'étape précédente.`}>
          <BarresHorizontales unite="Affaires" format={(n) => String(n)} vide="Aucune affaire créée cette année."
            donnees={detail.entonnoir.map((e) => ({
              id: e.code, label: e.libelle, valeur: e.nombre,
              detail: `${e.taux !== null ? `${pct(e.taux)} de passage, ` : ""}${pct(e.part)} des affaires créées`,
            }))} />
        </Carte>
        <Carte titre="Motifs des affaires ratées" aide={`Affaires ratées clôturées en ${annee}, du motif le plus fréquent au moins fréquent.`}>
          <BarresHorizontales unite="Affaires ratées" format={(n) => String(n)} vide="Aucune affaire ratée cette année."
            donnees={detail.motifs.map((m) => ({ id: m.motif, label: m.libelle, valeur: m.nombre }))} />
        </Carte>
      </div>
    </div>
  );
}
