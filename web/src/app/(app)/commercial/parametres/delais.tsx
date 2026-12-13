"use client";

import { useState } from "react";
import { api } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";
import type { Delais } from "./types";
import { BandeauMessage, Carte, useEnvoi } from "./utilitaires";

type Texte = Record<keyof Delais, string>;
const versTexte = (d: Delais): Texte => ({
  heuresH24: String(d.heuresH24), heuresH48: String(d.heuresH48), heuresPlus48h: String(d.heuresPlus48h),
  joursVerification: String(d.joursVerification), joursActions: String(d.joursActions), moisConservationAvis: String(d.moisConservationAvis),
});

const CHAMPS: { cle: keyof Delais; label: string; unite: string }[] = [
  { cle: "heuresH24", label: "Délai « 24 h »", unite: "heures" },
  { cle: "heuresH48", label: "Délai « 48 h »", unite: "heures" },
  { cle: "heuresPlus48h", label: "Délai « plus de 48 h »", unite: "heures (120 h = 5 jours)" },
  { cle: "joursVerification", label: "Vérification d'une réclamation traitée", unite: "jours après le visa du traitement" },
  { cle: "joursActions", label: "Alerte des prochaines actions", unite: "jours" },
  { cle: "moisConservationAvis", label: "Conservation des avis de la cloche", unite: "mois" },
];

/** Délais des réclamations, de leur vérification, des alertes et de la conservation des avis. */
export function DelaisParam({ delais, modifiable, recharger }: { delais: Delais; modifiable: boolean; recharger: () => Promise<void> }) {
  const { envoi, message, agir } = useEnvoi(recharger);
  const [t, setT] = useState<Texte>(versTexte(delais));
  const nombres = Object.fromEntries(Object.entries(t).map(([k, v]) => [k, v === "" ? null : Number(v)]));
  const modifie = JSON.stringify(t) !== JSON.stringify(versTexte(delais));
  return (
    <Carte titre="Délais"
      aide="Le délai choisi à l'enregistrement d'une réclamation donne son échéance. Une échéance déjà calculée ne change pas : le nouveau délai s'applique aux réclamations enregistrées ensuite, et à celles renvoyées en traitement ou réaffectées.">
      <BandeauMessage message={message} />
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        {CHAMPS.map((c) => (
          <Field key={c.cle} label={c.label}>
            <Input inputMode="numeric" disabled={!modifiable} aria-describedby={`unite-${c.cle}`} value={t[c.cle]}
              onChange={(e) => setT({ ...t, [c.cle]: e.target.value.replace(/\D/g, "").slice(0, 5) })} />
            <span id={`unite-${c.cle}`} className="mt-1 block text-[12px] text-attenue">{c.unite}</span>
          </Field>
        ))}
      </div>
      {modifiable && (
        <div className="mt-5 flex items-center gap-3">
          <Button disabled={envoi || !modifie}
            onClick={() => agir(() => api("/commercial/parametres/delais", { method: "PUT", body: JSON.stringify(nombres) }), "Délais enregistrés.")}>Enregistrer</Button>
          {modifie && <Button variant="ghost" onClick={() => setT(versTexte(delais))}>Annuler</Button>}
        </div>
      )}
    </Carte>
  );
}
