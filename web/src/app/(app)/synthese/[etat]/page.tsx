import { redirect } from "next/navigation";

/**
 * Ancienne adresse d'un état (/synthese/{code}, synthèse du 2026-12-17) : elle mène au Centre d'infos avec l'état choisi, ses critères et l'aperçu.
 * Les codes remplacés par un état de la liste (projets, reglements...) sont traduits par l'écran à partir du catalogue de l'API.
 */
export default async function AncienEtat({ params, searchParams }: {
  params: Promise<{ etat: string }>; searchParams: Promise<Record<string, string | string[] | undefined>>;
}) {
  const { etat } = await params;
  const q = new URLSearchParams();
  q.set("etat", etat);
  q.set("vue", "apercu");
  for (const [k, v] of Object.entries(await searchParams)) if (typeof v === "string" && k !== "etat") q.set(k, v);
  redirect(`/synthese?${q}`);
}
