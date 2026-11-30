"use client";

import { useEffect, useState } from "react";
import { Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";

type DevisASupprimer = { id: string; numero: string; version: number };

const pluriel = (n: number) => `${n} document${n > 1 ? "s" : ""}`;

/**
 * Confirmation de la suppression d'un brouillon. Sans document : une seule confirmation.
 * Avec des documents (Dossier de l'offre, Dossier Phase Devis) : deux avertissements successifs, car ils sont perdus avec le devis.
 */
export function ConfirmerSuppressionDevis({ ouvert, devis, documents, envoi, erreur, onFermer, onConfirmer }: {
  ouvert: boolean; devis: DevisASupprimer; documents: number; envoi: boolean; erreur?: string; onFermer: () => void; onConfirmer: () => void;
}) {
  const [etape, setEtape] = useState(1);
  useEffect(() => { if (ouvert) setEtape(1); }, [ouvert]);
  const nom = `Le brouillon ${devis.numero}${devis.version > 1 ? `, version ${devis.version},` : ""}`;
  const suite = devis.version > 1 ? " La version précédente reprend son état." : "";

  const [titre, description, bouton] = documents === 0
    ? ["Supprimer le brouillon ?", `${nom} n'a aucun chiffrage : il sera supprimé définitivement.${suite}`, "Supprimer le brouillon"]
    : etape === 1
      ? ["Ce brouillon contient des documents", documents === 1
          ? `${nom} contient 1 document, dans le Dossier de l'offre ou le Dossier Phase Devis. Il sera supprimé avec lui : téléchargez-le d'abord pour le garder.`
          : `${nom} contient ${pluriel(documents)}, dans le Dossier de l'offre et le Dossier Phase Devis. Ils seront supprimés avec lui : téléchargez d'abord ceux à garder.`, "Continuer"]
      : ["Dernier avertissement", `${documents === 1 ? `Le document du brouillon ${devis.numero} sera définitivement perdu` : `Les ${pluriel(documents)} du brouillon ${devis.numero} seront définitivement perdus`}, sans retour possible.${suite} Supprimer quand même ?`, "Supprimer le brouillon et ses documents"];
  const derniere = documents === 0 || etape === 2;

  return (
    <Modal open={ouvert} onOpenChange={(o) => { if (!o) onFermer(); }} title={titre} description={description}
      footer={
        <>
          <Button variant="outline" onClick={onFermer}>Retour</Button>
          <Button variant="danger" disabled={envoi} onClick={() => (derniere ? onConfirmer() : setEtape(2))}>{bouton}</Button>
        </>
      }>
      {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}

/**
 * Suppression d'un brouillon sans chiffrage depuis une liste (liste des devis, onglet devis du projet).
 * Le bouton n'est montré que si le serveur dit le devis supprimable ; le serveur contrôle à nouveau.
 */
export function SupprimerDevis({ devis, documents, onSupprime }: { devis: DevisASupprimer; documents: number; onSupprime: () => void }) {
  const [ouvert, setOuvert] = useState(false);
  const [envoi, setEnvoi] = useState(false);
  const [erreur, setErreur] = useState("");

  async function supprimer() {
    setEnvoi(true); setErreur("");
    try {
      await api(`/devis/${devis.id}`, { method: "DELETE" });
      setOuvert(false);
      onSupprime();
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Suppression impossible.");
    } finally {
      setEnvoi(false);
    }
  }

  // Les clics dans la fenêtre remontent l'arbre React jusqu'à la ligne cliquable de la liste : on les arrête ici.
  return (
    <span className="contents" onClick={(e) => e.stopPropagation()}>
      <Button size="icon" variant="ghost" className="text-rouge-texte" aria-label={`Supprimer le brouillon ${devis.numero}`} title="Supprimer le brouillon"
        onClick={(e) => { e.preventDefault(); setErreur(""); setOuvert(true); }}>
        <Trash2 size={15} aria-hidden />
      </Button>
      <ConfirmerSuppressionDevis ouvert={ouvert} devis={devis} documents={documents} envoi={envoi} erreur={erreur}
        onFermer={() => setOuvert(false)} onConfirmer={supprimer} />
    </span>
  );
}
