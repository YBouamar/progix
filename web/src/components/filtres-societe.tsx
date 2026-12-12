"use client";

import { useAuth } from "@/lib/auth";
import { useActivites } from "@/lib/activites";
import { Select } from "@/components/ui/input";

/**
 * Filtres par société et par activité des tableaux de bord et des listes (décidé le 2026-12-12). Une personne d'une seule société
 * ne voit pas le choix de la société : le serveur la lui impose.
 */
export function FiltresSocieteActivite({ entite, onEntite, activite, onActivite, className }: {
  entite?: string; onEntite?: (v: string) => void; activite: string; onActivite: (v: string) => void; className?: string;
}) {
  const { user } = useAuth();
  const activites = useActivites();
  return (
    <span className={className ?? "flex flex-wrap items-center gap-2"}>
      {onEntite && !user?.entite && (
        <Select className="w-auto" aria-label="Société" value={entite ?? ""} onChange={(e) => onEntite(e.target.value)}>
          <option value="">Les deux sociétés</option><option value="APT">AFRICA PT</option><option value="BBR">BECOMAR</option>
        </Select>
      )}
      <Select className="w-auto" aria-label="Activité" value={activite} onChange={(e) => onActivite(e.target.value)}>
        <option value="">Toutes les activités</option>
        {activites.map((a) => <option key={a.code} value={a.code}>{a.libelle}</option>)}
      </Select>
    </span>
  );
}
