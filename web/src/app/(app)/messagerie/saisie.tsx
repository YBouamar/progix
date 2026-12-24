"use client";

import { useEffect, useLayoutEffect, useRef } from "react";
import { FileText, Paperclip, Send, X } from "lucide-react";
import { cn, formatTaille } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { FICHIERS_MAX, TEXTE_MAX, type Brouillon } from "./types";

/** Zone de saisie : texte et fichiers. Entrée envoie au clavier d'un ordinateur ; sur téléphone, elle va à la ligne. */
export function Saisie({ brouillon, onTexte, onFichiers, onRetirer, onEnvoyer }: {
  brouillon: Brouillon; onTexte: (t: string) => void; onFichiers: (f: File[]) => void; onRetirer: (cle: string) => void; onEnvoyer: () => void;
}) {
  const champ = useRef<HTMLTextAreaElement>(null);
  const fichiers = useRef<HTMLInputElement>(null);
  const { texte, pieces, erreur } = brouillon;
  const depot = pieces.some((p) => !p.id && !p.erreur);
  const pret = !depot && (!!texte.trim() || pieces.some((p) => p.id));

  // Sur ordinateur, on écrit aussitôt ; sur téléphone, le clavier ne s'ouvre pas d'office.
  useEffect(() => { if (window.matchMedia("(pointer: fine)").matches) champ.current?.focus(); }, []);
  // La zone grandit avec le texte, jusqu'à six lignes environ.
  useLayoutEffect(() => {
    const el = champ.current;
    if (!el) return;
    el.style.height = "auto";
    el.style.height = `${Math.min(el.scrollHeight + 2, 150)}px`;
  }, [texte]);
  const envoyer = () => { if (pret) { onEnvoyer(); champ.current?.focus(); } };

  return (
    <form onSubmit={(e) => { e.preventDefault(); envoyer(); }} className="border-t border-bordure bg-white p-2 sm:p-3">
      {erreur && <p role="alert" className="mb-2 rounded-lg bg-rouge-fond px-3 py-2 text-[13px] text-rouge-texte">{erreur}</p>}
      {pieces.length > 0 && (
        <ul aria-label="Fichiers joints" className="mb-2 flex max-h-32 flex-wrap gap-2 overflow-y-auto">
          {pieces.map((p) => (
            <li key={p.cle} className={cn("flex max-w-full items-center gap-2 rounded-lg border py-1 pl-2.5 text-[13px]", p.erreur ? "border-rouge-vif/40 bg-rouge-fond text-rouge-texte" : "border-bordure bg-fond")}>
              <FileText size={15} aria-hidden className="shrink-0 text-secondaire" />
              <span className="min-w-0">
                <span className="block max-w-[190px] truncate font-semibold">{p.nom}</span>
                <span className="block text-[11.5px]">{p.erreur ?? (p.id ? formatTaille(p.taille) : `Dépôt : ${p.pct} %`)}</span>
              </span>
              <button type="button" disabled={!p.id && !p.erreur} aria-label={`Retirer ${p.nom}`} onClick={() => onRetirer(p.cle)} className="flex h-10 w-9 cursor-pointer items-center justify-center rounded-lg hover:bg-neutre-fond disabled:opacity-30"><X size={15} /></button>
            </li>
          ))}
        </ul>
      )}
      <div className="flex items-end gap-1.5 sm:gap-2">
        <input ref={fichiers} type="file" multiple hidden aria-label="Fichiers à joindre" onChange={(e) => { onFichiers(Array.from(e.target.files ?? [])); e.target.value = ""; }} />
        <Button type="button" variant="ghost" size="icon" className="h-11 w-11 shrink-0 rounded-full" disabled={pieces.length >= FICHIERS_MAX} aria-label="Joindre des fichiers" title="Joindre des fichiers" onClick={() => fichiers.current?.click()}><Paperclip size={19} /></Button>
        <textarea ref={champ} rows={1} maxLength={TEXTE_MAX} aria-label="Votre message" placeholder="Votre message" value={texte} onChange={(e) => onTexte(e.target.value)}
          onPaste={(e) => { const f = Array.from(e.clipboardData.files); if (f.length > 0 && !e.clipboardData.getData("text")) { e.preventDefault(); onFichiers(f); } }}
          onKeyDown={(e) => { if (e.key === "Enter" && !e.shiftKey && !e.nativeEvent.isComposing && window.matchMedia("(pointer: fine)").matches) { e.preventDefault(); envoyer(); } }}
          className="min-h-11 min-w-0 flex-1 resize-none rounded-2xl border border-bordure-forte px-3.5 py-2.5 text-[14px] leading-snug focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15 max-md:text-[16px]" />
        <Button type="submit" size="icon" className="h-11 w-11 shrink-0 rounded-full" disabled={!pret} aria-label="Envoyer"><Send size={18} /></Button>
      </div>
      {texte.length > TEXTE_MAX - 300 && <p className="mt-1 text-right text-[11.5px] text-secondaire">{texte.length} sur {TEXTE_MAX} caractères</p>}
    </form>
  );
}
