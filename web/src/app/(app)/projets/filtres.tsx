"use client";

import { ChevronUp, X } from "lucide-react";
import { formatDate } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { TYPES_OUVRAGE, libelleOuvrage, type Ref } from "./types";

/** Valeur d'un filtre pour les projets où l'information manque (même code que le serveur). */
const AUCUN = "aucun";

type Personne = { id: string; nom: string };
export type ChoixFiltres = Record<string, Personne[]>;
export type Filtres = Record<string, string>;

/** Filtres à liste, par groupe ; la clé est à la fois le paramètre de l'adresse, celui de l'API et celle des choix. */
const GROUPES: { titre: string; listes: { cle: string; label: string; vide?: string }[] }[] = [
  { titre: "Équipe", listes: [
    { cle: "ingenieurEtude", label: "Ingénieur d'étude", vide: "Non affecté" },
    { cle: "ingenieurExecution", label: "Ingénieur d'exécution", vide: "Non affecté" },
    { cle: "dessinateur", label: "Dessinateur", vide: "Non affecté" },
    { cle: "chefChantier", label: "Chef de chantier", vide: "Non affecté" },
    { cle: "commercial", label: "Commercial", vide: "Non renseigné" },
  ] },
  { titre: "Intervenants", listes: [
    { cle: "client", label: "Client" },
    { cle: "bet", label: "Bureau d'études", vide: "Non renseigné" },
    { cle: "bct", label: "Bureau de contrôle", vide: "Non renseigné" },
    { cle: "laboratoire", label: "Laboratoire", vide: "Non renseigné" },
    { cle: "architecte", label: "Architecte", vide: "Non renseigné" },
  ] },
];
const DATES = [
  { cle: "du", label: "Créé du" }, { cle: "au", label: "Créé jusqu'au" },
  { cle: "etudeDu", label: "Étude à livrer du" }, { cle: "etudeAu", label: "Étude à livrer jusqu'au" },
];
const LISTES = GROUPES.flatMap((g) => g.listes);

/** Tous les filtres du panneau, dans l'ordre d'affichage. */
export const CLES_FILTRES = [...LISTES.map((l) => l.cle), "type", "ouvrage", ...DATES.map((d) => d.cle)];

type Props = { f: Filtres; choix: ChoixFiltres; types: Ref[]; onChange: (patch: Filtres) => void };

export function PanneauFiltres({ f, choix, types, onChange, onReplier }: Props & { onReplier: () => void }) {
  return (
    <div id="filtres-projets" className="mb-4 space-y-4 rounded-xl border border-bordure bg-white p-4">
      {GROUPES.map((g) => (
        <fieldset key={g.titre}>
          <legend className="mb-2 text-[13px] font-bold">{g.titre}</legend>
          <div className="grid grid-cols-2 items-end gap-3 lg:grid-cols-5">
            {g.listes.map((l) => (
              <Field key={l.cle} label={l.label}>
                <Select value={f[l.cle] ?? ""} onChange={(e) => onChange({ [l.cle]: e.target.value })}>
                  <option value="">Tous</option>
                  {l.vide && <option value={AUCUN}>{l.vide}</option>}
                  {choix[l.cle]?.map((x) => <option key={x.id} value={x.id}>{x.nom}</option>)}
                </Select>
              </Field>
            ))}
          </div>
        </fieldset>
      ))}
      <fieldset>
        <legend className="mb-2 text-[13px] font-bold">Projet et dates</legend>
        <div className="grid grid-cols-2 items-end gap-3 lg:grid-cols-5">
          <Field label="Type d'ouvrage">
            <Select value={f.ouvrage ?? ""} onChange={(e) => onChange({ ouvrage: e.target.value })}>
              <option value="">Tous</option>
              {TYPES_OUVRAGE.map((t) => <option key={t.code} value={t.code}>{t.label}</option>)}
            </Select>
          </Field>
          <Field label="Type de construction">
            <Select value={f.type ?? ""} onChange={(e) => onChange({ type: e.target.value })}>
              <option value="">Tous</option>
              {types.map((t) => <option key={t.code} value={t.code}>{t.label}</option>)}
            </Select>
          </Field>
          {DATES.map((d) => (
            <Field key={d.cle} label={d.label}><Input type="date" value={f[d.cle] ?? ""} onChange={(e) => onChange({ [d.cle]: e.target.value })} /></Field>
          ))}
        </div>
      </fieldset>
      <div className="flex justify-end border-t border-bordure pt-3">
        <Button size="sm" variant="ghost" onClick={onReplier}><ChevronUp size={16} />Replier</Button>
      </div>
    </div>
  );
}

/** Filtres en cours, lisibles panneau fermé ; chacun se retire d'un clic. */
export function FiltresActifs({ f, choix, types, onChange }: Props) {
  const actifs = CLES_FILTRES.filter((c) => f[c]).map((cle) => {
    const liste = LISTES.find((l) => l.cle === cle);
    const date = DATES.find((d) => d.cle === cle);
    const valeur = date ? formatDate(f[cle]) : cle === "type" ? types.find((t) => t.code === f[cle])?.label
      : cle === "ouvrage" ? libelleOuvrage(f[cle])
      : f[cle] === AUCUN ? liste?.vide?.toLowerCase() : choix[cle]?.find((x) => x.id === f[cle])?.nom;
    return { cle, texte: `${date?.label ?? liste?.label ?? (cle === "ouvrage" ? "Ouvrage" : "Type")}${date ? " " : " : "}${valeur ?? "..."}` };
  });
  if (actifs.length === 0) return null;
  return (
    <div className="mb-4 flex flex-wrap items-center gap-2">
      {actifs.map((a) => (
        <button key={a.cle} type="button" onClick={() => onChange({ [a.cle]: "" })} aria-label={`Retirer le filtre ${a.texte}`}
          className="flex min-h-9 max-w-full cursor-pointer items-center gap-1.5 rounded-full bg-marine/10 px-3 py-1 text-[13px] font-semibold text-marine hover:bg-marine/20">
          <span className="truncate">{a.texte}</span><X size={14} className="shrink-0" />
        </button>
      ))}
      <Button size="sm" variant="ghost" onClick={() => onChange(Object.fromEntries(CLES_FILTRES.map((c) => [c, ""])))}>Tout effacer</Button>
    </div>
  );
}
