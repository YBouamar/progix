"use client";

import { useState } from "react";
import { Eye, EyeOff } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth, type User } from "@/lib/auth";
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

/** Compte de dessinateur avec son mot de passe : dessinateur en chef, chef de projet et directeur (contrôlé par le serveur). */
const donneMotDePasse = (u: User | null) => !!u && ["dessinateur_chef", "directeur", "chef_projet"].includes(u.role);
export const peutAjouterDessinateur = (u: User | null) => peutAjouterPersonnel(u) || donneMotDePasse(u);

/**
 * Création d'un compte ingénieur ou dessinateur. Sans mot de passe, le compte se connectera après qu'un responsable des accès
 * lui en aura donné un. Un dessinateur peut le recevoir ici (obligatoire pour le dessinateur en chef) : l'identifiant est alors montré.
 */
export function NouvellePersonne({ fonction, onClose, onCree }: { fonction: FonctionPersonnel; onClose: () => void; onCree: (p: PersonneCreee) => void }) {
  const { user } = useAuth();
  const [prenom, setPrenom] = useState("");
  const [nom, setNom] = useState("");
  const [email, setEmail] = useState("");
  const [motDePasse, setMotDePasse] = useState("");
  const [visible, setVisible] = useState(false);
  const [cree, setCree] = useState<PersonneCreee | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const [erreur, setErreur] = useState("");
  const l = LIBELLES[fonction];
  const avecMotDePasse = fonction === "dessinateur" && donneMotDePasse(user);
  const obligatoire = avecMotDePasse && user?.role === "dessinateur_chef";
  const incomplet = !prenom.trim() || !nom.trim() || !email.includes("@") || (obligatoire && !motDePasse) || (!!motDePasse && motDePasse.length < 8);

  async function creer() {
    setEnvoi(true); setErreur("");
    try {
      const p = await api<PersonneCreee>("/personnel", { method: "POST", body: JSON.stringify({ fonction, prenom, nom, email, motDePasse: (avecMotDePasse && motDePasse) || null }) });
      if (avecMotDePasse && motDePasse) { setMotDePasse(""); setCree(p); } else onCree(p);
    } catch (e) {
      setErreur(e instanceof ApiError ? (e.errors?.password?.join(" ") ?? e.message) : "Création impossible.");
      setEnvoi(false);
    }
  }

  // Compte créé : fermer la fenêtre, par n'importe quel moyen, le remet à l'écran appelant.
  if (cree) return (
    <Modal open onOpenChange={(o) => !o && onCree(cree)} title="Compte créé"
      description={`${cree.nom} peut se connecter avec cet identifiant et le mot de passe que vous avez saisi.`}
      footer={<Button onClick={() => onCree(cree)}>Terminer</Button>}>
      <div role="status" className="rounded-lg bg-vert-fond px-4 py-3 text-vert-texte">
        Identifiant de connexion : <span className="select-all break-all font-display font-bold">{cree.login}</span>
      </div>
    </Modal>
  );

  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title={l.titre}
      description={obligatoire ? "Communiquez le mot de passe à la personne : ensuite, seuls le directeur et le chef de projet pourront le remplacer."
        : avecMotDePasse ? "Sans mot de passe, le dessinateur pourra se connecter une fois qu'un responsable des accès lui en aura donné un."
        : `Le compte est créé sans mot de passe : ${l.nom} pourra se connecter une fois qu'un responsable des accès lui en aura donné un.`}
      footer={
        <>
          <Button variant="outline" onClick={onClose}>Annuler</Button>
          <Button disabled={envoi || incomplet} onClick={creer}>Ajouter</Button>
        </>
      }>
      <div className="grid gap-3 sm:grid-cols-2">
        <Field label="Prénom"><Input autoFocus value={prenom} onChange={(e) => setPrenom(e.target.value)} /></Field>
        <Field label="Nom"><Input value={nom} onChange={(e) => setNom(e.target.value)} /></Field>
      </div>
      <div className="mt-3"><Field label="Adresse email"><Input type="email" value={email} onChange={(e) => setEmail(e.target.value)} /></Field></div>
      {avecMotDePasse && (
        <div className="mt-3 flex items-end gap-2">
          <Field label={`Mot de passe${obligatoire ? "" : " (facultatif)"} : 8 caractères au moins, avec une minuscule et un chiffre`} className="min-w-0 flex-1">
            <Input type={visible ? "text" : "password"} autoComplete="new-password" value={motDePasse} onChange={(e) => { setMotDePasse(e.target.value); setErreur(""); }} />
          </Field>
          <Button variant="outline" className="h-10 shrink-0" aria-pressed={visible} aria-label={visible ? "Masquer le mot de passe" : "Afficher le mot de passe"} onClick={() => setVisible(!visible)}>
            {visible ? <EyeOff size={16} /> : <Eye size={16} />}
          </Button>
        </div>
      )}
      {erreur && <div role="alert" className="mt-3 rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}
