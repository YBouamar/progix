"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { Check, Pause, Pencil, Play, RotateCcw, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutLire, useAuth } from "@/lib/auth";
import { useActualisation } from "@/lib/temps-reel";
import { formatDateHeure } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { TacheForm } from "./tache-form";
import { quand, TEXTE_ALERTE, TON_ETAT, type Etat, type ReferentielTaches, type Retiree, type TacheDetail } from "./types";

const ZONE = "w-full rounded-lg border border-bordure-forte bg-white px-3 py-2 text-sm focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15";

/** Panneau d'une tâche : état, gestes selon la place de la personne, informations et commentaires. */
export function TacheSheet({ id, referentiel, aujourdhui, onClose }: { id: string; referentiel: ReferentielTaches; aujourdhui: string; onClose: () => void }) {
  const { user } = useAuth();
  const [t, setT] = useState<TacheDetail | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [edition, setEdition] = useState(false);
  const [annulation, setAnnulation] = useState(false);
  const [motif, setMotif] = useState("");
  const [commentaire, setCommentaire] = useState("");

  const recevoir = useCallback((x: TacheDetail | Retiree) => { if (x.visible) setT(x); else onClose(); }, [onClose]);
  const charger = useCallback(async () => {
    try {
      setT(await api<TacheDetail>(`/taches/${id}`));
      setErreur("");
      // Ouverte à l'écran : ses avis quittent la cloche.
      await api(`/taches/${id}/lue`, { method: "POST" }, { garderSaisie: true }).catch(() => undefined);
    } catch (e) {
      const absente = e instanceof ApiError && e.status === 404;
      setErreur(absente ? "Cette tâche n'existe pas, ou elle ne vous est pas ouverte." : e instanceof ApiError ? e.message : "Chargement impossible.");
      if (absente) { setT(null); setEdition(false); setAnnulation(false); }
    }
  }, [id]);
  useEffect(() => { void charger(); }, [charger]);
  // Le commentaire en cours et le formulaire gardent leur propre saisie : le panneau peut se relire sans rien effacer.
  useActualisation([`Tache:${id}`], () => void charger(), { delai: 400, forcer: true });

  async function envoyer(chemin: string, corps: object = {}) {
    setEnvoi(true); setErreur("");
    try {
      recevoir(await api<TacheDetail | Retiree>(`/taches/${id}/${chemin}`, { method: "POST", body: JSON.stringify(corps) }));
      return true;
    } catch (e) { setErreur(e instanceof ApiError ? e.errors?.texte?.[0] ?? e.message : "Action impossible."); return false; }
    finally { setEnvoi(false); }
  }
  const passer = (etat: Etat) => envoyer("etat", { etat });
  const fermerAnnulation = () => { setAnnulation(false); setMotif(""); setErreur(""); };

  const g = t?.gestes;
  const nomDe = (p: { id: string; nom: string }) => `${p.nom}${p.id === user?.id ? " (moi)" : referentiel.personnes.some((x) => x.id === p.id) ? "" : " (inactif)"}`;
  const lienProjet = t?.projet?.ouvrable ? (peutLire(user, "projets") ? `/projets/${t.projet.id}` : `/chantier?q=${encodeURIComponent(t.projet.code)}`) : null;

  return (
    <>
      <Sheet open onOpenChange={(o) => !o && onClose()} title={t?.titre ?? "Tâche"} description={t ? `Créée par ${nomDe(t.createur)}, le ${formatDateHeure(t.creeLe)}` : undefined}
        footer={g && (g.annuler || g.rouvrir || g.attente || g.commencer || g.realiser) ? <>
          {g.annuler && <Button variant="outline" disabled={envoi} className="sm:mr-auto" onClick={() => { setErreur(""); setAnnulation(true); }}><X size={15} />Annuler la tâche</Button>}
          {g.rouvrir && <Button variant="outline" disabled={envoi} onClick={() => passer("en_attente")}><RotateCcw size={15} />Rouvrir</Button>}
          {g.attente && <Button variant="outline" disabled={envoi} onClick={() => passer("en_attente")}><Pause size={15} />En attente</Button>}
          {g.commencer && <Button variant="outline" disabled={envoi} onClick={() => passer("en_cours")}><Play size={15} />Commencer</Button>}
          {g.realiser && <Button disabled={envoi} onClick={() => passer("realisee")}><Check size={15} />Réalisée</Button>}
        </> : undefined}>
        {erreur && !annulation && <div role="alert" className="mb-4 rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}
        {!t && !erreur && <AttenteLignes lignes={5} />}
        {t && (
          <div className="space-y-6">
            <div className="flex flex-wrap items-center gap-2">
              <Badge ton={TON_ETAT[t.etat]}>{t.etatLabel}</Badge>
              {t.alerte !== "aucune" && <Badge ton={t.alerte === "retard" ? "rouge" : "orange"}>{TEXTE_ALERTE[t.alerte]}</Badge>}
              {t.priorite !== "normale" && <Badge>Priorité {t.prioriteLabel.toLowerCase()}</Badge>}
              <span className="text-[13px] text-secondaire">{quand(t, aujourdhui)}</span>
            </div>

            {t.termineeLe && (
              <div className="rounded-lg border border-bordure-forte bg-fond px-4 py-3 text-[13px]">
                {t.etat === "annulee" ? "Annulée" : "Réalisée"} par {t.termineePar} le {formatDateHeure(t.termineeLe)}.{t.annulationMotif && ` Motif : ${t.annulationMotif}`}
              </div>
            )}

            <section>
              <div className="mb-3 flex items-center justify-between gap-3">
                <h3 className="text-[15px] font-bold">Informations</h3>
                {t.gestes.modifier && <Button variant="outline" size="sm" onClick={() => setEdition(true)}><Pencil size={14} />Modifier</Button>}
              </div>
              <dl className="grid gap-x-6 gap-y-3 sm:grid-cols-2">
                <Info titre="Responsable">{nomDe(t.responsable)}</Info>
                <Info titre="Acteurs secondaires">{t.acteurs.map(nomDe).join(", ") || <span className="text-attenue">Aucun</span>}</Info>
                <Info titre="Projet" large>
                  {!t.projet ? <span className="text-attenue">Aucun</span> : <>
                    {lienProjet ? <Link href={lienProjet} className="font-semibold text-marine hover:underline"><span className="font-display">{t.projet.code}</span> {t.projet.libelle}</Link>
                      : <><span className="font-display">{t.projet.code}</span> {t.projet.libelle}</>}
                    {t.projet.supprime && <span className="text-secondaire"> (projet supprimé)</span>}
                  </>}
                </Info>
                <Info titre="Description" large>{t.description || <span className="text-attenue">Non renseignée</span>}</Info>
              </dl>
            </section>

            <section>
              <h3 className="mb-3 text-[15px] font-bold">Commentaires {t.commentaires.length > 0 && <span className="font-display text-attenue">{t.commentaires.length}</span>}</h3>
              {t.commentaires.length > 0 && (
                <ul className="mb-4 space-y-2">
                  {t.commentaires.map((c) => (
                    <li key={c.id} className="rounded-lg bg-fond px-4 py-2.5">
                      <div className="text-[12px] text-secondaire"><span className="font-semibold text-texte">{c.auteurId === user?.id ? "Moi" : c.auteur}</span>, le {formatDateHeure(c.le)}</div>
                      <p className="mt-0.5 whitespace-pre-line break-words">{c.texte}</p>
                    </li>
                  ))}
                </ul>
              )}
              <textarea rows={2} maxLength={2000} aria-label="Nouveau commentaire" placeholder="Écrire un commentaire" value={commentaire} onChange={(e) => setCommentaire(e.target.value)} className={ZONE} />
              <div className="mt-2 flex justify-end">
                <Button variant="outline" size="sm" disabled={envoi || !commentaire.trim()} onClick={async () => { if (await envoyer("commentaires", { texte: commentaire })) setCommentaire(""); }}>Commenter</Button>
              </div>
            </section>
          </div>
        )}
      </Sheet>

      {edition && t && <TacheForm tache={t} referentiel={referentiel} aujourdhui={aujourdhui} onClose={() => { setEdition(false); void charger(); }} onSaved={(x) => { setEdition(false); recevoir(x); }} />}
      <Modal open={annulation} onOpenChange={(o) => { if (!o) fermerAnnulation(); }} title="Annuler la tâche" description="Elle quitte les listes et les alertes. Elle peut être rouverte."
        footer={<>
          <Button variant="outline" onClick={fermerAnnulation}>Fermer</Button>
          <Button variant="danger" disabled={envoi} onClick={async () => { if (await envoyer("etat", { etat: "annulee", motif })) fermerAnnulation(); }}>Annuler la tâche</Button>
        </>}>
        <label className="block">
          <span className="mb-1.5 block text-[13px] font-semibold text-secondaire">Motif (facultatif)</span>
          <textarea rows={3} autoFocus maxLength={500} value={motif} onChange={(e) => setMotif(e.target.value)} className={ZONE} />
        </label>
        {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
      </Modal>
    </>
  );
}

function Info({ titre, large, children }: { titre: string; large?: boolean; children: React.ReactNode }) {
  return (
    <div className={large ? "sm:col-span-2" : undefined}>
      <dt className="text-[12px] font-semibold text-secondaire">{titre}</dt>
      <dd className="mt-0.5 whitespace-pre-line break-words">{children}</dd>
    </div>
  );
}
