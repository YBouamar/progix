"use client";

import { MessageSquare } from "lucide-react";
import { useAuth } from "@/lib/auth";
import { cn } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { estOuverte, quand, TEINTE, TEXTE_ALERTE, TON_ETAT, type Tache } from "./types";

type Actions = { aujourdhui: string; onOuvrir: (id: string) => void; onRealiser: (t: Tache) => void };

/** Case à cocher : réalise la tâche. Une tâche terminée se rouvre depuis son panneau. */
function Case({ t, onRealiser }: { t: Tache; onRealiser: (t: Tache) => void }) {
  return (
    <label className={cn("flex h-11 w-11 shrink-0 items-center justify-center", t.gestes.realiser && "cursor-pointer")}>
      <input type="checkbox" checked={t.etat === "realisee"} disabled={!t.gestes.realiser} onChange={() => onRealiser(t)} aria-label={`Marquer « ${t.titre} » comme réalisée`}
        className="h-5 w-5 cursor-pointer accent-marine disabled:cursor-default" />
    </label>
  );
}

export function Situation({ t }: { t: Tache }) {
  return (
    <span className="inline-flex flex-wrap gap-1">
      <Badge className="whitespace-nowrap" ton={TON_ETAT[t.etat]}>{t.etatLabel}</Badge>
      {t.alerte !== "aucune" && <Badge className="whitespace-nowrap" ton={t.alerte === "retard" ? "rouge" : "orange"}>{TEXTE_ALERTE[t.alerte]}</Badge>}
      {t.priorite !== "normale" && estOuverte(t) && <Badge className="whitespace-nowrap">Priorité {t.prioriteLabel.toLowerCase()}</Badge>}
    </span>
  );
}

function NbCommentaires({ n }: { n: number }) {
  return n > 0 && <span className="inline-flex shrink-0 items-center gap-1 text-[12px] text-secondaire"><MessageSquare size={13} aria-hidden />{n}<span className="sr-only"> commentaire(s)</span></span>;
}

/** Une carte par tâche : page Aujourd'hui, et liste sur téléphone. */
export function Cartes({ items, aujourdhui, onOuvrir, onRealiser, className }: Actions & { items: Tache[]; className?: string }) {
  const { user } = useAuth();
  return (
    <ul className={cn("space-y-2", className)}>
      {items.map((t) => (
        <li key={t.id} className={cn("flex items-start rounded-xl border border-l-4 border-bordure bg-white", t.alerte === "retard" ? "border-l-rouge-vif" : t.alerte === "proche" ? "border-l-gaine" : "border-l-bordure")}>
          <Case t={t} onRealiser={onRealiser} />
          <button type="button" onClick={() => onOuvrir(t.id)} className="min-w-0 flex-1 cursor-pointer py-2.5 pr-4 text-left">
            <span className={cn("block font-semibold break-words", !estOuverte(t) && "text-secondaire line-through")}>{t.titre}</span>
            <span className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1">
              <Situation t={t} />
              <span className={cn("text-[13px]", TEINTE[t.alerte] || "text-secondaire")}>{quand(t, aujourdhui)}</span>
              <NbCommentaires n={t.commentaires} />
            </span>
            <span className="mt-1 block text-[13px] break-words text-secondaire">
              {[t.responsable.id === user?.id ? (t.createur.id === user?.id ? null : `Confiée par ${t.createur.nom}`) : `Responsable : ${t.responsable.nom}`, t.projet && `${t.projet.code} ${t.projet.libelle}`].filter(Boolean).join(" · ")}
            </span>
          </button>
        </li>
      ))}
    </ul>
  );
}

export function Tableau({ items, aujourdhui, onOuvrir, onRealiser }: Actions & { items: Tache[] }) {
  if (items.length === 0) return null;
  return (
    <div className="overflow-x-auto rounded-xl border border-bordure bg-white max-md:hidden">
      <table className="w-full text-left text-[13px]">
        <thead className="whitespace-nowrap border-b border-bordure bg-fond text-[12px] text-secondaire">
          <tr><th className="w-11"><span className="sr-only">Réalisée</span></th>{["Tâche", "Situation", "Échéance", "Responsable", "Acteurs", "Créée par", "Projet"].map((c) => <th key={c} className="px-3 py-3 font-semibold">{c}</th>)}</tr>
        </thead>
        <tbody className="divide-y divide-bordure">
          {items.map((t) => (
            <tr key={t.id} onClick={() => onOuvrir(t.id)} className="cursor-pointer align-top hover:bg-fond">
              <td onClick={(e) => e.stopPropagation()}><Case t={t} onRealiser={onRealiser} /></td>
              <td className="min-w-[200px] px-3 py-3">
                <button type="button" onClick={(e) => { e.stopPropagation(); onOuvrir(t.id); }} className={cn("cursor-pointer text-left font-semibold break-words hover:underline", !estOuverte(t) && "text-secondaire line-through")}>{t.titre}</button>{" "}
                <NbCommentaires n={t.commentaires} />
              </td>
              <td className="px-3 py-3"><Situation t={t} /></td>
              <td className={cn("whitespace-nowrap px-3 py-3 font-display", TEINTE[t.alerte])}>{t.echeance ? quand(t, aujourdhui) : <span className="text-attenue">Sans échéance</span>}</td>
              <td className="px-3 py-3">{t.responsable.nom}</td>
              <td className="px-3 py-3 text-secondaire">{t.acteurs.map((a) => <div key={a.id}>{a.nom}</div>)}</td>
              <td className="px-3 py-3 text-secondaire">{t.createur.nom}</td>
              <td className="max-w-[220px] px-3 py-3 text-secondaire">{t.projet && <><span className="font-display text-texte">{t.projet.code}</span><span className="block truncate" title={t.projet.libelle}>{t.projet.libelle}{t.projet.supprime && " (supprimé)"}</span></>}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
