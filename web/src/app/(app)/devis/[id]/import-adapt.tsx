"use client";

/**
 * Import des exports ADAPT (PTTotal et RebarTotal) : état, envoi, rattachement et pièces d'écran communes à la fiche du devis
 * et à la pré-exécution, qui composent chacune leur tableau.
 */
import { useEffect, useRef, useState } from "react";
import { Upload } from "lucide-react";
import { api } from "@/lib/api";
import { cn, formatDate, formatDateHeure, formatNombre, formatSurface } from "@/lib/utils";
// Dépôt fait par cette fenêtre : la fiche du projet ne propose pas d'actualiser pour sa propre action.
import { FENETRE } from "@/lib/saisie";
import { Button } from "@/components/ui/button";
import type { Adapt } from "../../projets/[id]/adapt";
import type { DevisDetail } from "../types";
import { citerDalle, niveauDalle, NomDalle } from "@/components/dalle";

export type DalleImport = { id: string; reference: string; niveauLabel: string; emplacement?: string; surface: number; adapt: Adapt | null; adaptPreExecution: Adapt | null };
/** Chiffrage qui reprend les exports ADAPT : un devis, ou la pré-exécution du projet. */
export type ChiffrageAdapt = {
  projetId: string; typesAncrage: number[];
  lignes: Pick<DevisDetail["lignes"][number], "id" | "dalleId" | "reference" | "emplacement" | "surface" | "ratioActif" | "ratioPassif" | "systemes">[];
};
type Resultat = {
  nom: string; genre: "pt" | "rebar" | null; etat: "rattache" | "attente" | "refuse"; dalleId: string | null; reference: string | null; emplacement?: string | null;
  message: string | null; surface: number; ratio: number; proposee: string | null; avertissements: string[];
};
/** Fichier lu mais pas rattaché : le fichier reste dans le navigateur jusqu'au choix de sa dalle. */
type Attente = { cle: number; fichier: File; lu: Resultat; dalleIds: string[] };
/** Fichier déjà lu pour une dalle, à appliquer aussi à d'autres dalles du même modèle (étages courants). */
type Partage = { genre: "pt" | "rebar"; nom: string; fichierId: string; source: string };

export const NOM_ADAPT = { pt: "PTTotal", rebar: "RebarTotal" } as const;
const NOM = NOM_ADAPT;

export type ImportAdapt = ReturnType<typeof useImportAdapt>;

export function useImportAdapt({ devis, phase, modifiable, onImporte }: {
  devis: ChiffrageAdapt; modifiable: boolean;
  /** « pre_execution » : les exports de la pré-exécution, déposés et lus à part de ceux du devis. */
  phase?: "pre_execution";
  /** Des fichiers viennent d'être rattachés à ces dalles : le devis se met à jour, la pré-exécution se recalcule. */
  onImporte: (dalles: string[]) => void;
}) {
  const [dalles, setDalles] = useState<DalleImport[] | null>(null);
  const [peutImporter, setPeutImporter] = useState(false);
  const [erreur, setErreur] = useState("");
  const [attente, setAttente] = useState<Attente[]>([]);
  const [partage, setPartage] = useState<Partage | null>(null);
  const [partageIds, setPartageIds] = useState<string[]>([]);
  const [refus, setRefus] = useState<Resultat[]>([]);
  const [notes, setNotes] = useState<string[]>([]);
  const [bilan, setBilan] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const champ = useRef<HTMLInputElement>(null);
  const champLigne = useRef<HTMLInputElement>(null);
  const cible = useRef<string | null>(null);
  const compteur = useRef(0);

  const surImport = useRef(onImporte);
  useEffect(() => { surImport.current = onImporte; });

  const ids = devis.lignes.map((l) => l.dalleId);
  useEffect(() => {
    api<{ dalles: DalleImport[]; peutImporterAdapt: boolean }>(`/projets/${devis.projetId}/dalles`)
      .then((r) => { setDalles(r.dalles); setPeutImporter(r.peutImporterAdapt); })
      .catch(() => setErreur("Les dalles du projet n'ont pas pu être chargées."));
  }, [devis.projetId]);

  const ouvert = modifiable && peutImporter;

  /** Envoie des fichiers ; `dalleId` désigne la dalle de tous, sinon le serveur rapproche chacun par sa surface. */
  const envoyer = async (fichiers: File[], dalleId?: string) => {
    if (fichiers.length === 0) return;
    setEnvoi(true); setErreur(""); setBilan(""); setRefus([]); setNotes([]);
    const corps = new FormData();
    fichiers.forEach((f) => { corps.append("fichiers", f); corps.append("dalles", dalleId ?? ""); });
    ids.forEach((i) => corps.append("candidates", i));
    if (phase) corps.append("phase", phase);
    try {
      const res = await fetch(`/api/projets/${devis.projetId}/dalles/adapt`, { method: "POST", body: corps, credentials: "include", headers: { "X-Progix-Fenetre": FENETRE } });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(res.status === 403 ? "Votre rôle ne permet pas d'importer les fichiers ADAPT." : data.message ?? "Lecture des fichiers impossible.");
      const lus = data.fichiers as Resultat[];
      const maj = data.dalles as DalleImport[];
      setDalles((prec) => (prec ?? []).map((d) => maj.find((m) => m.id === d.id) ?? d));
      const enAttente = lus.flatMap((lu, i) => (lu.etat === "attente" ? [{ cle: ++compteur.current, fichier: fichiers[i], lu, dalleIds: lu.proposee ? [lu.proposee] : [] }] : []));
      setAttente((prec) => [...prec, ...enAttente]);
      setRefus(lus.filter((l) => l.etat === "refuse"));
      setNotes(lus.flatMap((l) => l.avertissements.map((m) => `${citerDalle({ reference: l.reference ?? "", emplacement: l.emplacement })} : ${m}`)));
      const n = lus.filter((l) => l.etat === "rattache").length;
      if (n > 0) surImport.current(maj.map((d) => d.id));
      setBilan(n === 0 ? "" : n === 1 ? "1 fichier lu et rattaché à sa dalle." : `${n} fichiers lus et rattachés à leur dalle.`);
      return lus;
    } catch (e) {
      setErreur(e instanceof Error ? e.message : "Lecture des fichiers impossible.");
    } finally { setEnvoi(false); }
  };

  async function rattacher(a: Attente) {
    const lus = await envoyer([a.fichier], a.dalleIds.join(","));
    if (lus?.[0]?.etat === "rattache") setAttente((prec) => prec.filter((x) => x.cle !== a.cle));
  }

  /** Reprend le fichier déjà lu pour une dalle et le rattache aux dalles cochées : un même export sert à tous les étages d'un même modèle. */
  async function appliquer(p: Partage) {
    setErreur("");
    try {
      const rep = await fetch(`/api/fichiers/${p.fichierId}/contenu`, { credentials: "include" });
      if (!rep.ok) throw new Error("Le fichier n'a pas pu être relu.");
      const fichier = new File([await rep.blob()], p.nom, { type: "application/rtf" });
      const lus = await envoyer([fichier], partageIds.join(","));
      if (lus?.[0]?.etat === "rattache") { setPartage(null); setPartageIds([]); }
    } catch (e) { setErreur(e instanceof Error ? e.message : "Le fichier n'a pas pu être appliqué."); }
  }

  // Lignes du chiffrage avec leur dalle, et les exports lus dans la phase affichée.
  const jeu = (d: DalleImport | null) => (phase ? d?.adaptPreExecution : d?.adapt) ?? null;
  const lignes = devis.lignes.map((l) => ({ l, d: dalles?.find((x) => x.id === l.dalleId) ?? null }));

  return {
    dalles, ouvert, erreur, bilan, refus, notes, envoi, envoyer, attente, setAttente, rattacher,
    partage, setPartage, partageIds, setPartageIds, appliquer, champ, champLigne, cible, jeu, lignes,
  };
}

/** Dépôt de plusieurs fichiers à la fois, par glisser-déposer ou parcours ; porte aussi le champ du dépôt sur une dalle. */
export function ZoneDepot({ imp, compacte }: { imp: ImportAdapt; compacte?: boolean }) {
  const { envoi, envoyer, champ, champLigne, cible } = imp;
  const [survol, setSurvol] = useState(false);
  if (!imp.ouvert) return null;
  return (
    <section
      onDragOver={(e) => { e.preventDefault(); setSurvol(true); }} onDragLeave={() => setSurvol(false)}
      onDrop={(e) => { e.preventDefault(); setSurvol(false); if (!envoi) void envoyer(Array.from(e.dataTransfer.files)); }}
      className={cn("flex flex-wrap items-center rounded-xl border-2 border-dashed bg-white", compacte ? "gap-3 px-4 py-2.5" : "gap-5 px-6 py-7", survol ? "border-marine bg-fond" : "border-bordure-forte")}>
      <Upload size={compacte ? 20 : 36} className="shrink-0 text-marine" aria-hidden />
      <div className={cn("flex-1", compacte ? "min-w-[200px]" : "min-w-[260px]")}>
        <h3 className={cn("font-bold", compacte ? "text-[14px]" : "text-[16px]")}>Déposez ici les fichiers PTTotal et RebarTotal</h3>
        {!compacte && (
          <p className="mt-1 max-w-[70ch] text-[13px] text-secondaire">
            Plusieurs fichiers à la fois, pour toutes les dalles (.rtf ou .rtf.doc). PROGIX reconnaît le type de chaque fichier, lit la surface, les ratios, les types d&apos;ancrage, les ancrages et les gaines, puis vous demande la dalle quand la surface ne suffit pas à la désigner.
          </p>
        )}
      </div>
      <input ref={champ} type="file" multiple accept=".doc,.rtf" className="hidden"
        onChange={(e) => { const f = Array.from(e.target.files ?? []); e.target.value = ""; void envoyer(f); }} />
      <input ref={champLigne} type="file" accept=".doc,.rtf" className="hidden"
        onChange={(e) => { const f = Array.from(e.target.files ?? []); e.target.value = ""; if (cible.current) void envoyer(f, cible.current); }} />
      <Button disabled={envoi} onClick={() => champ.current?.click()}>{envoi ? "Lecture..." : "Parcourir"}</Button>
    </section>
  );
}

/** Ce que la lecture a donné : erreur, bilan, fichiers refusés et avertissements. */
export function MessagesImport({ imp }: { imp: ImportAdapt }) {
  const { erreur, bilan, refus, notes } = imp;
  return (
    <>
      {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
      {bilan && <div role="status" className="rounded-lg bg-vert-fond px-4 py-3 text-vert-texte">{bilan}</div>}
      {refus.length > 0 && (
        <div role="alert" className="space-y-1 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">
          <p className="font-bold">{refus.length === 1 ? "Un fichier n'a pas été repris" : `${refus.length} fichiers n'ont pas été repris`}</p>
          {refus.map((r, i) => <p key={i} className="text-[13px]"><span className="font-semibold">{r.nom}</span> : {r.message}</p>)}
        </div>
      )}
      {notes.length > 0 && (
        <div role="status" className="space-y-1 rounded-lg bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
          {notes.map((m, i) => <p key={i}>{m}</p>)}
        </div>
      )}
    </>
  );
}

/** Fichiers qui attendent leur dalle, et fichier déjà lu à appliquer à d'autres dalles. */
export function FichiersEnAttente({ imp }: { imp: ImportAdapt }) {
  const { attente, setAttente, rattacher, partage, setPartage, partageIds, setPartageIds, appliquer, envoi, lignes } = imp;
  return (
    <>
      {attente.map((a) => (
        <section key={a.cle} className="flex flex-wrap items-end gap-3 rounded-xl bg-orange-fond px-5 py-4 text-orange-texte">
          <div className="min-w-[260px] flex-1">
            <div className="font-bold">Un fichier attend sa dalle</div>
            <div className="text-[13px]">
              {a.lu.nom}, {a.lu.genre ? NOM[a.lu.genre] : "export"} : surface lue {formatSurface(a.lu.surface)}, ratio {a.lu.genre === "rebar" ? "passif" : "actif"} {formatNombre(a.lu.ratio)} kg/m²
            </div>
          </div>
          <fieldset className="flex max-h-44 flex-col gap-1 overflow-y-auto rounded-lg bg-white px-3 py-2 text-[13px] text-texte">
            <legend className="px-1 text-[12px] text-orange-texte">Dalles concernées (plusieurs si le modèle est le même)</legend>
            {lignes.map(({ l, d }) => (
              <label key={l.dalleId} className="flex cursor-pointer items-center gap-2">
                <input type="checkbox" checked={a.dalleIds.includes(l.dalleId)}
                  onChange={(e) => setAttente((prec) => prec.map((x) => (x.cle === a.cle ? { ...x, dalleIds: e.target.checked ? [...x.dalleIds, l.dalleId] : x.dalleIds.filter((i) => i !== l.dalleId) } : x)))} />
                <NomDalle enLigne reference={l.reference} emplacement={l.emplacement} suite={formatSurface(d?.surface ?? l.surface)} />
              </label>
            ))}
          </fieldset>
          <Button variant="outline" disabled={envoi || a.dalleIds.length === 0} onClick={() => rattacher(a)}>Rattacher</Button>
          <Button variant="ghost" disabled={envoi} onClick={() => setAttente((prec) => prec.filter((x) => x.cle !== a.cle))}>Écarter</Button>
        </section>
      ))}

      {partage && (
        <section className="flex flex-wrap items-end gap-3 rounded-xl bg-fond px-5 py-4">
          <div className="min-w-[260px] flex-1">
            <div className="font-bold">Appliquer le {NOM[partage.genre]} de {niveauDalle(lignes.find(({ l }) => l.dalleId === partage.source)?.l ?? { reference: "cette dalle" })} à d&apos;autres dalles</div>
            <div className="text-[13px] text-secondaire">{partage.nom} : les valeurs lues (ratio, ancrages, gaines) sont reprises pour chaque dalle cochée, qui garde sa propre surface.</div>
          </div>
          <fieldset className="flex max-h-44 flex-col gap-1 overflow-y-auto rounded-lg bg-white px-3 py-2 text-[13px]">
            <legend className="px-1 text-[12px] text-secondaire">Dalles concernées</legend>
            {lignes.filter(({ l }) => l.dalleId !== partage.source).map(({ l, d }) => (
              <label key={l.dalleId} className="flex cursor-pointer items-center gap-2">
                <input type="checkbox" checked={partageIds.includes(l.dalleId)}
                  onChange={(e) => setPartageIds((prec) => (e.target.checked ? [...prec, l.dalleId] : prec.filter((i) => i !== l.dalleId)))} />
                <NomDalle enLigne reference={l.reference} emplacement={l.emplacement} suite={formatSurface(d?.surface ?? l.surface)} />
              </label>
            ))}
          </fieldset>
          <Button disabled={envoi || partageIds.length === 0} onClick={() => appliquer(partage)}>Appliquer</Button>
          <Button variant="ghost" disabled={envoi} onClick={() => { setPartage(null); setPartageIds([]); }}>Annuler</Button>
        </section>
      )}
    </>
  );
}

/** Un export d'une dalle : son nom et sa date de lecture, ou « Manquant », avec les gestes pour le déposer, le remplacer ou le réutiliser. */
export function FichierAdapt({ imp, a, genre, dalleId, reference, empile }: {
  imp: ImportAdapt; a: Adapt | null; genre: "pt" | "rebar"; dalleId: string; reference: string;
  /** Colonne étroite : l'intitulé de l'export et sa date (ou « Manquant ») tiennent sur la première ligne. */
  empile?: boolean;
}) {
  const { ouvert, envoi, lignes, champLigne, cible, setPartage, setPartageIds } = imp;
  const l = { dalleId, reference };
  const present = genre === "pt" ? !!a?.fichierPt : !!a?.fichierRebar;
  const nom = genre === "pt" ? a?.fichierPt : a?.fichierRebar;
  const id = genre === "pt" ? a?.fichierPtId : a?.fichierRebarId;
  const choisir = () => { cible.current = l.dalleId; champLigne.current?.click(); };
  const intitule = empile && <span className="mr-1.5 text-[11px] font-semibold text-attenue">{NOM[genre]}</span>;
  const lu = present && <span className="text-vert-texte" title={empile ? `Lu le ${formatDateHeure(a!.importeLe)}` : undefined}>Lu le {empile ? formatDate(a!.importeLe) : formatDateHeure(a!.importeLe)}</span>;
  return (
    <>
      {present ? (
        <>
          {empile && <div>{intitule}{lu}</div>}
          {id
            ? <a href={`/api/fichiers/${id}/contenu`} className="block truncate font-semibold text-marine hover:underline" title={`Ouvrir ${nom}`}>{nom}</a>
            : <div className="truncate font-semibold" title={nom ?? undefined}>{nom}</div>}
          {!empile && <div>{lu}</div>}
          <div className={empile ? "whitespace-nowrap" : "contents"}>
            {ouvert && <button type="button" disabled={envoi} onClick={choisir} className="cursor-pointer text-[12px] font-semibold text-marine hover:underline disabled:opacity-50 max-md:min-h-11 max-md:px-2" aria-label={`Remplacer le ${NOM[genre]} de la dalle ${l.reference}`}>Remplacer</button>}
            {ouvert && id && lignes.length > 1 && <button type="button" disabled={envoi} onClick={() => { setPartage({ genre, nom: nom ?? NOM[genre], fichierId: id, source: l.dalleId }); setPartageIds([]); }} className={cn("cursor-pointer text-[12px] font-semibold text-marine hover:underline disabled:opacity-50 max-md:min-h-11 max-md:px-2", empile ? "ml-2" : "ml-3")} aria-label={`Appliquer le ${NOM[genre]} de la dalle ${l.reference} à d'autres dalles`} title={empile ? "Appliquer ce fichier à d'autres dalles" : undefined}>{empile ? "Copier" : <>Appliquer à d&apos;autres dalles</>}</button>}
          </div>
        </>
      ) : (
        <>
          <div>{intitule}<span className="font-semibold text-orange-texte">Manquant</span></div>
          {ouvert && <button type="button" disabled={envoi} onClick={choisir} className="cursor-pointer text-[12px] font-semibold text-marine hover:underline disabled:opacity-50 max-md:min-h-11 max-md:px-2" aria-label={`Déposer le ${NOM[genre]} de la dalle ${l.reference}`}>Déposer le fichier</button>}
        </>
      )}
    </>
  );
}
