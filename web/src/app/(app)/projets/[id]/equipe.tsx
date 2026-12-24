"use client";

import { useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { formatDate, initiales } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { useAuth } from "@/lib/auth";
import { AIDE_CHARGE, libelleCharge, trierParCharge, useCharge, type Charges } from "@/lib/charge";
import { NouvellePersonne, peutAjouterPersonnel, type FonctionPersonnel } from "../nouvelle-personne";
import { ChampLancement, Lancement, aujourdhui } from "@/components/lancement";
import { Partie } from "@/components/ui/partie";

/** `lancement` : date de lancement du travail (planification, décidée le 2026-12-14), point de départ du délai moyen. */
type Membre = { id: string; userId: string; nom: string; debut: string; fin: string | null; lancement: string };
type Personne = { id: string; nom: string };
type Equipe = {
  /** Deux rôles d'ingénieur (décidé le 2026-12-14) : le devis, puis l'exécution, pré-exécution comprise (`ingenieurs`). */
  ingenieursDevis: Membre[]; ingenieurs: Membre[]; chefsChantier: Membre[]; techniciens: Membre[];
  candidats: { ingenieurs: Personne[]; chefsChantier: Personne[]; techniciens: Personne[] };
  droits: { ingenieurs: boolean; chefsChantier: boolean };
};

/**
 * Équipe du projet. Les deux rôles d'ingénieur s'y lisent, avec leur historique ; ils s'affectent dans leur onglet (décidé le 2026-12-22) :
 * l'ingénieur du devis dans Devis et contrats, l'ingénieur d'exécution dans Exécution.
 */
export function EquipeProjet({ projetId, lectureSeule, prestation = false }: { projetId: string; lectureSeule: boolean; prestation?: boolean }) {
  const [equipe, setEquipe] = useState<Equipe | null>(null);
  const [erreur, setErreur] = useState("");
  const [info, setInfo] = useState("");
  const [nouvelle, setNouvelle] = useState<FonctionPersonnel | null>(null);
  // Date de lancement proposée à l'affectation, par fonction : aujourd'hui par défaut.
  const [lancements, setLancements] = useState<Record<string, string>>({});
  const { user } = useAuth();
  const base = `/projets/${projetId}/equipe`;
  // Charge de chaque personne proposée (décidé le 2026-12-14), lue seulement quand on peut affecter.
  const ing = !!equipe?.droits.ingenieurs && !lectureSeule;
  const chefs = !!equipe?.droits.chefsChantier && !lectureSeule;
  const [chargeChefs, rechargerChefs] = useCharge(chefs ? "chef_chantier" : null);
  const [chargeTech, rechargerTech] = useCharge(ing ? "technicien" : null);

  useEffect(() => { api<Equipe>(base).then(setEquipe).catch(() => undefined); }, [base]);

  async function agir(chemin: string, corps?: object, method = "POST") {
    setErreur("");
    try {
      setEquipe(await api<Equipe>(chemin, { method, body: JSON.stringify(corps ?? {}) }));
      rechargerChefs(); rechargerTech();
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Action impossible.");
    }
  }

  if (!equipe) return null;

  // Appelé comme une fonction (pas comme un composant) : la saisie de la date de lancement n'est pas remise à zéro à chaque rendu.
  const bloc = ({ titre, fonction, membres, candidats, droit, charges }: {
    titre: string; fonction: string; membres: Membre[]; candidats: Personne[]; droit: boolean; charges: Charges | null;
  }) => {
    const actifs = new Set(membres.filter((m) => !m.fin).map((m) => m.userId));
    const libres = trierParCharge(candidats.filter((c) => !actifs.has(c.id)), charges);
    const peut = droit && !lectureSeule;
    return (
      <div>
        <div className="mb-2 text-[12px] font-semibold text-attenue">{titre}</div>
        {membres.length === 0 && <div className="text-secondaire">Non assigné</div>}
        <ul className="space-y-2">
          {membres.map((m) => (
            <li key={m.id} className="flex items-center gap-3">
              <div className={`flex h-8 w-8 shrink-0 items-center justify-center rounded-full font-display text-[11px] font-bold ${m.fin ? "bg-neutre-fond text-attenue" : "bg-marine/10 text-marine"}`}>
                {initiales(m.nom)}
              </div>
              <div className="min-w-0 flex-1">
                <div className={m.fin ? "text-secondaire" : "font-semibold"}>{m.nom}</div>
                <div className="text-[12px] text-secondaire">
                  {m.fin ? `Du ${formatDate(m.debut)} au ${formatDate(m.fin)} · historique` : `Depuis le ${formatDate(m.debut)}`}
                  {" · "}
                  <Lancement date={m.lancement} modifiable={peut} onEnregistrer={(date) => agir(`${base}/${m.id}/lancement`, { date }, "PUT")} />
                </div>
              </div>
              {peut && !m.fin && <Button variant="ghost" size="sm" onClick={() => agir(`${base}/${m.id}/retirer`)}>Retirer</Button>}
            </li>
          ))}
        </ul>
        {peut && libres.length > 0 && (
          <>
            <ChampLancement className="mt-3" valeur={lancements[fonction] ?? aujourdhui()} onChange={(v) => setLancements((l) => ({ ...l, [fonction]: v }))} />
            <Select className="mt-2 h-9 w-full max-w-sm text-[13px]" value="" aria-label={`Affecter : ${titre}`}
              onChange={(e) => e.target.value && agir(base, { fonction, userId: e.target.value, lancement: lancements[fonction] ?? aujourdhui() })}>
              <option value="">Affecter...</option>
              {libres.map((c) => <option key={c.id} value={c.id}>{libelleCharge(c.nom, charges?.get(c.id))}</option>)}
            </Select>
            {charges && <p className="mt-1 text-[12px] text-attenue">{AIDE_CHARGE}</p>}
          </>
        )}
      </div>
    );
  };

  const ingenieurs = (
    <>
      <div>
        {bloc({ titre: "Ingénieur du devis", fonction: "ingenieur_devis", membres: equipe.ingenieursDevis, candidats: equipe.candidats.ingenieurs, droit: false, charges: null })}
        <p className="mt-2 text-[12px] text-attenue">Il se choisit dans l&apos;onglet <a href="#commercial" className="font-semibold text-marine hover:underline">Devis et contrats</a>, et se reporte sur les devis en brouillon.</p>
      </div>
      <div>
        {bloc({ titre: "Ingénieur d'exécution", fonction: "ingenieur", membres: equipe.ingenieurs, candidats: equipe.candidats.ingenieurs, droit: false, charges: null })}
        <p className="mt-2 text-[12px] text-attenue">Il tient la pré-exécution et l&apos;exécution, et s&apos;affecte dans l&apos;onglet <a href="#execution" className="font-semibold text-marine hover:underline">Exécution</a>. Un seul ingénieur par rôle : le précédent reste dans l&apos;historique.</p>
      </div>
    </>
  );

  return (
    <Partie code="intervenants/equipe" titre="Équipe" nb={[...equipe.ingenieurs, ...equipe.chefsChantier].filter((m) => !m.fin).length} corps="px-4 pb-4 md:px-6 md:pb-6"
      badges={!equipe.ingenieurs.some((m) => !m.fin) && <Badge ton="orange">Ingénieur d&apos;exécution non affecté</Badge>}
      /* Ajout rapide d'un ingénieur ou d'un dessinateur (technicien) : administrateur et direction. */
      actions={peutAjouterPersonnel(user) && !lectureSeule && (
          <>
            <Button size="sm" variant="outline" onClick={() => { setInfo(""); setNouvelle("ingenieur"); }}>Nouvel ingénieur</Button>
            <Button size="sm" variant="outline" onClick={() => { setInfo(""); setNouvelle("dessinateur"); }}>Nouveau dessinateur</Button>
          </>
        )}>
      {erreur && <div role="alert" className="mb-3 rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}
      {info && <div role="status" className="mb-3 rounded-lg bg-vert-fond px-4 py-2 text-vert-texte">{info}</div>}
      {nouvelle && <NouvellePersonne fonction={nouvelle} onClose={() => setNouvelle(null)} onCree={async (p) => {
        const fonction = nouvelle;
        setNouvelle(null);
        // Un ingénieur créé devient l'ingénieur d'exécution si l'on a ce droit ; sinon il est seulement proposé.
        if (fonction === "ingenieur" && equipe.droits.ingenieurs) await agir(base, { fonction: "ingenieur", userId: p.id });
        else setEquipe(await api<Equipe>(base));
        setInfo(fonction === "ingenieur"
          ? `${p.nom} est ajouté${equipe.droits.ingenieurs ? " et affecté comme ingénieur d'exécution" : " aux ingénieurs"}. Identifiant : ${p.login}.`
          : `${p.nom} est ajouté aux dessinateurs : il se choisit dans le tableau des dalles. Identifiant : ${p.login}.`);
      }} />}
      <div className="grid gap-6 sm:grid-cols-2">
        {ingenieurs}
        {bloc({ titre: "Chefs de chantier", fonction: "chef_chantier", membres: equipe.chefsChantier, candidats: equipe.candidats.chefsChantier, droit: equipe.droits.chefsChantier, charges: chargeChefs })}
        {/* Services (lot 5) : ingénieurs et techniciens affectés réalisent les étapes ; plusieurs techniciens à la fois. */}
        {(prestation || equipe.techniciens.some((m) => !m.fin)) && (
          <div>
            {bloc({ titre: "Techniciens", fonction: "technicien", membres: equipe.techniciens, candidats: equipe.candidats.techniciens, droit: equipe.droits.ingenieurs, charges: chargeTech })}
            <p className="mt-2 text-[12px] text-attenue">Projet de service : l&apos;ingénieur d&apos;exécution (ingénieur en charge) pilote l&apos;opération et réalise ses étapes ; les techniciens interviennent avec lui.</p>
          </div>
        )}
      </div>
    </Partie>
  );
}
