"use client";

import { cn, formatNombre, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { type Adapt, ecartSurfaceAdapt } from "../../projets/[id]/adapt";
import { type ChiffrageAdapt, FichierAdapt, FichiersEnAttente, MessagesImport, useImportAdapt, ZoneDepot } from "./import-adapt";

const avecPt = (a: Adapt | null) => !!a?.fichierPt;
const avecRebar = (a: Adapt | null) => !!a?.fichierRebar;

/** Vrai si les fichiers lus pour la dalle ne sont pas ceux que le chiffrage du devis reprend. */
export function aReprendre(ligne: ChiffrageAdapt["lignes"][number], a: Adapt | null) {
  if (!a) return false;
  const cables = (l: { torons: number; ancrages: number; gaine: number }[]) => [...l].sort((x, y) => x.torons - y.torons).map((s) => `${s.torons}:${s.ancrages}:${s.gaine}`).join("|");
  return (avecPt(a) && (ligne.ratioActif !== a.ratioActif || cables(ligne.systemes) !== cables(a.systemes))) || (avecRebar(a) && ligne.ratioPassif !== a.ratioPassif);
}

/**
 * Étape 1 de la fiche du devis : dépôt des exports ADAPT (PTTotal et RebarTotal) de toutes les dalles, d'un seul geste.
 * Chaque fichier est reconnu et lu par le serveur, puis rattaché à sa dalle par la surface du plancher ; dans le doute, on choisit la dalle ici.
 */
export function FichiersAdapt({ devis, modifiable, occupe, bloque, onGenerer, onSaisir, onImporte }: {
  devis: ChiffrageAdapt; modifiable: boolean; occupe: boolean;
  /** Motif qui empêche de générer le chiffrage (brouillon non enregistré), ou null. */
  bloque: string | null;
  onGenerer: () => void; onSaisir: () => void;
  /** Des fichiers viennent d'être rattachés à ces dalles : le devis se met à jour. */
  onImporte: (dalles: string[]) => void;
}) {
  const imp = useImportAdapt({ devis, modifiable, onImporte });
  const { dalles, erreur, envoi, jeu, lignes } = imp;

  if (!dalles) return <div className="mt-5 rounded-xl border border-bordure bg-white p-8 text-center text-secondaire" role={erreur ? "alert" : "status"}>{erreur || "Chargement des dalles..."}</div>;

  const lusNb = lignes.reduce((n, { d }) => n + (avecPt(jeu(d)) ? 1 : 0) + (avecRebar(jeu(d)) ? 1 : 0), 0);
  const sansPt = lignes.filter(({ d }) => !avecPt(jeu(d))).length;
  const reprise = lignes.some(({ l, d }) => aReprendre(l, jeu(d)));

  return (
    <div className="mt-5 space-y-5">
      <ZoneDepot imp={imp} />
      <MessagesImport imp={imp} />
      <FichiersEnAttente imp={imp} />

      <section className="overflow-x-auto rounded-xl border border-bordure bg-white">
        <table className="tableau-cartes w-full min-w-[980px] text-left">
          <thead className="bg-fond text-[12px] text-secondaire">
            <tr>
              <th className="px-4 py-3 font-semibold">Dalle</th>
              <th className="px-4 py-3 font-semibold">PTTotal</th>
              <th className="px-4 py-3 font-semibold">RebarTotal</th>
              <th className="px-4 py-3 text-right font-semibold">Surface</th>
              <th className="px-4 py-3 text-right font-semibold">Ratio actif</th>
              <th className="px-4 py-3 text-right font-semibold">Ratio passif</th>
              <th className="px-4 py-3 font-semibold">Ancrages et gaines lus</th>
              <th className="px-4 py-3 font-semibold">État</th>
            </tr>
          </thead>
          <tbody>
            {lignes.map(({ l, d }) => {
              const a = jeu(d);
              const pt = avecPt(a), rebar = avecRebar(a);
              const surface = d?.surface ?? l.surface;
              const ecart = a ? ecartSurfaceAdapt(a, surface) : 0;
              const fichier = (genre: "pt" | "rebar") => (
                <td className="max-w-[220px] px-4 py-3.5 align-top text-[13px]">
                  <FichierAdapt imp={imp} a={a} genre={genre} dalleId={l.dalleId} reference={l.reference} />
                </td>
              );
              return (
                <tr key={l.id} className="border-t border-bordure">
                  <td className="whitespace-nowrap px-4 py-3.5 align-top">
                    <div className="font-display font-bold text-marine">{l.reference}</div>
                    <div className="text-[13px] text-secondaire">{l.emplacement}</div>
                  </td>
                  {fichier("pt")}
                  {fichier("rebar")}
                  <td className="whitespace-nowrap px-4 py-3.5 text-right align-top">
                    <div className="font-display font-bold">{surface > 0 ? formatSurface(surface) : "À renseigner"}</div>
                    {a && <div className={cn("text-[12px]", ecart !== 0 && surface > 0 ? "text-orange-texte" : "text-secondaire")}>
                      Fichier : {formatNombre(a.surfacePlancher)}{ecart !== 0 && surface > 0 ? `, écart de ${formatNombre(Math.abs(ecart))}` : ""}
                    </div>}
                  </td>
                  <td className="px-4 py-3.5 text-right align-top font-display font-bold">{pt ? formatNombre(a!.ratioActif) : <span className="font-sans font-normal text-secondaire">À lire</span>}</td>
                  <td className="px-4 py-3.5 text-right align-top font-display font-bold">{rebar ? formatNombre(a!.ratioPassif) : <span className="font-sans font-normal text-secondaire">À lire</span>}</td>
                  <td className="px-4 py-3.5 align-top text-[13px]">
                    {pt ? a!.systemes.map((s) => <div key={s.torons}>S{s.torons} : {s.ancrages} ancrage{s.ancrages > 1 ? "s" : ""}, {formatNombre(s.gaine)} m</div>) : <span className="text-secondaire">À lire dans PTTotal</span>}
                  </td>
                  <td className="px-4 py-3.5 align-top">
                    {pt && rebar ? <Badge ton="vert">Complet</Badge>
                      : pt ? <Badge ton="orange">RebarTotal manquant</Badge>
                      : rebar ? <Badge ton="orange">PTTotal manquant</Badge>
                      : <Badge>Aucun fichier</Badge>}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </section>

      <p className="max-w-[80ch] text-[13px] text-secondaire">
        La surface reste celle de la dalle : un écart avec le fichier est signalé, jamais appliqué d&apos;office. Une dalle sans surface prend celle du fichier, arrondie au m².{" "}
        Un type d&apos;ancrage absent de la liste ({devis.typesAncrage.map((t) => `S${t}`).join(", ")}) refuse le fichier et dit pourquoi.
      </p>

      {modifiable && (
        <div className="flex flex-wrap items-center gap-3 rounded-xl border border-bordure bg-white px-5 py-4">
          <div className="min-w-[260px] flex-1 text-[13px] text-secondaire">
            {lusNb === 0 ? "Aucun fichier lu pour l'instant. Vous pouvez aussi saisir les ratios, les ancrages et les gaines à la main."
              : reprise ? `${lusNb} fichier${lusNb > 1 ? "s" : ""} lu${lusNb > 1 ? "s" : ""} sur ${lignes.length * 2}. Le chiffrage ne reprend pas encore toutes ces données : générez-le.${sansPt > 0 ? " Le prix se calcule avec le ratio actif : les dalles sans PTTotal resteront à compléter." : ""}`
              : `${lusNb} fichier${lusNb > 1 ? "s" : ""} lu${lusNb > 1 ? "s" : ""} sur ${lignes.length * 2}. Le chiffrage reprend déjà ces données.`}
          </div>
          <Button variant="outline" onClick={onSaisir}>{lusNb === 0 ? "Saisir à la main" : "Voir le chiffrage"}</Button>
          <Button disabled={occupe || envoi || lusNb === 0 || !!bloque} title={bloque ?? (lusNb === 0 ? "Déposez d'abord au moins un fichier ADAPT" : undefined)} onClick={onGenerer}>
            {reprise || lusNb === 0 ? "Générer le chiffrage" : "Régénérer le chiffrage"}
          </Button>
        </div>
      )}
    </div>
  );
}
