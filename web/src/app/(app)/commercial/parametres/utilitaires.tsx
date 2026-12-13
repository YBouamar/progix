"use client";

import { useCallback, useState } from "react";
import { ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";

export type Message = { ok: boolean; texte: string };

/** Premier message utile d'une erreur de l'API (erreur métier, ou première erreur de saisie). */
export function texteErreur(e: unknown, defaut = "L'enregistrement a échoué."): string {
  if (e instanceof ApiError) {
    const premiere = e.errors ? Object.values(e.errors).flat()[0] : undefined;
    return premiere ?? e.message;
  }
  return defaut;
}

/** Exécute une action d'enregistrement, puis recharge la vue ; garde le message de réussite ou d'échec. */
export function useEnvoi(recharger: () => Promise<void>) {
  const [envoi, setEnvoi] = useState(false);
  const [message, setMessage] = useState<Message | null>(null);
  const agir = useCallback(async (action: () => Promise<unknown>, reussite?: string) => {
    setEnvoi(true);
    setMessage(null);
    try {
      await action();
      await recharger();
      if (reussite) setMessage({ ok: true, texte: reussite });
      return true;
    } catch (e) {
      setMessage({ ok: false, texte: texteErreur(e) });
      return false;
    } finally {
      setEnvoi(false);
    }
  }, [recharger]);
  return { envoi, message, agir, setMessage };
}

export function BandeauMessage({ message }: { message: Message | null }) {
  if (!message) return null;
  return (
    <div role={message.ok ? "status" : "alert"}
      className={cn("mb-3 rounded-lg px-4 py-2.5 text-[13px]", message.ok ? "bg-vert-fond text-vert-texte" : "bg-rouge-fond text-rouge-texte")}>
      {message.texte}
    </div>
  );
}

/** Nouvel ordre d'une liste après avoir déplacé l'élément i d'un cran. */
export function deplacerIds<T extends { id: string }>(liste: T[], i: number, sens: -1 | 1): string[] {
  const ids = liste.map((x) => x.id);
  [ids[i], ids[i + sens]] = [ids[i + sens], ids[i]];
  return ids;
}

export const Carte = ({ titre, aide, children }: { titre: string; aide?: string; children: React.ReactNode }) => (
  <section className="rounded-xl border border-bordure bg-white p-6">
    <h2 className="text-[15px] font-bold">{titre}</h2>
    {aide && <p className="mt-1 max-w-3xl text-[13px] text-secondaire">{aide}</p>}
    <div className="mt-4">{children}</div>
  </section>
);

export const CaseProposee = ({ actif, disabled, onChange, label = "Proposé" }: { actif: boolean; disabled?: boolean; onChange: (v: boolean) => void; label?: string }) => (
  <label className="flex shrink-0 cursor-pointer items-center gap-2 text-[13px] text-secondaire">
    <input type="checkbox" className="h-4 w-4 accent-marine" disabled={disabled} checked={actif} onChange={(e) => onChange(e.target.checked)} />
    {label}
  </label>
);
