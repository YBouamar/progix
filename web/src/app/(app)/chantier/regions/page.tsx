"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { ArrowLeft, Plus, Trash2, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { AttenteFiche } from "@/components/ui/attente";
import { useActualisation } from "@/lib/temps-reel";

type Personne = { id: string; nom: string };
type Region = { id: string; nom: string; actif: boolean; chefRegionId: string | null; chefRegionNom: string | null; membres: { userId: string; nom: string }[] };
type Vue = { regions: Region[]; chefsRegion: Personne[]; chefsChantier: (Personne & { regionId: string | null })[] };

/**
 * Régions de chantier : chaque région a un chef de région et des chefs de chantier.
 * Le chef de région suit les chantiers des chefs de chantier de sa région, avec les mêmes droits qu'eux.
 */
export default function RegionsPage() {
  const [vue, setVue] = useState<Vue | null>(null);
  const [erreur, setErreur] = useState("");
  const [nouvelle, setNouvelle] = useState("");
  const [envoi, setEnvoi] = useState(false);

  const charger = useCallback(() => {
    api<Vue>("/chantier/regions").then(setVue).catch((e) => setErreur(e instanceof ApiError ? e.message : "Les régions n'ont pas pu être chargées."));
  }, []);
  useEffect(() => { charger(); }, [charger]);
  useActualisation(["type:Region", "type:MembreRegion"], charger, { forcer: true });

  async function agir(chemin: string, init: RequestInit) {
    setEnvoi(true); setErreur("");
    try { setVue(await api<Vue>(chemin, init)); return true; }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "L'enregistrement a échoué."); return false; }
    finally { setEnvoi(false); }
  }

  async function creer() {
    if (await agir("/chantier/regions", { method: "POST", body: JSON.stringify({ nom: nouvelle }) })) setNouvelle("");
  }

  const modifier = (r: Region, champs: Partial<{ nom: string; actif: boolean; chefRegionId: string | null }>) =>
    agir(`/chantier/regions/${r.id}`, { method: "PUT", body: JSON.stringify({ nom: r.nom, actif: r.actif, chefRegionId: r.chefRegionId, ...champs }) });

  const membres = (r: Region, ids: string[]) =>
    agir(`/chantier/regions/${r.id}/membres`, { method: "PUT", body: JSON.stringify({ userIds: ids }) });

  if (!vue) return erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div> : <AttenteFiche />;

  const sansRegion = vue.chefsChantier.filter((c) => !c.regionId);
  const nomRegion = (id: string | null) => vue.regions.find((r) => r.id === id)?.nom;

  return (
    <div className="max-w-5xl">
      <Link href="/chantier" className="mb-4 inline-flex items-center gap-1.5 text-[13px] font-semibold text-secondaire hover:text-marine">
        <ArrowLeft size={14} />Retour au chantier
      </Link>
      <h1 className="font-display text-2xl font-bold">Régions</h1>
      <p className="mt-1 max-w-3xl text-[13px] text-secondaire">
        Rattachez chaque chef de chantier à une région et nommez son chef de région. Le chef de région voit et suit les chantiers
        des chefs de chantier de sa région, avec les mêmes droits qu&apos;eux. Il est proposé comme CR sur la fiche de mise en tension.
      </p>

      <form className="mt-5 flex flex-wrap gap-2" onSubmit={(e) => { e.preventDefault(); creer(); }}>
        <Input className="w-72" placeholder="Nom de la nouvelle région" value={nouvelle} maxLength={100} onChange={(e) => setNouvelle(e.target.value)} aria-label="Nom de la nouvelle région" data-sans-saisie />
        <Button type="submit" disabled={envoi || nouvelle.trim() === ""}><Plus size={15} />Ajouter la région</Button>
      </form>

      {erreur && <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}

      {sansRegion.length > 0 && (
        <div className="mt-4 rounded-lg bg-orange-fond px-4 py-2.5 text-[13px] text-orange-texte">
          Sans région : {sansRegion.map((c) => c.nom).join(", ")}. Aucun chef de région ne suit leurs chantiers.
        </div>
      )}

      {vue.regions.length === 0 ? (
        <div className="mt-6 rounded-xl border border-dashed border-bordure bg-white px-6 py-10 text-center text-[13px] text-secondaire">
          Aucune région pour l&apos;instant. Ajoutez la première ci-dessus.
        </div>
      ) : (
        <div className="mt-6 grid gap-4 md:grid-cols-2">
          {vue.regions.map((r) => {
            const libres = vue.chefsChantier.filter((c) => c.regionId !== r.id);
            return (
              <section key={r.id} className={`rounded-xl border border-bordure bg-white p-4 ${r.actif ? "" : "opacity-70"}`}>
                <div className="flex items-start gap-2">
                  <NomRegion region={r} disabled={envoi} onRenommer={(nom) => modifier(r, { nom })} />
                  {!r.actif && <span className="mt-1 rounded-full bg-fond px-2 py-0.5 text-[12px] text-secondaire">Désactivée</span>}
                </div>

                <label className="mt-3 block text-[12px] font-semibold text-secondaire">Chef de région
                  <Select className="mt-1" value={r.chefRegionId ?? ""} disabled={envoi} onChange={(e) => modifier(r, { chefRegionId: e.target.value || null })}>
                    <option value="">{vue.chefsRegion.length === 0 ? "Aucun utilisateur « Chef de région »" : "Aucun"}</option>
                    {vue.chefsRegion.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}
                  </Select>
                </label>

                <div className="mt-3 text-[12px] font-semibold text-secondaire">Chefs de chantier</div>
                {r.membres.length === 0 ? (
                  <div className="mt-1 text-[13px] text-secondaire">Aucun chef de chantier dans cette région.</div>
                ) : (
                  <ul className="mt-1 flex flex-wrap gap-1.5">
                    {r.membres.map((m) => (
                      <li key={m.userId} className="inline-flex items-center gap-1 rounded-full bg-fond py-0.5 pl-2.5 pr-1 text-[13px]">
                        {m.nom}
                        <button type="button" className="rounded-full p-0.5 text-secondaire hover:bg-white hover:text-rouge-texte" disabled={envoi}
                          aria-label={`Retirer ${m.nom} de la région`} onClick={() => membres(r, r.membres.filter((x) => x.userId !== m.userId).map((x) => x.userId))}>
                          <X size={13} />
                        </button>
                      </li>
                    ))}
                  </ul>
                )}
                {libres.length > 0 && (
                  <Select className="mt-2" value="" disabled={envoi} aria-label={`Ajouter un chef de chantier à ${r.nom}`}
                    onChange={(e) => e.target.value && membres(r, [...r.membres.map((x) => x.userId), e.target.value])}>
                    <option value="">Ajouter un chef de chantier</option>
                    {libres.map((c) => <option key={c.id} value={c.id}>{c.nom}{c.regionId ? ` (actuellement : ${nomRegion(c.regionId)})` : ""}</option>)}
                  </Select>
                )}

                <div className="mt-4 flex flex-wrap gap-2 border-t border-bordure pt-3">
                  <Button size="sm" variant="outline" disabled={envoi} onClick={() => modifier(r, { actif: !r.actif })}>{r.actif ? "Désactiver" : "Réactiver"}</Button>
                  {!r.chefRegionId && r.membres.length === 0 && (
                    <Button size="sm" variant="outline" disabled={envoi} onClick={() => agir(`/chantier/regions/${r.id}`, { method: "DELETE" })}><Trash2 size={14} />Supprimer</Button>
                  )}
                </div>
              </section>
            );
          })}
        </div>
      )}
    </div>
  );
}

function NomRegion({ region, disabled, onRenommer }: { region: Region; disabled: boolean; onRenommer: (nom: string) => Promise<boolean> }) {
  const [edition, setEdition] = useState(false);
  const [nom, setNom] = useState(region.nom);
  if (!edition)
    return (
      <div className="flex flex-1 items-center gap-2">
        <h2 className="font-display text-lg font-bold">{region.nom}</h2>
        <button type="button" className="text-[12px] font-semibold text-marine underline" onClick={() => { setNom(region.nom); setEdition(true); }}>Renommer</button>
      </div>
    );
  return (
    <form className="flex flex-1 gap-2" onSubmit={async (e) => { e.preventDefault(); if (await onRenommer(nom)) setEdition(false); }}>
      <Input value={nom} maxLength={100} onChange={(e) => setNom(e.target.value)} aria-label="Nom de la région" autoFocus />
      <Button size="sm" type="submit" disabled={disabled || nom.trim() === ""}>Enregistrer</Button>
      <Button size="sm" type="button" variant="outline" onClick={() => setEdition(false)}>Annuler</Button>
    </form>
  );
}
