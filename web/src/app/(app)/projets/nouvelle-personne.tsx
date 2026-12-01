"use client";

import { useState } from "react";
import { api, ApiError } from "@/lib/api";
import type { User } from "@/lib/auth";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";

export type FonctionPersonnel = "ingenieur" | "dessinateur";
export type PersonneCreee = { id: string; nom: string; login: string };

const LIBELLES: Record<FonctionPersonnel, { titre: string; nom: string }> = {
  ingenieur: { titre: "Nouvel ingénieur", nom: "l'ingénieur" },
  dessinateur: { titre: "Nouveau dessinateur", nom: "le dessinateur" },
};

/** Ajout rapide d'un ingénieur ou d'un dessinateur depuis la fiche du projet : administrateur et direction (contrôlé par le serveur). */
export const peutAjouterPersonnel = (u: User | null) => !!u && ["administrateur", "directeur", "chef_projet"].includes(u.role);

/**
 * Création d'un compte ingénieur ou dessinateur. Le compte n'a pas encore de mot de passe : il se connectera
 * après qu'un responsable des accès lui en aura donné un, depuis la gestion des utilisateurs.
 */
export function NouvellePersonne({ fonction, onClose, onCree }: { fonction: FonctionPersonnel; onClose: () => void; onCree: (p: PersonneCreee) => void }) {
  const [prenom, setPrenom] = useState("");
  const [nom, setNom] = useState("");
  const [email, setEmail] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [erreur, setErreur] = useState("");
  const l = LIBELLES[fonction];

  async function creer() {
    setEnvoi(true); setErreur("");
    try {
      onCree(await api<PersonneCreee>("/personnel", { method: "POST", body: JSON.stringify({ fonction, prenom, nom, email }) }));
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Création impossible.");
      setEnvoi(false);
    }
  }

  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title={l.titre}
      description={`Le compte est créé sans mot de passe : ${l.nom} pourra se connecter une fois qu'un responsable des accès lui en aura donné un.`}
      footer={
        <>
          <Button variant="outline" onClick={onClose}>Annuler</Button>
          <Button disabled={envoi || !prenom.trim() || !nom.trim() || !email.includes("@")} onClick={creer}>Ajouter</Button>
        </>
      }>
      <div className="grid gap-3 sm:grid-cols-2">
        <Field label="Prénom"><Input autoFocus value={prenom} onChange={(e) => setPrenom(e.target.value)} /></Field>
        <Field label="Nom"><Input value={nom} onChange={(e) => setNom(e.target.value)} /></Field>
      </div>
      <div className="mt-3"><Field label="Adresse email"><Input type="email" value={email} onChange={(e) => setEmail(e.target.value)} /></Field></div>
      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}
