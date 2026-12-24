"use client";

import { useCallback, useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { AIDE_CHARGE, libelleCharge, trierParCharge, useCharge } from "@/lib/charge";
import { formatDate } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { ChampLancement, Lancement, aujourdhui } from "@/components/lancement";
import { NouvellePersonne, peutAjouterPersonnel } from "../nouvelle-personne";
import { Partie } from "@/components/ui/partie";

type Membre = { id: string; userId: string; nom: string; debut: string; fin: string | null; lancement: string };
type Personne = { id: string; nom: string };
type Equipe = { ingenieursDevis: Membre[]; ingenieurs: Membre[]; candidats: { ingenieurs: Personne[] }; droits: { ingenieurs: boolean } };
/** Rôle d'ingénieur du projet : celui du devis, ou celui de l'exécution (pré-exécution comprise). Un seul ingénieur à la fois par rôle. */
type Role = "ingenieur_devis" | "ingenieur";

const TITRES: Record<Role, string> = { ingenieur_devis: "Ingénieur du devis", ingenieur: "Ingénieur d'exécution" };

/** Équipe du projet réduite à l'un de ses ingénieurs ; en affecter un autre clôt l'affectation du précédent. */
function useIngenieur(projetId: string, role: Role, cle?: unknown) {
  const [equipe, setEquipe] = useState<Equipe | null>(null);
  const [erreur, setErreur] = useState("");
  const base = `/projets/${projetId}/equipe`;
  useEffect(() => { api<Equipe>(base).then(setEquipe).catch(() => undefined); }, [base, cle]);
  const agir = useCallback(async (chemin: string, corps: object, method = "POST") => {
    setErreur("");
    try { setEquipe(await api<Equipe>(`${base}${chemin}`, { method, body: JSON.stringify(corps) }, { garderSaisie: true })); return true; }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Affectation impossible."); return false; }
  }, [base]);
  return {
    equipe, erreur, actuel: (role === "ingenieur" ? equipe?.ingenieurs : equipe?.ingenieursDevis)?.find((m) => !m.fin) ?? null,
    affecter: (userId: string, lancement: string) => agir("", { fonction: role, userId, lancement }),
    retirer: (m: Membre) => agir(`/${m.id}/retirer`, {}),
    lancer: (m: Membre, date: string) => agir(`/${m.id}/lancement`, { date }, "PUT"),
  };
}

/**
 * Ingénieur du projet, affecté dans l'onglet de son rôle (décidé le 2026-12-22) : celui du devis dans Devis et contrats, celui d'exécution dans Exécution.
 * Date de lancement et charge des candidats comme ailleurs (décidées le 2026-12-14).
 */
export function IngenieurProjet({ projetId, role, lectureSeule, horsPlans, cle, onChange }: {
  projetId: string; role: Role; lectureSeule: boolean;
  /** Autre activité : ses plans ne passent pas par la validation avant le bureau de contrôle. */
  horsPlans?: boolean;
  /** Change de valeur pour relire l'affectation (l'ingénieur vient d'être choisi sur un devis). */
  cle?: unknown; onChange?: () => void;
}) {
  const { user } = useAuth();
  const { equipe, erreur, actuel, affecter, retirer, lancer } = useIngenieur(projetId, role, cle);
  const [nouveau, setNouveau] = useState(false);
  const [lancement, setLancement] = useState(aujourdhui());
  const peut = !!equipe?.droits.ingenieurs && !lectureSeule;
  const [charges, recharger] = useCharge(peut ? role : null);
  if (!equipe) return null;
  const choisir = async (id: string) => { if (await affecter(id, lancement)) { recharger(); onChange?.(); } };
  const candidats = trierParCharge(equipe.candidats.ingenieurs.filter((c) => c.id !== actuel?.userId), charges);
  return (
    <Partie code={role === "ingenieur" ? "execution/ingenieur" : "commercial/ingenieur"} titre={TITRES[role]} corps="px-4 pb-4 md:px-6"
      badges={actuel ? <Badge ton="violet">{actuel.nom}</Badge> : <Badge ton="orange">Non affecté</Badge>}>
      {nouveau && <NouvellePersonne fonction="ingenieur" onClose={() => setNouveau(false)} onCree={async (p) => { setNouveau(false); await choisir(p.id); }} />}
      <div className="flex flex-wrap items-end gap-x-4 gap-y-3">
        <div className="min-w-[220px] flex-1 self-center text-[13px] text-secondaire">
          {actuel && <div>Affecté depuis le {formatDate(actuel.debut)} · <Lancement date={actuel.lancement} modifiable={peut} onEnregistrer={async (d) => { await lancer(actuel, d); recharger(); }} /></div>}
          {role === "ingenieur" && !horsPlans && <div>Il déclare les plans bons pour envoi au bureau de contrôle.</div>}
          {!actuel && !peut && <div>Aucun ingénieur n&apos;est affecté.</div>}
        </div>
        {peut && (
          <div className="flex flex-wrap items-end gap-2 max-md:w-full">
            <ChampLancement valeur={lancement} onChange={setLancement} />
            <Select className="w-80 max-md:h-11 max-md:w-full max-md:text-[16px]" aria-label={`Affecter : ${TITRES[role]}`} value=""
              onChange={(e) => { if (e.target.value === "__nouveau") setNouveau(true); else if (e.target.value) void choisir(e.target.value); }}>
              <option value="">{actuel ? "Remplacer par..." : "Affecter un ingénieur..."}</option>
              {candidats.map((c) => <option key={c.id} value={c.id}>{libelleCharge(c.nom, charges?.get(c.id))}</option>)}
              {peutAjouterPersonnel(user) && <option value="__nouveau">+ Nouvel ingénieur...</option>}
            </Select>
            {actuel && <Button variant="ghost" size="sm" onClick={async () => { if (await retirer(actuel)) { recharger(); onChange?.(); } }}>Retirer</Button>}
          </div>
        )}
      </div>
      {peut && charges && <p className="mt-2 text-[12px] text-attenue md:text-right">{AIDE_CHARGE}</p>}
      {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
    </Partie>
  );
}

/**
 * Proposition, refusable, d'affecter un ingénieur d'exécution une fois le contrat établi (décidé le 2026-12-22).
 * Se ferme d'elle-même si le projet en a déjà un, ou si la personne ne peut pas l'affecter.
 */
export function PropositionIngenieur({ projetId, onClose }: { projetId: string; onClose: () => void }) {
  const { equipe, erreur, actuel, affecter } = useIngenieur(projetId, "ingenieur");
  const [choix, setChoix] = useState("");
  const [lancement, setLancement] = useState(aujourdhui());
  const [envoi, setEnvoi] = useState(false);
  const inutile = !!equipe && (!equipe.droits.ingenieurs || !!actuel);
  const [charges] = useCharge(equipe && !inutile ? "ingenieur" : null);
  useEffect(() => { if (inutile) onClose(); }, [inutile, onClose]);
  if (!equipe || inutile) return null;
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title="Affecter un ingénieur d'exécution ?"
      description="Le contrat est établi et le projet est en réalisation. Vous pouvez affecter son ingénieur d'exécution maintenant, ou plus tard depuis l'onglet Exécution."
      footer={
        <>
          <Button variant="outline" onClick={onClose}>Plus tard</Button>
          <Button disabled={!choix || envoi} onClick={async () => { setEnvoi(true); if (await affecter(choix, lancement)) onClose(); setEnvoi(false); }}>Affecter</Button>
        </>
      }>
      <Select autoFocus aria-label="Ingénieur d'exécution" value={choix} onChange={(e) => setChoix(e.target.value)}>
        <option value="">Choisir un ingénieur...</option>
        {trierParCharge(equipe.candidats.ingenieurs, charges).map((c) => <option key={c.id} value={c.id}>{libelleCharge(c.nom, charges?.get(c.id))}</option>)}
      </Select>
      <ChampLancement className="mt-3" valeur={lancement} onChange={setLancement} />
      {erreur && <div role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}
