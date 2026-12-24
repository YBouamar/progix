"use client";

import { useRef, useState } from "react";
import { Bell, BellOff, LogOut, Search, UserPlus, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { Sheet } from "@/components/ui/sheet";
import { Rond } from "./liste";
import { correspond, NOM_MAX, type Detail, type Participant, type Personne } from "./types";

const message = (e: unknown) => (e instanceof ApiError ? Object.values(e.errors ?? {})[0]?.[0] ?? e.message : "Action impossible.");

/** Choix de plusieurs personnes, avec recherche. */
function ChoixPersonnes({ personnes, choisies, onChange }: { personnes: Personne[]; choisies: string[]; onChange: (ids: string[]) => void }) {
  const [q, setQ] = useState("");
  const vues = personnes.filter((p) => correspond(q, p.nom, p.fonction));
  return (
    <div>
      <div className="relative">
        <Search size={16} aria-hidden className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
        <Input type="search" aria-label="Rechercher une personne à ajouter" placeholder="Rechercher une personne" value={q} onChange={(e) => setQ(e.target.value)} className="h-11 pl-9 max-md:text-[16px] md:h-10" />
      </div>
      <ul className="mt-2 max-h-[38vh] divide-y divide-bordure overflow-y-auto rounded-lg border border-bordure">
        {vues.map((p) => {
          const choisie = choisies.includes(p.id);
          return (
            <li key={p.id}>
              <label className={cn("flex min-h-12 cursor-pointer items-center gap-3 px-3 py-1.5 hover:bg-fond", choisie && "bg-marine/[0.07]")}>
                <input type="checkbox" checked={choisie} onChange={() => onChange(choisie ? choisies.filter((x) => x !== p.id) : [...choisies, p.id])} className="h-4 w-4 shrink-0 accent-marine" />
                <span className="min-w-0 flex-1">
                  <span className="line-clamp-2 font-semibold leading-snug [overflow-wrap:anywhere]">{p.nom}</span>
                  <span className="block truncate text-[12px] text-secondaire">{p.fonction}</span>
                </span>
              </label>
            </li>
          );
        })}
        {vues.length === 0 && <li className="px-3 py-6 text-center text-[13px] text-secondaire">Aucune personne à ce nom.</li>}
      </ul>
    </div>
  );
}

export function NouveauGroupe({ personnes, onClose, onCree }: { personnes: Personne[]; onClose: () => void; onCree: (id: string) => void }) {
  const [nom, setNom] = useState("");
  const [ids, setIds] = useState<string[]>([]);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const cle = useRef(crypto.randomUUID());

  async function creer() {
    if (envoi) return;
    setEnvoi(true); setErreur("");
    try { onCree((await api<Detail>("/conversations", { method: "POST", body: JSON.stringify({ nom, participantIds: ids, cle: cle.current }) }, { garderSaisie: true })).id); }
    catch (e) { setErreur(message(e)); setEnvoi(false); }
  }
  return (
    <Modal open onOpenChange={(o) => { if (!o) onClose(); }} title="Nouveau groupe" description="Seules les personnes du groupe lisent ses messages."
      footer={<><Button variant="outline" onClick={onClose}>Annuler</Button><Button disabled={envoi || !nom.trim() || ids.length < 2} onClick={creer}>Créer le groupe</Button></>}>
      <div className="space-y-4" data-sans-saisie>
        {erreur && <p role="alert" className="rounded-lg bg-rouge-fond px-3 py-2 text-[13px] text-rouge-texte">{erreur}</p>}
        <Field label="Nom du groupe" required><Input value={nom} maxLength={NOM_MAX} onChange={(e) => setNom(e.target.value)} className="h-11 max-md:text-[16px] md:h-10" /></Field>
        <div>
          <div className="mb-1.5 text-[13px] font-semibold text-secondaire">Personnes : {ids.length === 0 ? "choisissez-en au moins deux" : ids.length === 1 ? "1 choisie, encore une au moins" : `${ids.length} choisies`}</div>
          <ChoixPersonnes personnes={personnes} choisies={ids} onChange={setIds} />
        </div>
      </div>
    </Modal>
  );
}

/** Fiche d'un groupe : ses personnes, son nom, la sourdine, le départ. Les gestes de gestion n'apparaissent que pour qui gère le groupe. */
export function FicheGroupe({ detail, moi, personnes, onClose, onChange, onParti }: {
  detail: Detail; moi: string; personnes: Personne[]; onClose: () => void; onChange: (d: Detail) => void; onParti: () => void;
}) {
  const [nom, setNom] = useState<string | null>(null);
  const [ajout, setAjout] = useState<string[] | null>(null);
  const [confirmer, setConfirmer] = useState<{ retirer: Participant } | "quitter" | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const base = `/conversations/${detail.id}`;
  const absents = personnes.filter((p) => detail.participants.every((x) => x.id !== p.id));

  async function agir(chemin: string, method: string, corps?: unknown) {
    if (envoi) return;
    setEnvoi(true); setErreur("");
    try {
      const d = await api<Detail | undefined>(`${base}${chemin}`, { method, body: corps === undefined ? undefined : JSON.stringify(corps) }, { garderSaisie: true });
      setNom(null); setAjout(null); setConfirmer(null);
      if (d) onChange(d); else onParti();
    } catch (e) { setErreur(message(e)); setConfirmer(null); }
    finally { setEnvoi(false); }
  }

  return (
    <Sheet open onOpenChange={(o) => { if (!o) onClose(); }} title={detail.nom ?? ""} description={`Groupe de ${detail.participants.length} personne${detail.participants.length > 1 ? "s" : ""}`}>
      <div className="space-y-6" data-sans-saisie>
        {erreur && <p role="alert" className="rounded-lg bg-rouge-fond px-3 py-2 text-[13px] text-rouge-texte">{erreur}</p>}
        <div className="flex flex-wrap gap-2">
          <Button variant="outline" disabled={envoi} onClick={() => agir("/sourdine", "PUT", { active: !detail.sourdine })}>
            {detail.sourdine ? <Bell size={16} aria-hidden /> : <BellOff size={16} aria-hidden />}{detail.sourdine ? "Réactiver les avis" : "Mettre en sourdine"}
          </Button>
          {detail.gestes.gerer && nom === null && <Button variant="outline" onClick={() => setNom(detail.nom ?? "")}>Renommer</Button>}
          <Button variant="outline" className="text-rouge-texte" onClick={() => setConfirmer("quitter")}><LogOut size={16} aria-hidden />Quitter le groupe</Button>
        </div>
        {nom !== null && (
          <form onSubmit={(e) => { e.preventDefault(); void agir("/nom", "PUT", { nom }); }} className="flex flex-wrap items-end gap-2">
            <Field label="Nom du groupe" className="min-w-[200px] flex-1"><Input autoFocus value={nom} maxLength={NOM_MAX} onChange={(e) => setNom(e.target.value)} className="max-md:text-[16px]" /></Field>
            <Button type="button" variant="outline" onClick={() => setNom(null)}>Annuler</Button>
            <Button type="submit" disabled={envoi || !nom.trim()}>Enregistrer</Button>
          </form>
        )}
        <section>
          <div className="mb-2 flex items-center justify-between gap-3">
            <h3 className="text-[15px] font-bold">Participants</h3>
            {detail.gestes.gerer && ajout === null && <Button size="sm" variant="outline" disabled={absents.length === 0} onClick={() => setAjout([])}><UserPlus size={15} aria-hidden />Ajouter</Button>}
          </div>
          {ajout !== null && (
            <div className="mb-4 rounded-xl border border-bordure bg-fond p-3">
              <p className="mb-2 text-[13px] text-secondaire">Une personne ajoutée lit les messages à partir de son arrivée, pas ceux d&apos;avant.</p>
              <ChoixPersonnes personnes={absents} choisies={ajout} onChange={setAjout} />
              <div className="mt-3 flex justify-end gap-2">
                <Button variant="outline" onClick={() => setAjout(null)}>Annuler</Button>
                <Button disabled={envoi || ajout.length === 0} onClick={() => agir("/participants", "POST", { ids: ajout })}>Ajouter au groupe</Button>
              </div>
            </div>
          )}
          <ul className="divide-y divide-bordure">
            {detail.participants.map((p) => (
              <li key={p.id} className="flex min-h-14 items-center gap-3 py-2">
                <Rond nom={p.nom} inactif={!p.actif} />
                <div className="min-w-0 flex-1">
                  <div className="font-semibold break-words">{p.nom}{p.id === moi && <span className="font-normal text-secondaire"> (vous)</span>}</div>
                  <div className="text-[13px] text-secondaire">{p.actif ? p.fonction : "Compte désactivé"}{p.gerant && " · gère le groupe"}</div>
                </div>
                {detail.gestes.gerer && p.id !== moi && <Button variant="ghost" size="icon" className="h-11 w-11" aria-label={`Retirer ${p.nom}`} onClick={() => setConfirmer({ retirer: p })}><X size={17} /></Button>}
              </li>
            ))}
          </ul>
        </section>
      </div>
      {confirmer && (
        <Modal open onOpenChange={(o) => { if (!o) setConfirmer(null); }} title={confirmer === "quitter" ? "Quitter le groupe\u00a0?" : `Retirer ${confirmer.retirer.nom}\u00a0?`}
          description={confirmer === "quitter" ? "Vous ne lirez plus aucun de ses messages, même anciens." : "Cette personne ne lira plus aucun message du groupe, même ancien."}
          footer={<><Button variant="outline" onClick={() => setConfirmer(null)}>Annuler</Button>
            <Button variant="danger" disabled={envoi} onClick={() => (confirmer === "quitter" ? agir("/quitter", "POST", {}) : agir(`/participants/${confirmer.retirer.id}`, "DELETE"))}>{confirmer === "quitter" ? "Quitter" : "Retirer"}</Button></>} />
      )}
    </Sheet>
  );
}
