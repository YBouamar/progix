"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { BarreFiltres, filtrerLignes, useFiltres, type ColonneFiltre } from "@/components/barre-filtres";
import { api, ApiError } from "@/lib/api";
import { cn, formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Sheet } from "@/components/ui/sheet";
import { Documents } from "@/components/documents";
import { useThemesEntite } from "@/lib/themes-entite";
import { niveauDalle, NomDalle } from "@/components/dalle";

type ZonePose = {
  projetId: string; projet: string; ville: string | null; bloque: boolean; activite: string; dalleId: string; reference: string; emplacement: string; lieu: string; detail: string | null; surface: number;
  etat: "en_attente" | "a_poser" | "posee"; attente: string | null; chefs: string[];
  pose: { etapeZoneId: string | null; libelle: string; documentExige: string; faitPar: string | null; faitLe: string | null; remarque: string | null; documents: number; peutPoser: boolean };
};
const ETAT: Record<ZonePose["etat"], [string, "neutre" | "violet" | "vert"]> = { en_attente: ["En attente", "neutre"], a_poser: ["À poser", "violet"], posee: ["Posée", "vert"] };
const surface = (n: number) => `${n.toLocaleString("fr-FR")} m²`;

/**
 * Zones d'une activité hors post-tension (dalles alvéolées, plancher réticulé, charpente béton...) dont on suit le chantier : leur avancement et la pose,
 * close par le procès-verbal de fin de pose. Rien d'autre du projet n'est montré au chef de chantier. Une page par activité (décidé le 2026-12-14) ;
 * `vide` est le message affiché sans zone (sans lui, la section disparaît, par exemple quand la fonction n'a pas le droit Chantier).
 */
export function ZonesAPoser({ activite, vide }: { activite: string; vide?: string }) {
  const { lisere } = useThemesEntite();
  const [zones, setZones] = useState<ZonePose[] | null>(null);
  const [ouverte, setOuverte] = useState<string | null>(null);
  // Filtres par colonne (décidé le 2026-12-17), sur la liste chargée ; clés « pose... » pour ne pas croiser ceux des interventions de la même page.
  const colonnes = useMemo<ColonneFiltre<ZonePose>[]>(() => [
    { cle: "poseZone", libelle: "Zone", type: "texte", valeur: (z) => z.reference },
    { cle: "poseProjet", libelle: "Projet", type: "texte", valeur: (z) => z.projet },
    { cle: "poseEmplacement", libelle: "Emplacement", type: "texte", valeur: (z) => z.emplacement },
    { cle: "poseSurface", libelle: "Surface (m²)", type: "nombre", valeur: (z) => z.surface },
    { cle: "poseEtat", libelle: "État", type: "choix", options: Object.entries(ETAT).map(([valeur, [libelle]]) => ({ valeur, libelle })), valeur: (z) => z.etat },
    { cle: "poseChef", libelle: "Chef de chantier", type: "texte", valeur: (z) => z.chefs },
    { cle: "posePoseeLe", libelle: "Posée le", type: "date", valeur: (z) => z.pose.faitLe },
  ], []);
  const barre = useFiltres(colonnes);
  const lignes = useMemo(() => filtrerLignes(zones, barre), [zones, barre]);
  const charger = useCallback(() => {
    api<ZonePose[]>(`/chantier/zones?activite=${encodeURIComponent(activite)}`).then(setZones).catch(() => setZones([]));
  }, [activite]);
  useEffect(() => { charger(); }, [charger]);
  if (!zones) return vide ? <div className="attente mb-6 h-40" /> : null;
  if (zones.length === 0) {
    return vide ? <p className="mb-6 rounded-xl border border-bordure bg-white px-6 py-14 text-center text-secondaire">{vide}</p> : null;
  }
  const zone = zones.find((z) => z.dalleId === ouverte) ?? null;
  const aPoser = zones.filter((z) => z.etat === "a_poser").length;
  return (
    <section className="mb-6 rounded-xl border border-bordure bg-white">
      <div className="border-b border-bordure px-4 py-3 md:px-5">
        <h2 className="font-display text-[16px] font-bold">Zones à poser</h2>
        <p className="text-[13px] text-secondaire">{aPoser} zone{aPoser > 1 ? "s" : ""} à poser. La pose se clôt par le procès-verbal de fin de pose.</p>
      </div>
      <BarreFiltres filtres={barre} className="mb-0 border-b border-bordure px-4 py-3 md:px-5" />
      {lignes.length === 0 && <p className="px-5 py-8 text-center text-[13px] text-secondaire">Aucune zone ne correspond aux filtres.</p>}
      <ul className="divide-y divide-bordure">
        {lignes.map((z) => (
          <li key={z.dalleId}>
            <button type="button" onClick={() => setOuverte(z.dalleId)} style={lisere(z.reference)} className="flex w-full cursor-pointer flex-col gap-1 px-4 py-3 text-left hover:bg-fond md:flex-row md:items-center md:gap-4 md:px-5">
              <span className="min-w-0 flex-1">
                <span className="flex items-center gap-2">
                  <NomDalle className="flex-1 md:flex-none" enLigne reference={z.reference} emplacement={z.lieu} suite={[z.detail, surface(z.surface)].filter(Boolean).join(" · ")} />
                  <span className="md:hidden"><Badge ton={ETAT[z.etat][1]}>{ETAT[z.etat][0]}</Badge></span>
                </span>
                <span className="block text-[13px] font-semibold">{z.projet.split(" · ").slice(1).join(" · ")}</span>
              </span>
              <span className="text-[13px] text-secondaire">{z.etat === "en_attente" ? `En attente : ${z.attente}` : z.etat === "posee" ? `Posée le ${formatDate(z.pose.faitLe!)}` : z.chefs.join(", ") || "Aucun chef de chantier"}</span>
              <span className="hidden md:inline"><Badge ton={ETAT[z.etat][1]}>{ETAT[z.etat][0]}</Badge></span>
            </button>
          </li>
        ))}
      </ul>
      {zone && <PoseZone zone={zone} onFermer={() => setOuverte(null)} onChange={charger} />}
    </section>
  );
}

function PoseZone({ zone, onFermer, onChange }: { zone: ZonePose; onFermer: () => void; onChange: () => void }) {
  const [remarque, setRemarque] = useState("");
  const [erreur, setErreur] = useState("");
  const [occupe, setOccupe] = useState(false);
  const p = zone.pose;
  const poser = async () => {
    setErreur(""); setOccupe(true);
    try { await api(`/chantier/zones/${zone.dalleId}/poser`, { method: "POST", body: JSON.stringify({ remarque }) }); onChange(); onFermer(); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "L'opération a échoué."); }
    finally { setOccupe(false); }
  };
  return (
    <Sheet open onOpenChange={(o) => !o && onFermer()} title={`Zone · ${niveauDalle({ reference: zone.reference, emplacement: zone.lieu })}`}
      description={[zone.projet, zone.ville, zone.activite, zone.reference, zone.detail, surface(zone.surface)].filter(Boolean).join(" · ")}
      footer={<Button variant="outline" onClick={onFermer}>Fermer</Button>}>
      {erreur && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      <div className="mb-4 flex items-center gap-2">
        <Badge ton={ETAT[zone.etat][1]}>{ETAT[zone.etat][0]}</Badge>
        <span className="text-[13px] text-secondaire">Chefs de chantier : {zone.chefs.join(", ") || "aucun"}</span>
      </div>
      {zone.etat === "en_attente" && <p className="text-secondaire">La pose s&apos;ouvre une fois « {zone.attente} » faite.</p>}
      {zone.etat === "posee" && (
        <p className="mb-4 text-[14px]">{p.libelle} faite le {formatDate(p.faitLe!)} par {p.faitPar}{p.remarque ? ` · ${p.remarque}` : ""}.</p>
      )}
      {p.etapeZoneId && zone.etat !== "en_attente" && (
        <Documents contexte="etape_zone" cibleId={p.etapeZoneId} titre={p.documentExige} compact lectureSeule={!p.peutPoser} onChange={onChange}
          aide={p.peutPoser ? "Déposez le procès-verbal signé avant de clore la pose." : undefined} />
      )}
      {p.peutPoser && (
        <div className={cn("mt-4 flex flex-wrap gap-2")}>
          <Input className="max-w-sm" placeholder="Remarque (facultative)" aria-label="Remarque" value={remarque} onChange={(e) => setRemarque(e.target.value)} />
          <Button disabled={occupe || p.documents === 0} onClick={poser}>Clore la pose</Button>
        </div>
      )}
      {zone.etat === "a_poser" && !p.peutPoser && !zone.bloque && <p className="mt-3 text-[13px] text-attenue">La pose est réalisée par un chef de chantier qui suit ce chantier.</p>}
      {zone.bloque && <p className="mt-3 text-[13px] text-attenue">Projet bloqué : le suivi est suspendu.</p>}
    </Sheet>
  );
}
