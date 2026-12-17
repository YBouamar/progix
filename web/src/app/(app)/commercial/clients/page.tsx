"use client";

import { Suspense, useCallback, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { Search } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peut, useAuth } from "@/lib/auth";
import { cn } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";
import { SOCIETES } from "../commun/libelles";
import type { Referentiels } from "../prospects/types";
import { Prescripteurs } from "./prescripteurs";

type Titulaire = { entite: string; commercialId: string; commercialNom: string };
type LigneClient = { partenaireId: string | null; ficheId: string | null; nom: string; type: string | null; typeLabel: string | null; ville: string | null; statut: string; titulaires: Titulaire[] };
type Liste = { total: number; items: LigneClient[] };

const TAILLE = 50;

/**
 * Portefeuille clients : la direction voit tous les clients de PROGIX (la fiche se crée à l'ouverture si elle n'existe pas encore),
 * le technico-commercial ceux dont il est titulaire. Les prescripteurs (maîtres d'ouvrage, architectes, bureaux d'études) ont leur onglet.
 */
/** L'adresse porte les filtres par colonne des prescripteurs. */
export default function ClientsPage() {
  return <Suspense fallback={null}><ClientsCommerciaux /></Suspense>;
}

function ClientsCommerciaux() {
  const { user } = useAuth();
  const portefeuille = peut(user, "com_tiers");
  const prescripteurs = peut(user, "com_tiers") || peut(user, "com_affaires") || peut(user, "com_prospects");
  const [onglet, setOnglet] = useState<"clients" | "prescripteurs">("clients");
  const actif = portefeuille ? onglet : "prescripteurs";

  return (
    <div>
      <div>
        <h1 className="font-display text-2xl font-bold">Portefeuille clients</h1>
        <p className="mt-1 text-[13px] text-secondaire">Les clients suivis par les commerciaux, et les prescripteurs qui apportent des affaires.</p>
      </div>
      {portefeuille && prescripteurs && (
        <div role="tablist" aria-label="Portefeuille" className="mt-5 flex gap-2">
          {([["clients", "Clients"], ["prescripteurs", "Prescripteurs"]] as const).map(([code, label]) => (
            <button key={code} role="tab" type="button" aria-selected={onglet === code} onClick={() => setOnglet(code)}
              className={cn("cursor-pointer rounded-full px-3.5 py-1.5 text-[13px] font-semibold", onglet === code ? "bg-marine text-white" : "border border-bordure-forte bg-white text-texte hover:bg-fond")}>
              {label}
            </button>
          ))}
        </div>
      )}
      <div className="mt-4">{actif === "clients" ? <Portefeuille direction={peut(user, "com_portefeuille")} /> : <Prescripteurs />}</div>
    </div>
  );
}

function Portefeuille({ direction }: { direction: boolean }) {
  const router = useRouter();
  const [recherche, setRecherche] = useState("");
  const [q, setQ] = useState("");
  const [commercial, setCommercial] = useState("");
  const [page, setPage] = useState(1);
  const [vue, setVue] = useState<Liste | null>(null);
  const [ref, setRef] = useState<Referentiels | null>(null);
  const [erreur, setErreur] = useState("");
  const [ouverture, setOuverture] = useState<string | null>(null);

  useEffect(() => { const t = setTimeout(() => { setQ(recherche.trim()); setPage(1); }, 300); return () => clearTimeout(t); }, [recherche]);
  useEffect(() => { if (direction) api<Referentiels>("/commercial/parametres/referentiels").then(setRef).catch(() => undefined); }, [direction]);

  const charger = useCallback(async () => {
    const p = new URLSearchParams({ page: String(page), taille: String(TAILLE) });
    if (q) p.set("q", q);
    if (commercial) p.set("commercialId", commercial);
    try { setVue(await api<Liste>(`/commercial/clients?${p}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Les clients n'ont pas pu être chargés."); }
  }, [q, commercial, page]);
  useEffect(() => { charger(); }, [charger]);

  // Un client sans fiche commerciale : la fiche se crée à l'ouverture (client d'un type client ou déjà facturé).
  const ouvrir = async (c: LigneClient) => {
    if (c.ficheId) { router.push(`/commercial/fiches/${c.ficheId}`); return; }
    if (!c.partenaireId) return;
    setOuverture(c.partenaireId); setErreur("");
    try { const r = await api<{ id: string }>(`/commercial/fiches/partenaire/${c.partenaireId}`, { method: "POST" }); router.push(`/commercial/fiches/${r.id}`); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "La fiche n'a pas pu être ouverte."); }
    finally { setOuverture(null); }
  };

  const pages = vue ? Math.max(1, Math.ceil(vue.total / TAILLE)) : 1;
  return (
    <div>
      <div className="flex flex-wrap items-center gap-2">
        <div className="relative w-full sm:w-72">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-attenue" aria-hidden />
          <Input value={recherche} onChange={(e) => setRecherche(e.target.value)} placeholder="Nom ou ville" aria-label="Rechercher un client" className="pl-9" />
        </div>
        {direction && (
          <Select value={commercial} onChange={(e) => { setCommercial(e.target.value); setPage(1); }} aria-label="Commercial" className="w-auto">
            <option value="">Tous les clients de PROGIX</option>
            {(ref?.equipe ?? []).map((m) => <option key={m.userId} value={m.userId}>Portefeuille de {m.nom}</option>)}
          </Select>
        )}
        {vue && <span className="ml-auto text-[13px] text-secondaire">{vue.total} client{vue.total > 1 ? "s" : ""}</span>}
      </div>

      <div className="mt-4">
        {erreur ? <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>
          : !vue ? <div className="rounded-xl border border-bordure bg-white"><AttenteLignes /></div>
          : vue.items.length === 0 ? <p className="rounded-xl border border-bordure bg-white px-5 py-10 text-center text-[13px] text-secondaire">Aucun client dans cette vue.</p>
          : (
            <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
              <table className="tableau-cartes w-full min-w-[720px] border-collapse text-sm">
                <thead>
                  <tr className="border-b border-bordure text-left text-[12px] uppercase tracking-wide text-attenue">
                    <th className="px-4 py-3 font-semibold">Client</th><th className="px-4 py-3 font-semibold">Type</th><th className="px-4 py-3 font-semibold">Ville</th>
                    <th className="px-4 py-3 font-semibold">Commerciaux</th><th className="px-4 py-3" />
                  </tr>
                </thead>
                <tbody>
                  {vue.items.map((c, n) => (
                    <tr key={c.partenaireId ?? c.ficheId ?? n} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond" onClick={() => ouvrir(c)}>
                      <td className="px-4 py-3 font-semibold text-marine">{c.nom}</td>
                      <td className="px-4 py-3 text-secondaire">{c.typeLabel ?? c.type}</td>
                      <td className="px-4 py-3">{c.ville}</td>
                      <td className="px-4 py-3">
                        {c.titulaires.length === 0 ? <span className="font-semibold text-orange-texte">À affecter</span>
                          : c.titulaires.map((t) => <div key={t.entite}>{t.commercialNom} <span className="text-[12px] text-secondaire">({SOCIETES[t.entite] ?? t.entite})</span></div>)}
                      </td>
                      <td className="px-4 py-3 text-right">
                        <Button size="sm" variant="outline" disabled={ouverture === c.partenaireId} onClick={(ev) => { ev.stopPropagation(); ouvrir(c); }}>
                          {ouverture === c.partenaireId ? "Ouverture..." : "Ouvrir la fiche"}
                        </Button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
      </div>

      {vue && pages > 1 && (
        <div className="mt-3 flex items-center justify-end gap-3 text-[13px] text-secondaire">
          <span>Page {page} sur {pages}</span>
          <Button size="sm" variant="outline" disabled={page <= 1} onClick={() => setPage(page - 1)}>Précédent</Button>
          <Button size="sm" variant="outline" disabled={page >= pages} onClick={() => setPage(page + 1)}>Suivant</Button>
        </div>
      )}
    </div>
  );
}
