"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { formatDate, formatDH, formatSurface } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";

type Bon = {
  id: string; numero: string; ancienNumero: string | null; dateLivraison: string; surface: number; signePar: string | null; signeLe: string | null;
  facture: string | null; dalles: { reference: string; emplacement: string; surface: number }[];
};
type Facture = {
  id: string; numero: string; ancienNumero: string | null; sansNumero?: boolean; dateFacture: string; echeance: string; origine: string;
  totalTTC: number; du: number; reste: number; statut: string; statutLabel: string;
};

const TON: Record<string, "neutre" | "orange" | "vert" | "rouge" | "violet"> = { impayee: "neutre", partielle: "orange", retard: "rouge", payee: "vert", annulee: "violet" };

/** Section « Livraisons et factures » de la fiche projet : les bons de livraison du projet, puis ses factures. */
export function LivraisonsFacturesProjet({ projetId, livraisons, factures }: { projetId: string; livraisons: boolean; factures: boolean }) {
  const [bons, setBons] = useState<Bon[] | null>(null);
  const [liste, setListe] = useState<Facture[] | null>(null);
  const [erreur, setErreur] = useState("");

  useEffect(() => {
    if (livraisons) api<{ items: Bon[] }>(`/livraisons?projetId=${projetId}&pageSize=100`).then((r) => setBons(r.items)).catch(() => setErreur("Chargement impossible."));
    if (factures) api<{ items: Facture[] }>(`/factures?projetId=${projetId}&pageSize=100`).then((r) => setListe(r.items)).catch(() => setErreur("Chargement impossible."));
  }, [projetId, livraisons, factures]);

  const surfaceLivree = (bons ?? []).reduce((s, b) => s + b.surface, 0);
  const nonFactures = (bons ?? []).filter((b) => !b.facture).length;

  return (
    <div className="mt-4 space-y-5">
      {erreur && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>}

      {livraisons && (
        <section className="rounded-xl border border-bordure bg-white">
          <div className="flex flex-wrap items-center justify-between gap-3 px-4 pt-4 md:px-6">
            <div>
              <h3 className="text-[15px] font-bold">Bons de livraison</h3>
              {bons && bons.length > 0 && (
                <p className="text-[13px] text-secondaire">{bons.length} bon{bons.length > 1 ? "s" : ""}, {formatSurface(surfaceLivree)} livrés{nonFactures > 0 ? `, ${nonFactures} pas encore facturé${nonFactures > 1 ? "s" : ""}` : ""}</p>
              )}
            </div>
            <Link href="/livraisons" className="text-[13px] font-semibold text-marine hover:underline">Émettre un bon de livraison</Link>
          </div>
          {!bons ? <div className="attente m-4 h-24" /> : bons.length === 0 ? (
            <p className="px-4 py-6 text-secondaire md:px-6">Aucun bon de livraison pour ce projet.</p>
          ) : (
            <div className="mt-3 overflow-x-auto">
              <table className="tableau-cartes w-full text-left text-[14px]">
                <thead className="whitespace-nowrap border-y border-bordure bg-fond text-[12px] text-secondaire">
                  <tr><th className="px-4 py-2.5 font-semibold md:px-6">Bon</th><th className="px-3 py-2.5 font-semibold">Livré le</th><th className="px-3 py-2.5 font-semibold">Dalles</th><th className="px-3 py-2.5 text-right font-semibold">Surface</th><th className="px-3 py-2.5 font-semibold">Signature</th><th className="px-4 py-2.5 font-semibold md:px-6">Facture</th></tr>
                </thead>
                <tbody>
                  {bons.map((b) => (
                    <tr key={b.id} className="border-b border-bordure last:border-0">
                      <td className="px-4 py-3 font-display font-semibold whitespace-nowrap md:px-6">{b.numero}{b.ancienNumero && <div className="text-[12px] font-normal text-attenue">ex {b.ancienNumero}</div>}</td>
                      <td className="px-3 py-3 whitespace-nowrap">{formatDate(b.dateLivraison)}</td>
                      <td className="px-3 py-3">{b.dalles.map((d) => d.reference).join(", ")}</td>
                      <td className="px-3 py-3 text-right font-display font-semibold whitespace-nowrap">{formatSurface(b.surface)}</td>
                      <td className="px-3 py-3">{b.signePar ? <Badge ton="vert">Signé</Badge> : <Badge ton="orange">À signer</Badge>}</td>
                      <td className="px-4 py-3 md:px-6">{b.facture ?? <span className="text-attenue">Non facturé</span>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {factures && (
        <section className="rounded-xl border border-bordure bg-white">
          <div className="flex flex-wrap items-center justify-between gap-3 px-4 pt-4 md:px-6">
            <h3 className="text-[15px] font-bold">Factures</h3>
            <Link href="/facturation" className="text-[13px] font-semibold text-marine hover:underline">Facturer</Link>
          </div>
          {!liste ? <div className="attente m-4 h-24" /> : liste.length === 0 ? (
            <p className="px-4 py-6 text-secondaire md:px-6">Aucune facture pour ce projet.</p>
          ) : (
            <div className="mt-3 overflow-x-auto">
              <table className="tableau-cartes w-full text-left text-[14px]">
                <thead className="whitespace-nowrap border-y border-bordure bg-fond text-[12px] text-secondaire">
                  <tr><th className="px-4 py-2.5 font-semibold md:px-6">Facture</th><th className="px-3 py-2.5 font-semibold">Date</th><th className="px-3 py-2.5 font-semibold">Échéance</th><th className="px-3 py-2.5 text-right font-semibold">TTC</th><th className="px-3 py-2.5 text-right font-semibold">Reste dû</th><th className="px-4 py-2.5 font-semibold md:px-6">État</th></tr>
                </thead>
                <tbody>
                  {liste.map((f) => (
                    <tr key={f.id} className="border-b border-bordure last:border-0">
                      <td className="px-4 py-3 font-display font-semibold whitespace-nowrap md:px-6">{f.sansNumero ? <><span className="rounded bg-orange-fond px-1.5 py-0.5 font-sans text-[12px] text-orange-texte">Sans numéro</span><div className="text-[12px] font-normal text-secondaire">Réf. interne {f.numero}</div></> : f.numero}{f.ancienNumero && <div className="text-[12px] font-normal text-attenue">ex {f.ancienNumero}</div>}</td>
                      <td className="px-3 py-3 whitespace-nowrap">{formatDate(f.dateFacture)}</td>
                      <td className="px-3 py-3 whitespace-nowrap">{formatDate(f.echeance)}</td>
                      <td className="px-3 py-3 text-right font-display font-semibold whitespace-nowrap">{formatDH(f.totalTTC)}</td>
                      <td className="px-3 py-3 text-right font-display font-semibold whitespace-nowrap">{formatDH(Math.max(0, f.reste))}</td>
                      <td className="px-4 py-3 md:px-6"><Badge ton={TON[f.statut] ?? "neutre"}>{f.statutLabel}</Badge></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}
    </div>
  );
}
