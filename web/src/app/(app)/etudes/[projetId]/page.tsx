import { redirect } from "next/navigation";

/**
 * Ancienne page « Dossier d'étude » (retirée le 2026-12-14) : ses liens déjà envoyés (avis, courriels) mènent à la fiche
 * du projet, ouverte sur sa section Devis, où se règlent les études des dalles.
 */
export default async function DossierEtude({ params }: { params: Promise<{ projetId: string }> }) {
  const { projetId } = await params;
  redirect(`/projets/${projetId}#commercial`);
}
