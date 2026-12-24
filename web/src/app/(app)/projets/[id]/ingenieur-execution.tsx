"use client";

import { useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { NouvellePersonne, peutAjouterPersonnel } from "../nouvelle-personne";
import { Partie } from "@/components/ui/partie";

type Membre = { id: string; userId: string; nom: string; debut: string; fin: string | null };
type Personne = { id: string; nom: string };
type Equipe = { ingenieurs: Membre[]; candidats: { ingenieurs: Personne[] }; droits: { ingenieurs: boolean } };

/** Équipe du projet, réduite à son ingénieur d'exécution (un seul à la fois ; en affecter un autre clôt l'affectation du précédent). */
function useIngenieurExecution(projetId: string) {
  const [equipe, setEquipe] = useState<Equipe | null>(null);
  const [erreur, setErreur] = useState("");
  const base = `/projets/${projetId}/equipe`;
  useEffect(() => { api<Equipe>(base).then(setEquipe).catch(() => undefined); }, [base]);
  async function agir(chemin: string, corps: object) {
    setErreur("");
    try { setEquipe(await api<Equipe>(`${base}${chemin}`, { method: "POST", body: JSON.stringify(corps) }, { garderSaisie: true })); return true; }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Affectation impossible."); return false; }
  }
  return {
    equipe, erreur, actuel: equipe?.ingenieurs.find((m) => !m.fin) ?? null,
    affecter: (userId: string) => agir("", { fonction: "ingenieur", userId }), retirer: (m: Membre) => agir(`/${m.id}/retirer`, {}),
  };
}

/** En-tête de l'onglet Exécution : l'ingénieur d'exécution du projet s'affecte ici. */
export function IngenieurExecution({ projetId, lectureSeule }: { projetId: string; lectureSeule: boolean }) {
  const { user } = useAuth();
  const { equipe, erreur, actuel, affecter, retirer } = useIngenieurExecution(projetId);
  const [nouveau, setNouveau] = useState(false);
  if (!equipe) return null;
  const peut = equipe.droits.ingenieurs && !lectureSeule;
  return (
    <Partie code="execution/ingenieur" titre="Ingénieur d'exécution" corps="px-4 pb-4 md:px-6"
      badges={actuel ? <Badge ton="violet">{actuel.nom}</Badge> : <Badge ton="orange">Non affecté</Badge>}>
      {nouveau && <NouvellePersonne fonction="ingenieur" onClose={() => setNouveau(false)} onCree={async (p) => { setNouveau(false); await affecter(p.id); }} />}
      <div className="flex flex-wrap items-center gap-x-4 gap-y-3">
        <div className="min-w-[200px] flex-1">
          <p className="text-[13px] text-secondaire">{actuel ? `Affecté depuis le ${formatDate(actuel.debut)}. ` : ""}Il déclare les plans bons pour envoi au bureau de contrôle.</p>
        </div>
        {peut && (
          <div className="flex flex-wrap items-center gap-2 max-md:w-full">
            <Select className="w-64 max-md:h-11 max-md:w-full max-md:text-[16px]" aria-label="Affecter l'ingénieur d'exécution" value=""
              onChange={(e) => { if (e.target.value === "__nouveau") setNouveau(true); else if (e.target.value) void affecter(e.target.value); }}>
              <option value="">{actuel ? "Remplacer par..." : "Affecter un ingénieur..."}</option>
              {equipe.candidats.ingenieurs.filter((c) => c.id !== actuel?.userId).map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
              {peutAjouterPersonnel(user) && <option value="__nouveau">+ Nouvel ingénieur...</option>}
            </Select>
            {actuel && <Button variant="ghost" size="sm" onClick={() => retirer(actuel)}>Retirer</Button>}
          </div>
        )}
      </div>
      {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
    </Partie>
  );
}

/**
 * Proposition, refusable, d'affecter un ingénieur d'exécution une fois le contrat établi (décidé le 2026-12-22).
 * Se ferme d'elle-même si le projet en a déjà un, ou si la personne ne peut pas l'affecter.
 */
export function PropositionIngenieur({ projetId, onClose }: { projetId: string; onClose: () => void }) {
  const { equipe, erreur, actuel, affecter } = useIngenieurExecution(projetId);
  const [choix, setChoix] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const inutile = !!equipe && (!equipe.droits.ingenieurs || !!actuel);
  useEffect(() => { if (inutile) onClose(); }, [inutile, onClose]);
  if (!equipe || inutile) return null;
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title="Affecter un ingénieur d'exécution ?"
      description="Le contrat est établi et le projet est en réalisation. Vous pouvez affecter son ingénieur d'exécution maintenant, ou plus tard depuis l'onglet Exécution."
      footer={
        <>
          <Button variant="outline" onClick={onClose}>Plus tard</Button>
          <Button disabled={!choix || envoi} onClick={async () => { setEnvoi(true); if (await affecter(choix)) onClose(); setEnvoi(false); }}>Affecter</Button>
        </>
      }>
      <Select autoFocus aria-label="Ingénieur d'exécution" value={choix} onChange={(e) => setChoix(e.target.value)}>
        <option value="">Choisir un ingénieur...</option>
        {equipe.candidats.ingenieurs.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
      </Select>
      {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}
