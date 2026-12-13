"use client";

import { useState } from "react";
import { ArrowDown, ArrowUp, Plus, Trash2 } from "lucide-react";
import { api } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { LISTES, type TypeListe, type Valeur } from "./types";
import { BandeauMessage, Carte, CaseProposee, deplacerIds, useEnvoi } from "./utilitaires";

const RACINE = "/commercial/parametres/listes";

function LigneValeur({ type, valeur, i, total, liste, modifiable, envoi, agir }: {
  type: TypeListe; valeur: Valeur; i: number; total: number; liste: Valeur[]; modifiable: boolean; envoi: boolean;
  agir: (a: () => Promise<unknown>, ok?: string) => Promise<boolean>;
}) {
  const [libelle, setLibelle] = useState(valeur.libelle);
  const [activite, setActivite] = useState(valeur.activite ?? "");
  const modifie = libelle.trim() !== valeur.libelle || (type === "produit" && activite.trim() !== (valeur.activite ?? ""));
  const enregistrer = (champs: { libelle?: string; actif?: boolean; activite?: string }) =>
    agir(() => api(`${RACINE}/${type}/${valeur.id}`, {
      method: "PUT",
      body: JSON.stringify({ libelle: valeur.libelle, actif: valeur.actif, activite: valeur.activite, categorieArticleId: valeur.categorieArticleId, ...champs }),
    }));
  return (
    <div className="flex flex-wrap items-center gap-2">
      <Input className="h-9 min-w-48 flex-1" disabled={!modifiable} maxLength={150} aria-label={`Libellé de ${valeur.libelle}`} value={libelle} onChange={(e) => setLibelle(e.target.value)} />
      {type === "produit" && (
        <Input className="h-9 w-44" disabled={!modifiable} maxLength={60} placeholder="Activité (facultatif)" aria-label={`Activité de ${valeur.libelle}`} value={activite} onChange={(e) => setActivite(e.target.value)} />
      )}
      {modifiable && modifie && (
        <Button size="sm" disabled={envoi || libelle.trim() === ""} onClick={() => enregistrer({ libelle: libelle.trim(), activite: activite.trim() })}>Enregistrer</Button>
      )}
      <span className="w-24 shrink-0 text-right text-[12px] text-attenue">{valeur.usages > 0 ? `${valeur.usages} usage${valeur.usages > 1 ? "s" : ""}` : ""}</span>
      <CaseProposee actif={valeur.actif} disabled={!modifiable || envoi} onChange={(actif) => enregistrer({ actif })} />
      {modifiable && (
        <>
          <Button variant="ghost" size="icon" aria-label={`Monter ${valeur.libelle}`} disabled={envoi || i === 0}
            onClick={() => agir(() => api(`${RACINE}/${type}/ordre`, { method: "PUT", body: JSON.stringify({ ids: deplacerIds(liste, i, -1) }) }))}><ArrowUp size={15} /></Button>
          <Button variant="ghost" size="icon" aria-label={`Descendre ${valeur.libelle}`} disabled={envoi || i === total - 1}
            onClick={() => agir(() => api(`${RACINE}/${type}/ordre`, { method: "PUT", body: JSON.stringify({ ids: deplacerIds(liste, i, 1) }) }))}><ArrowDown size={15} /></Button>
          <Button variant="ghost" size="icon" aria-label={`Supprimer ${valeur.libelle}`} disabled={envoi || valeur.usages > 0}
            title={valeur.usages > 0 ? "Utilisé : décochez « Proposé »" : undefined}
            onClick={() => agir(() => api(`${RACINE}/${type}/${valeur.id}`, { method: "DELETE" }))}><Trash2 size={15} /></Button>
        </>
      )}
    </div>
  );
}

/** Listes paramétrables : sources, segments, produits d'intérêt, motifs de perte et natures de service. */
export function ListesParam({ listes, modifiable, recharger }: { listes: Record<TypeListe, Valeur[]>; modifiable: boolean; recharger: () => Promise<void> }) {
  const { envoi, message, agir } = useEnvoi(recharger);
  const [type, setType] = useState<TypeListe>("source");
  const [nouveau, setNouveau] = useState("");
  const courante = LISTES.find((l) => l.type === type)!;
  const valeurs = listes[type];
  return (
    <Carte titre="Listes de choix"
      aide="Les choix proposés dans les formulaires. Le code d'un choix est fixé à sa création : renommer un choix change son libellé partout. Un choix utilisé ne se supprime pas, décochez « Proposé ». Chaque liste garde au moins un choix proposé.">
      <div role="tablist" aria-label="Listes" className="mb-4 flex gap-5 overflow-x-auto border-b border-bordure">
        {LISTES.map((l) => (
          <button key={l.type} role="tab" aria-selected={type === l.type} onClick={() => { setType(l.type); setNouveau(""); }}
            className={cn("-mb-px cursor-pointer whitespace-nowrap border-b-2 pb-2 text-[13px] font-semibold",
              type === l.type ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-texte")}>
            {l.label}
          </button>
        ))}
      </div>
      <p className="mb-3 text-[13px] text-secondaire">{courante.aide}</p>
      <BandeauMessage message={message} />
      <div className="space-y-2">
        {valeurs.map((v, i) => (
          <LigneValeur key={`${type}-${v.id}-${v.libelle}-${v.activite}-${v.actif}`} type={type} valeur={v} i={i} total={valeurs.length} liste={valeurs} modifiable={modifiable} envoi={envoi} agir={agir} />
        ))}
      </div>
      {modifiable && (
        <form className="mt-4 flex flex-wrap gap-2" onSubmit={(e) => { e.preventDefault(); agir(() => api(`${RACINE}/${type}`, { method: "POST", body: JSON.stringify({ libelle: nouveau.trim() }) })).then((ok) => ok && setNouveau("")); }}>
          <Input className="w-72" maxLength={150} placeholder="Nouveau choix" aria-label={`Nouveau choix dans ${courante.label}`} value={nouveau} onChange={(e) => setNouveau(e.target.value)} />
          <Button type="submit" variant="outline" disabled={envoi || nouveau.trim() === ""}><Plus size={15} />Ajouter</Button>
        </form>
      )}
    </Carte>
  );
}
