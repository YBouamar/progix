"use client";

import { useCallback, useEffect, useState } from "react";
import { Plus } from "lucide-react";
import { api, type Paged } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { cn, formatDate, formatDH, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { type Bon, CreationBon, FicheBon, type PreparationBon } from "../../livraisons/bon";
import { CreationFacture, type Facture, FicheFacture, NumeroFacture, TON } from "../../facturation/facture";

/**
 * Onglet Livraisons et factures (décidé le 2026-12-22) : les bons de livraison et les factures du projet, et leur création sans quitter la fiche,
 * projet déjà choisi, dalle comprise quand on part d'une dalle. Mêmes formulaires, mêmes règles et mêmes droits que les menus Livraisons et Facturation.
 */
export function LivraisonsFactures({ projetId, livraisons: voitBons, factures: voitFactures, prestation, lectureSeule, onChange }: {
  projetId: string; livraisons: boolean; factures: boolean;
  /** Projet de service : son bon d'intervention s'émet depuis l'onglet Exécution, il n'a pas de bon de livraison. */
  prestation: boolean; lectureSeule: boolean; onChange: () => void;
}) {
  const { user } = useAuth();
  const livre = voitBons && peutEcrire(user, "livraisons") && !lectureSeule && !prestation, facture = voitFactures && peutEcrire(user, "facturation") && !lectureSeule;
  const [bons, setBons] = useState<Bon[] | null>(null);
  const [prep, setPrep] = useState<PreparationBon | null>(null);
  const [factures, setFactures] = useState<Facture[] | null>(null);
  // Création en cours, avec la dalle d'où l'on part s'il y en a une.
  const [creation, setCreation] = useState<{ quoi: "bon" | "facture"; dalles: string[] } | null>(null);
  const [bon, setBon] = useState<Bon | null>(null);
  const [piece, setPiece] = useState<Facture | null>(null);

  const charger = useCallback(() => {
    if (voitBons) {
      api<Paged<Bon>>(`/livraisons?projetId=${projetId}&pageSize=100`).then((r) => setBons(r.items)).catch(() => setBons([]));
      api<PreparationBon>(`/livraisons/dalles?projetId=${projetId}`).then(setPrep).catch(() => setPrep(null));
    }
    if (voitFactures) api<{ items: Facture[] }>(`/factures?projetId=${projetId}&pageSize=100`).then((r) => setFactures(r.items)).catch(() => setFactures([]));
  }, [projetId, voitBons, voitFactures]);
  useEffect(() => { charger(); }, [charger]);
  const maj = () => { charger(); onChange(); };
  const ouvrirFacture = (id: string) => api<Facture>(`/factures/${id}`).then(setPiece).catch(() => undefined);

  return (
    <>
      {voitBons && prep && !prestation && prep.dalles.length > 0 && (livre || facture) && (
        <section className="mt-5 rounded-xl border border-bordure bg-white">
          <div className="px-4 py-4 md:px-6">
            <h3 className="text-[15px] font-bold">Livrer et facturer une dalle</h3>
            <p className="text-[13px] text-secondaire">Une dalle devient livrable quand sa commande usine est préparée ; elle se facture une fois sur un bon de livraison.</p>
          </div>
          <ul className="divide-y divide-bordure border-t border-bordure">
            {prep.dalles.map((d) => {
              const b = bons?.find((x) => x.dalles.some((l) => l.dalleId === d.id));
              return (
                <li key={d.id} className="flex flex-wrap items-center gap-x-3 gap-y-2 px-4 py-2.5 text-[13px] md:px-6">
                  <span className="font-display font-bold text-marine">{d.reference}</span>
                  <span className="text-secondaire">{d.emplacement} · {formatSurface(d.surfaceExecution)}</span>
                  <span className="ml-auto flex items-center gap-2 max-md:w-full max-md:justify-between">
                    <Badge ton={b?.facture ? "vert" : b ? "violet" : d.livrable ? "orange" : "neutre"}>{b?.facture ? `Facturée · ${b.facture}` : d.livrable ? "Prête à livrer" : d.etat}</Badge>
                    {livre && d.livrable && !prep.refus && <Button size="sm" variant="outline" className="max-md:h-11" onClick={() => setCreation({ quoi: "bon", dalles: [d.id] })}>Livrer cette dalle</Button>}
                    {facture && b && !b.facture && <Button size="sm" variant="outline" className="max-md:h-11" onClick={() => setCreation({ quoi: "facture", dalles: [d.id] })}>Facturer cette dalle</Button>}
                  </span>
                </li>
              );
            })}
          </ul>
        </section>
      )}

      {voitBons && (
        <section className="mt-5 rounded-xl border border-bordure bg-white">
          <div className="flex flex-wrap items-center justify-between gap-3 px-4 py-4 md:px-6">
            <h3 className="text-[15px] font-bold">{prestation ? "Bons d'intervention" : "Bons de livraison"} <span className="font-display text-attenue">{bons?.length ?? ""}</span></h3>
            {livre && <Button size="sm" className="max-md:h-11" onClick={() => setCreation({ quoi: "bon", dalles: [] })}><Plus size={14} />Nouveau bon de livraison</Button>}
          </div>
          {bons?.length === 0 ? <p className="border-t border-bordure px-6 py-8 text-center text-[13px] text-secondaire">{prestation ? "Aucun bon d'intervention : il s'émet depuis l'onglet Exécution, une fois les étapes de la zone faites." : "Aucun bon de livraison pour ce projet."}</p> : (
            <ul className="divide-y divide-bordure border-t border-bordure">
              {bons?.map((b) => (
                <li key={b.id}>
                  <button type="button" onClick={() => setBon(b)} className="flex w-full cursor-pointer flex-wrap items-center gap-x-4 gap-y-1 px-4 py-3 text-left text-[13px] hover:bg-fond md:px-6">
                    <span className="font-display text-[14px] font-bold text-marine">{b.numero}</span>
                    <span className="text-secondaire">{formatDate(b.dateLivraison)}</span>
                    <span className="font-display">{b.dalles.map((d) => d.reference.split("-").pop()).join(", ")}</span>
                    <span className="ml-auto font-display">{formatSurface(b.surface)}</span>
                    {!b.signePar && <Badge ton="orange">À signer</Badge>}
                    <Badge ton={b.facture ? "vert" : "neutre"}>{b.facture ? `Facturé · ${b.facture}` : "Non facturé"}</Badge>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </section>
      )}

      {voitFactures && (
        <section className="mt-5 rounded-xl border border-bordure bg-white">
          <div className="flex flex-wrap items-center justify-between gap-3 px-4 py-4 md:px-6">
            <h3 className="text-[15px] font-bold">Factures <span className="font-display text-attenue">{factures?.length ?? ""}</span></h3>
            {facture && <Button size="sm" className="max-md:h-11" onClick={() => setCreation({ quoi: "facture", dalles: [] })}><Plus size={14} />Nouvelle facture</Button>}
          </div>
          {factures?.length === 0 ? <p className="border-t border-bordure px-6 py-8 text-center text-[13px] text-secondaire">Aucune facture pour ce projet.</p> : (
            <div className="overflow-x-auto border-t border-bordure"><table className="tableau-cartes w-full text-left text-[13px]">
              <thead className="border-b border-bordure bg-fond text-[12px] text-secondaire">
                <tr>
                  <th className="px-4 py-2.5 font-semibold md:px-6">Facture</th><th className="px-4 py-2.5 font-semibold">Émise le</th><th className="px-4 py-2.5 font-semibold">Échéance</th>
                  <th className="px-4 py-2.5 font-semibold">Origine</th><th className="px-4 py-2.5 text-right font-semibold">Montant TTC</th><th className="px-4 py-2.5 text-right font-semibold">Réglé</th><th className="px-4 py-2.5 font-semibold">Paiement</th>
                </tr>
              </thead>
              <tbody>
                {factures?.map((f) => (
                  <tr key={f.id} tabIndex={0} onClick={() => ouvrirFacture(f.id)} onKeyDown={(e) => { if (e.key === "Enter") ouvrirFacture(f.id); }} className="cursor-pointer border-b border-bordure last:border-0 hover:bg-fond">
                    <td className="whitespace-nowrap px-4 py-3 md:px-6"><NumeroFacture f={f} onSaisir={() => ouvrirFacture(f.id)} /></td>
                    <td className="whitespace-nowrap px-4 py-3 font-display">{formatDate(f.dateFacture)}</td>
                    <td className={cn("whitespace-nowrap px-4 py-3 font-display", f.statut === "retard" && "font-semibold text-rouge-texte")}>{formatDate(f.echeance)}</td>
                    <td className="px-4 py-3 text-secondaire">{f.origine}</td>
                    <td className="whitespace-nowrap px-4 py-3 text-right font-display font-bold">{formatDH(f.totalTTC)}</td>
                    <td className="whitespace-nowrap px-4 py-3 text-right font-display">{formatDH(f.regle)}</td>
                    <td className="px-4 py-3"><Badge ton={TON[f.statut] ?? "neutre"}>{f.statutLabel}</Badge></td>
                  </tr>
                ))}
              </tbody>
            </table></div>
          )}
        </section>
      )}

      {creation?.quoi === "bon" && <CreationBon projetId={projetId} dalles={creation.dalles} onClose={() => setCreation(null)} onEmis={(b) => { setCreation(null); setBon(b); maj(); }} />}
      {creation?.quoi === "facture" && <CreationFacture projetId={projetId} dalles={creation.dalles} onClose={() => setCreation(null)} onEmise={(f) => { setCreation(null); setPiece(f); maj(); }} />}
      {bon && <FicheBon bon={bon} onClose={() => setBon(null)} onChange={(b) => { setBon(b); maj(); }} />}
      {piece && <FicheFacture facture={piece} onClose={() => setPiece(null)} onChange={(f) => { setPiece(f); maj(); }} />}
    </>
  );
}
