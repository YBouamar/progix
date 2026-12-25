"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { api, ApiError } from "@/lib/api";
import { formatDate, formatSurface } from "@/lib/utils";
import { useActualisation } from "@/lib/temps-reel";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { Documents } from "@/components/documents";
import { niveauDalle, NomDalle } from "@/components/dalle";

type Coffrage = {
  dalleId: string; projetId: string; reference: string; emplacement: string; projet: string; projetCode: string; ville: string | null; entite: string; surface: number;
  /** Plans validés par le bureau de contrôle : le coffrage attend depuis ce jour. */
  depuis: string | null;
};
export type VueReceptions = { voit: boolean; peutReceptionner: boolean; dalles: Coffrage[] };

/** Coffrages à réceptionner, relus dès qu'une étape, une dalle ou un projet change. */
export function useReceptions() {
  const [vue, setVue] = useState<VueReceptions | null>(null);
  const charger = useCallback(() => { api<VueReceptions>("/logistique/receptions").then(setVue).catch(() => undefined); }, []);
  useEffect(() => { charger(); }, [charger]);
  useActualisation(["type:EtapeDalle", "type:Dalle", "type:Projet"], charger, { forcer: true });
  return { vue, charger };
}

/** Onglet « Réceptions de coffrage » (décidé le 2026-12-25) : l'étape 3 du suivi, faite ici par le responsable logistique. */
export function Receptions({ vue, demandee, onFermer, onChange }: { vue: VueReceptions; demandee: string | null; onFermer: () => void; onChange: () => void }) {
  const [saisie, setSaisie] = useState<Coffrage | null>(null);
  const [message, setMessage] = useState("");
  // Lien d'un avis : la saisie s'ouvre d'office, ou l'on dit pourquoi elle n'est plus à faire.
  useEffect(() => {
    if (!demandee) return;
    const d = vue.dalles.find((x) => x.dalleId === demandee);
    if (d && vue.peutReceptionner) { setMessage(""); setSaisie(d); }
    else if (!d) setMessage("Ce coffrage n'est plus à réceptionner : il l'a déjà été, ou son projet est bloqué.");
    // La liste relue ensuite ne rouvre pas la saisie : seul un nouveau lien le fait.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [demandee]);
  const fermer = () => { setSaisie(null); onFermer(); };

  return (
    <div>
      {message && <div role="status" className="mb-4 rounded-lg bg-vert-fond px-4 py-3 text-vert-texte">{message}</div>}
      <p className="mb-4 text-[13px] text-secondaire">Dalles dont les plans sont validés par le bureau de contrôle. Une photo du coffrage est exigée ; la commande usine s&apos;ouvre ensuite.</p>
      {vue.dalles.length === 0 ? (
        <div className="rounded-xl border border-bordure bg-white px-6 py-14 text-center">
          <div className="font-display font-bold">Aucun coffrage à réceptionner</div>
          <div className="text-secondaire">Une dalle apparaît ici dès que ses plans sont validés par le bureau de contrôle, à l&apos;étape 3 de son suivi.</div>
        </div>
      ) : <ListeCoffrages dalles={vue.dalles} action={vue.peutReceptionner ? (d) => <Button size="sm" className="max-md:h-11 max-md:w-full" onClick={() => { setMessage(""); setSaisie(d); }}>Réceptionner le coffrage</Button> : undefined} />}
      {saisie && <Reception d={saisie} onClose={fermer} onFait={() => { setMessage(`Coffrage réceptionné : ${niveauDalle(saisie)}, ${saisie.projet}. Sa commande usine est à créer.`); fermer(); onChange(); }} />}
    </div>
  );
}

/** Une ligne par dalle : le niveau et le projet en évidence, l'attente, l'action. */
function ListeCoffrages({ dalles, action }: { dalles: Coffrage[]; action?: (d: Coffrage) => React.ReactNode }) {
  return (
    <ul className="divide-y divide-bordure rounded-xl border border-bordure bg-white">
      {dalles.map((d) => (
        <li key={d.dalleId} data-coffrage={d.reference} className="grid items-center gap-x-5 gap-y-1.5 px-4 py-3 md:grid-cols-[minmax(200px,1fr)_minmax(200px,1.2fr)_auto_minmax(0,auto)] md:px-5">
          <NomDalle reference={d.reference} emplacement={d.emplacement} suite={d.surface > 0 && formatSurface(d.surface)} />
          <span className="min-w-0">
            <span className="block break-words font-semibold">{d.projet}</span>
            <span className="block text-[13px] text-secondaire">{[d.entite, d.ville].filter(Boolean).join(" · ")}</span>
          </span>
          <span className="text-[13px] text-secondaire md:w-44">{d.depuis ? `Plans validés le ${formatDate(d.depuis)}` : ""}</span>
          <span className="md:text-right">{action?.(d)}</span>
        </li>
      ))}
    </ul>
  );
}

/** Saisie de la réception, sans quitter la page : photo du coffrage et remarque. */
function Reception({ d, onClose, onFait }: { d: Coffrage; onClose: () => void; onFait: () => void }) {
  const [photos, setPhotos] = useState(0);
  const [remarque, setRemarque] = useState("");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  async function enregistrer() {
    setEnvoi(true); setErreur("");
    try { await api(`/logistique/receptions/${d.dalleId}`, { method: "POST", body: JSON.stringify({ remarque }) }); onFait(); }
    catch (e) { setErreur(e instanceof ApiError ? (e.status === 403 ? "Votre fonction ne permet pas cette action." : e.message) : "Enregistrement impossible."); setEnvoi(false); }
  }
  return (
    <Modal large open onOpenChange={(o) => !o && onClose()} title={`Réception du coffrage · ${niveauDalle(d)}`} description={`${d.projet} · ${d.reference}`}
      footer={<><Button variant="outline" onClick={onClose}>Fermer</Button><Button disabled={envoi || photos === 0} title={photos === 0 ? "Ajoutez d'abord une photo du coffrage" : undefined} onClick={enregistrer}>{envoi ? "Enregistrement..." : "Valider la réception"}</Button></>}>
      <Documents compact contexte="photo_etape" cibleId={d.dalleId} categorie="3" titre="Photos du coffrage" onNombre={setPhotos} />
      {photos === 0 && <p className="text-[12px] text-secondaire">Au moins une photo est exigée.</p>}
      <textarea rows={2} aria-label="Remarque" placeholder="Remarque (facultative)" value={remarque} onChange={(e) => setRemarque(e.target.value)}
        className="mt-3 w-full rounded-lg border border-bordure-forte px-3 py-2 text-sm max-md:text-[16px] focus:border-marine focus:outline-none" />
      <p className="mt-1 text-[12px] text-attenue">La réception est tracée à votre nom, avec sa date. Seuls le directeur et le chef de projet peuvent la rouvrir.</p>
      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-2.5 text-[13px] text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}

/** Tableau de bord de la logistique : les premiers coffrages à réceptionner. Rien pour une fonction qui n'en réceptionne pas. */
export function ReceptionsAFaire() {
  const { vue } = useReceptions();
  if (!vue?.voit) return null;
  return (
    <div className="mb-5">
      <div className="mb-2 flex items-center justify-between gap-3">
        <div className="font-display font-bold">Coffrages à réceptionner <span className="text-attenue">{vue.dalles.length}</span></div>
        {vue.dalles.length > 5 && <Link href="/logistique?onglet=receptions" className="text-[13px] font-semibold text-marine hover:underline">Voir tout</Link>}
      </div>
      {vue.dalles.length === 0 ? <div className="rounded-xl border border-bordure bg-white px-5 py-6 text-center text-[13px] text-secondaire">Aucun coffrage à réceptionner.</div>
        : <ListeCoffrages dalles={vue.dalles.slice(0, 5)} action={vue.peutReceptionner ? (d) => <Button asChild size="sm" variant="outline" className="max-md:h-11 max-md:w-full"><Link href={`/logistique?reception=${d.dalleId}`}>Réceptionner le coffrage</Link></Button> : undefined} />}
    </div>
  );
}
