"use client";

import { useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { formatDate, initiales } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Select } from "@/components/ui/input";
import { useAuth } from "@/lib/auth";
import { NouvellePersonne, peutAjouterPersonnel, type FonctionPersonnel } from "../nouvelle-personne";
import { Partie } from "@/components/ui/partie";

type Membre = { id: string; userId: string; nom: string; debut: string; fin: string | null };
type Personne = { id: string; nom: string };
type Equipe = {
  ingenieurs: Membre[]; chefsChantier: Membre[];
  candidats: { ingenieurs: Personne[]; chefsChantier: Personne[] };
  droits: { ingenieurs: boolean; chefsChantier: boolean };
};

export function EquipeProjet({ projetId, lectureSeule }: { projetId: string; lectureSeule: boolean }) {
  const [equipe, setEquipe] = useState<Equipe | null>(null);
  const [erreur, setErreur] = useState("");
  const [info, setInfo] = useState("");
  const [nouvelle, setNouvelle] = useState<FonctionPersonnel | null>(null);
  const { user } = useAuth();
  const base = `/projets/${projetId}/equipe`;

  useEffect(() => { api<Equipe>(base).then(setEquipe).catch(() => undefined); }, [base]);

  async function agir(chemin: string, corps?: object) {
    setErreur("");
    try {
      setEquipe(await api<Equipe>(chemin, { method: "POST", body: JSON.stringify(corps ?? {}) }));
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Action impossible.");
    }
  }

  if (!equipe) return null;

  const Bloc = ({ titre, fonction, membres, candidats, droit }: {
    titre: string; fonction: string; membres: Membre[]; candidats: Personne[]; droit: boolean;
  }) => {
    const actifs = new Set(membres.filter((m) => !m.fin).map((m) => m.userId));
    const libres = candidats.filter((c) => !actifs.has(c.id));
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
                </div>
              </div>
              {peut && !m.fin && <Button variant="ghost" size="sm" onClick={() => agir(`${base}/${m.id}/retirer`)}>Retirer</Button>}
            </li>
          ))}
        </ul>
        {peut && libres.length > 0 && (
          <Select className="mt-3 h-9 w-56 text-[13px]" value="" aria-label={`Affecter : ${titre}`}
            onChange={(e) => e.target.value && agir(base, { fonction, userId: e.target.value })}>
            <option value="">Affecter...</option>
            {libres.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
          </Select>
        )}
      </div>
    );
  };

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
        setEquipe(await api<Equipe>(base));
        setInfo(fonction === "ingenieur"
          ? `${p.nom} est ajouté aux ingénieurs : il peut être choisi sur un devis ou affecté dans l'onglet Exécution. Identifiant : ${p.login}.`
          : `${p.nom} est ajouté aux dessinateurs : il se choisit dans le tableau des dalles. Identifiant : ${p.login}.`);
      }} />}
      <div className="grid gap-6 sm:grid-cols-2">
        <div>
          {/* Lecture seule : il s'affecte dans l'onglet Exécution (décidé le 2026-12-22). */}
          <Bloc titre="Ingénieur d'exécution" fonction="ingenieur" membres={equipe.ingenieurs} candidats={equipe.candidats.ingenieurs} droit={false} />
          <p className="mt-2 text-[12px] text-attenue">
            {equipe.droits.ingenieurs && !lectureSeule ? "Il s'affecte" : "Il est affecté"} dans l&apos;<a href="#execution" className="font-semibold text-marine hover:underline">onglet Exécution</a>, un seul à la fois ; les précédents restent dans l&apos;historique. L&apos;ingénieur du devis se choisit dans l&apos;onglet Devis et contrats.
          </p>
        </div>
        <Bloc titre="Chefs de chantier" fonction="chef_chantier" membres={equipe.chefsChantier} candidats={equipe.candidats.chefsChantier} droit={equipe.droits.chefsChantier} />
      </div>
    </Partie>
  );
}
