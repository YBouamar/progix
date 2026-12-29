"use client";

import { useState } from "react";
import { Plus } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { filtrerDecimal, lireNombre } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";
import { ForfaitsParam } from "../parametrage/forfaits";
import { NiveauxParam } from "../parametrage/niveaux";
import { CommerciauxParam } from "../parametrage/commerciaux";
import { TypesConstructionParam } from "../parametrage/types-construction";

/** Petit bouton « gérer la liste », placé à côté d'un champ à choix : visible seulement pour qui a l'écriture sur l'élément. */
export function BoutonGerer({ libelle, onClick }: { libelle: string; onClick: () => void }) {
  return (
    <button type="button" onClick={onClick} title={libelle} aria-label={libelle}
      className="inline-flex h-9 shrink-0 cursor-pointer items-center gap-1.5 rounded-lg border border-bordure-forte bg-white px-3 text-[13px] font-semibold text-secondaire hover:bg-fond hover:text-marine">
      <Plus size={15} aria-hidden />Ajouter
    </button>
  );
}

/** Types de construction : ajouter, renommer, ordonner, désactiver ou retirer, depuis la fiche du projet. */
export function GererTypes({ onClose, onChange }: { onClose: () => void; onChange: () => void }) {
  return (
    <Modal large open onOpenChange={(o) => !o && onClose()} title="Types de construction"
      description="Les changements s'appliquent tout de suite à la liste du projet."
      footer={<Button variant="outline" onClick={onClose}>Fermer</Button>}>
      <TypesConstructionParam integre onChange={onChange} />
    </Modal>
  );
}

/** Niveaux des dalles : ajouter, renommer, ordonner ou désactiver, depuis la création d'une dalle. */
export function GererNiveaux({ onClose, onChange }: { onClose: () => void; onChange: () => void }) {
  return (
    <Modal large open onOpenChange={(o) => !o && onClose()} title="Niveaux des dalles"
      description="Les changements s'appliquent tout de suite à la liste des niveaux."
      footer={<Button variant="outline" onClick={onClose}>Fermer</Button>}>
      <NiveauxParam integre onChange={onChange} />
    </Modal>
  );
}

/** Grille des forfaits des devis : ajouter, modifier ou retirer des tranches de surface. */
export function GererGrille({ onClose, onChange }: { onClose: () => void; onChange: () => void }) {
  return (
    <Modal large open onOpenChange={(o) => !o && onClose()} title="Grille des forfaits"
      description="La grille s'applique aux projets sans forfait propre."
      footer={<Button variant="outline" onClick={onClose}>Fermer</Button>}>
      <ForfaitsParam integre onChange={onChange} />
    </Modal>
  );
}

/** Commerciaux proposés sur le projet : même écran que le Paramétrage, ouvert depuis la fiche du projet. */
export function GererCommerciaux({ onClose, onChange }: { onClose: () => void; onChange: () => void }) {
  return (
    <Modal large open onOpenChange={(o) => !o && onClose()} title="Commerciaux"
      description="Les agents commerciaux proposés sur la fiche du projet. Les ingénieurs, chefs de projet et directeurs actifs sont aussi proposés, sans figurer ici. Un commercial retiré reste affiché sur les projets qu'il porte déjà."
      footer={<Button variant="outline" onClick={onClose}>Fermer</Button>}>
      <CommerciauxParam integre onChange={onChange} />
    </Modal>
  );
}

/**
 * Forfait du projet : prix propre au projet, ou grille des forfaits par surface. Remplir le champ remplace la grille pour les devis du projet ;
 * le vider revient à la grille. Un devis émis garde le forfait de son calcul.
 */
export function ForfaitProjet({ projetId, forfaitPropre, peutGrille, onSaved }: { projetId: string; forfaitPropre: number | null; peutGrille: boolean; onSaved: () => void }) {
  const [ouvert, setOuvert] = useState(false);
  const [grille, setGrille] = useState(false);
  const [valeur, setValeur] = useState("");
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const propre = forfaitPropre ?? null;

  async function enregistrer(forfait: number | null) {
    setEnvoi(true); setErreur("");
    try {
      await api(`/projets/${projetId}/forfait`, { method: "PUT", body: JSON.stringify({ forfait }) });
      setOuvert(false);
      onSaved();
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Enregistrement impossible."); }
    finally { setEnvoi(false); }
  }

  return (
    <>
      <Button type="button" size="sm" variant="outline" onClick={() => { setValeur(propre ? String(propre).replace(".", ",") : ""); setErreur(""); setOuvert(true); }}>
        {propre ? "Modifier le forfait" : "Fixer un forfait"}
      </Button>
      <Modal open={ouvert} onOpenChange={setOuvert} title="Forfait du projet"
        description="Un forfait propre au projet remplace la grille pour tous ses devis. Les brouillons le reprennent à leur prochain enregistrement ; les devis émis gardent leur forfait."
        footer={
          <>
            <Button variant="outline" onClick={() => setOuvert(false)}>Annuler</Button>
            {propre && <Button variant="outline" disabled={envoi} onClick={() => enregistrer(null)}>Revenir à la grille</Button>}
            <Button disabled={envoi || lireNombre(valeur) <= 0} onClick={() => enregistrer(lireNombre(valeur))}>Enregistrer</Button>
          </>
        }>
        <Field label="Forfait (DH/m²)" error={erreur}>
          <Input autoFocus inputMode="decimal" value={valeur} onChange={(e) => setValeur(filtrerDecimal(e.target.value))} placeholder="Par exemple : 95" />
        </Field>
        {peutGrille && <button type="button" onClick={() => { setOuvert(false); setGrille(true); }} className="mt-3 cursor-pointer text-[13px] font-semibold text-marine hover:underline">Gérer la grille des forfaits</button>}
      </Modal>
      {grille && <GererGrille onClose={() => setGrille(false)} onChange={() => undefined} />}
    </>
  );
}
