"use client";

import { useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { formatDH } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { PropositionIngenieur } from "./ingenieur-execution";

type Vue = { refus: string | null; devis: { id: string; numero: string; version: number; netHT: number }[] };
const iso = (d: Date) => d.toLocaleDateString("fr-CA");

/**
 * Proposition, refusable, d'établir le contrat juste après la validation d'un devis par le client (décidé le 2026-12-22), puis d'affecter
 * l'ingénieur d'exécution une fois le contrat établi. Même route et mêmes contrôles que l'onglet Devis et contrats.
 */
export function PropositionContrat({ projetId, devisId, onClose }: { projetId: string; devisId: string; onClose: () => void }) {
  const [v, setV] = useState<Vue | null>(null);
  const [date, setDate] = useState(iso(new Date()));
  const [lieu, setLieu] = useState("Casablanca");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [etabli, setEtabli] = useState(false);
  useEffect(() => { api<Vue>(`/projets/${projetId}/contrats`).then(setV).catch(() => onClose()); }, [projetId]); // eslint-disable-line react-hooks/exhaustive-deps

  if (etabli) return <PropositionIngenieur projetId={projetId} onClose={onClose} />;
  const devis = v?.devis.find((d) => d.id === devisId);
  if (!v) return null;

  async function etablir() {
    setEnvoi(true); setErreur("");
    try {
      await api(`/projets/${projetId}/contrats`, { method: "POST", body: JSON.stringify({ devisId, dateContrat: date, lieu }) });
      setEtabli(true);
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Le contrat n'a pas pu être établi."); }
    finally { setEnvoi(false); }
  }

  // Contrat impossible pour l'instant (maîtrise d'œuvre à compléter...) : la raison est dite, il s'établira depuis le projet.
  if (v.refus || !devis) return (
    <Modal open onOpenChange={(o) => !o && onClose()} title="Devis validé : contrat à établir plus tard"
      description={v.refus ?? "Ce devis ne peut pas encore recevoir de contrat."}
      footer={<><Button variant="outline" onClick={onClose}>Fermer</Button><Button asChild><a href={`/projets/${projetId}#commercial`}>Ouvrir les contrats du projet</a></Button></>} />
  );
  return (
    <Modal open onOpenChange={(o) => !o && onClose()} title="Générer le contrat ?"
      description={`Le devis ${devis.numero} version ${devis.version} (${formatDH(devis.netHT)} HT) est validé par le client. Le contrat établi, le projet passe en réalisation.`}
      footer={
        <>
          <Button variant="outline" onClick={onClose}>Plus tard</Button>
          <Button disabled={envoi || !date} onClick={etablir}>{envoi ? "Établissement..." : "Générer le contrat"}</Button>
        </>
      }>
      <div className="grid gap-3 sm:grid-cols-2">
        <Field label="Date du contrat" required><Input type="date" value={date} onChange={(e) => setDate(e.target.value)} /></Field>
        <Field label="Fait à"><Input value={lieu} onChange={(e) => setLieu(e.target.value)} /></Field>
      </div>
      {erreur && <div role="alert" className="mt-3 text-[13px] text-rouge-texte">{erreur}</div>}
    </Modal>
  );
}
