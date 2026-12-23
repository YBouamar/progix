import type { Metadata } from "next";
import { Formulaire } from "./formulaire";

// Rendue à chaque demande : le nonce des scripts change à chaque réponse.
export const dynamic = "force-dynamic";

export const metadata: Metadata = {
  title: "Vos informations",
  description: "Saisie de vos informations.",
  manifest: null,
  referrer: "no-referrer",
  robots: { index: false, follow: false },
};

/** Page publique ouverte par le lien envoyé à un client : elle ne lit aucune session et n'affiche aucune donnée de PROGIX. */
export default function InformationsPage() {
  return <Formulaire />;
}
