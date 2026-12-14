"use client";

import { useEffect, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";

type Seuil = { jours: number; parDefaut: number; modifiable: boolean };

/**
 * Seuil d'alerte de réponse aux demandes de devis (décidé le 2026-12-14), réglé par qui les décide (chef de projet) : au-delà, une demande en attente
 * passe en retard dans la liste et un avis part une fois dans la cloche.
 */
export function DemandesDevisParam() {
  const [v, setV] = useState<Seuil | null>(null);
  const [jours, setJours] = useState("");
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);
  const charger = (r: Seuil) => { setV(r); setJours(String(r.jours)); };
  useEffect(() => { api<Seuil>("/commercial/demandes-devis/parametres").then(charger).catch(() => undefined); }, []);
  if (!v || !v.modifiable) return null;
  const enregistrer = async () => {
    try {
      charger(await api<Seuil>("/commercial/demandes-devis/parametres", { method: "PUT", body: JSON.stringify({ jours: parseInt(jours, 10) || 0 }) }));
      setMessage({ ok: true, texte: "Seuil enregistré." });
    } catch (e) { setMessage({ ok: false, texte: e instanceof ApiError ? (e.errors ? Object.values(e.errors)[0][0] : e.message) : "Enregistrement impossible." }); }
  };
  return (
    <div className="rounded-xl border border-bordure bg-white p-6">
      <h2 className="text-[15px] font-bold">Demandes de devis : délai de réponse</h2>
      <p className="mt-1 text-[13px] text-secondaire">
        Une demande en attente depuis plus de ce nombre de jours apparaît en retard dans la liste, et un avis part une seule fois dans la cloche de qui décide.
        Valeur par défaut : {v.parDefaut} jours.
      </p>
      <div className="mt-4 max-w-xs">
        <Field label="Seuil d'alerte, en jours"><Input inputMode="numeric" value={jours} onChange={(e) => { setJours(e.target.value.replace(/\D/g, "")); setMessage(null); }} /></Field>
      </div>
      <div className="mt-4 flex items-center gap-3">
        <Button onClick={enregistrer}>Enregistrer</Button>
        {message && <span role={message.ok ? "status" : "alert"} className={cn("text-[13px]", message.ok ? "text-vert-texte" : "text-rouge-texte")}>{message.texte}</span>}
      </div>
    </div>
  );
}
