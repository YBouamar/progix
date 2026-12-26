"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Plus } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { formatDate, formatDH } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { TON_ETAT, type DevisDetail, type DevisListe } from "../../devis/types";
import { SupprimerDevis } from "../../devis/suppression";
import { type DalleSuivie, emplacement } from "./execution";
import { RemarquesDuDevis, useRemarquesDalles } from "./remarques-dalles";
import { Partie } from "@/components/ui/partie";
import { IngenieurEtude } from "@/components/ingenieur-projet";

export function DevisProjet({ projetId, dalles, lectureSeule }: { projetId: string; dalles: DalleSuivie[] | null; lectureSeule: boolean }) {
  const router = useRouter();
  // L'administrateur consulte les devis sans en créer.
  const { user } = useAuth();
  const peutCreer = !lectureSeule && user?.role !== "administrateur";
  const [liste, setListe] = useState<DevisListe["items"]>([]);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const sansPdf = liste.filter((d) => d.pdfSigne === false);
  const remarques = useRemarquesDalles(projetId, "devis");
  const nbRemarques = remarques?.remarques.length ?? 0;

  const charger = useCallback(() => {
    api<DevisListe>(`/devis?projetId=${projetId}&pageSize=100`).then((r) => setListe(r.items)).catch(() => undefined);
  }, [projetId]);
  useEffect(() => { charger(); }, [charger]);

  async function creer() {
    setEnvoi(true); setErreur("");
    try {
      const d = await api<DevisDetail>("/devis", { method: "POST", body: JSON.stringify({ projetId }) });
      router.push(`/devis/${d.id}?depuis=projet`);
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Création impossible.");
      setEnvoi(false);
    }
  }

  return (
    <>
    {/* Ses devis en brouillon le suivent : la liste se relit. */}
    <IngenieurEtude projetId={projetId} code="commercial/ingenieur" lectureSeule={lectureSeule} onChange={charger} />
    <Partie code="commercial/devis" titre="Devis" nb={liste.length} corps="px-4 pb-4 md:px-6 md:pb-6"
      badges={<>
        {sansPdf.length > 0 && <Badge ton="orange">{sansPdf.length} devis signé{sansPdf.length > 1 ? "s" : ""} à importer</Badge>}
        {nbRemarques > 0 && <Badge ton="orange">{nbRemarques} remarque{nbRemarques > 1 ? "s" : ""}</Badge>}
      </>}
      actions={peutCreer && <Button size="sm" variant="outline" disabled={envoi} onClick={creer}><Plus size={14} />Nouveau devis</Button>}>
      {erreur && <div role="alert" className="mb-3 rounded-lg bg-rouge-fond px-4 py-2 text-rouge-texte">{erreur}</div>}
      {sansPdf.length > 0 && (
        <div role="status" className="mb-3 rounded-lg bg-orange-fond px-4 py-2.5 text-[13px] text-orange-texte">
          <span className="font-semibold">Devis signé du client à importer.</span>{" "}
          {sansPdf.map((d) => d.numero).join(", ")} {sansPdf.length > 1 ? "sont validés" : "est validé"} sans le PDF signé et cacheté par le client : ouvrez le devis pour le déposer.
        </div>
      )}
      {liste.length === 0 ? <div className="text-[13px] text-attenue">Aucun devis pour ce projet.</div> : (
        <ul className="divide-y divide-bordure">
          {liste.map((d) => (
            <li key={d.id} className="py-1.5">
              <div className="flex items-center gap-1">
              <Link href={`/devis/${d.id}?depuis=projet`} className="flex flex-1 flex-wrap items-center gap-3 py-2.5 hover:text-marine">
                <span className="font-display font-bold text-marine">{d.numero} · version {d.version}</span>
                {d.variante && <span className="text-[13px] font-semibold text-secondaire">{d.variante}</span>}
                <Badge ton={TON_ETAT[d.etat] ?? "neutre"}>{d.etatLabel}</Badge>
                {d.pdfSigne === false && <Badge ton="orange">Devis signé à importer</Badge>}
                <span className="text-[13px] text-secondaire">{formatDate(d.dateDevis)}</span>
                <span className="ml-auto font-display font-bold">{formatDH(d.totalTTC)} TTC</span>
              </Link>
              {!lectureSeule && d.supprimable && <SupprimerDevis devis={d} documents={d.documents} onSupprime={charger} />}
              </div>
              <div className="flex flex-wrap items-center gap-2 pb-2 text-[13px] text-secondaire">
                <span>Ingénieur d&apos;étude : <span className="font-semibold text-texte">{d.ingenieur ?? "non affecté"}</span></span>
              </div>
            </li>
          ))}
        </ul>
      )}
      {remarques && <RemarquesDuDevis niveau={remarques} dalles={(dalles ?? []).map((d) => ({ id: d.id, reference: d.reference, emplacement: emplacement(d) }))} />}
    </Partie>
    </>
  );
}
