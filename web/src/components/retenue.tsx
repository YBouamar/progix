import { Lock } from "lucide-react";

/** Dalle retenue avant l'exécution (2026-12-25), à la place du bouton qui serait refusé. La raison vient du serveur et ne porte aucun montant. */
export function Retenue({ raison }: { raison: string }) {
  return (
    <div role="status" data-retenue className="mt-3 flex items-start gap-2 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">
      <Lock size={16} className="mt-0.5 shrink-0" aria-hidden /><span className="min-w-0">{raison}</span>
    </div>
  );
}
