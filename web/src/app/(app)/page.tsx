"use client";

import Link from "next/link";
import { aQualite, peut, useAuth } from "@/lib/auth";
import { menuPour } from "@/lib/nav";
import { TableauDirection } from "./tableau-de-bord/direction";
import { TableauCommercial } from "./tableau-de-bord/commercial";
import { TableauPersonnel } from "./tableau-de-bord/personnel";
import { TableauLogistique } from "./tableau-de-bord/logistique";
import { KpiNegoce } from "./tableau-de-bord/negoce";
import { BandeauAccueil } from "./tableau-de-bord/bandeau";

/** Tableau de bord : le bandeau d'accueil, puis le tableau propre au rôle. */
export default function Accueil() {
  return (
    <>
      <BandeauAccueil />
      <TableauDuRole />
    </>
  );
}

function TableauDuRole() {
  const { user } = useAuth();
  if (!user) return null;
  // Tableau d'après les droits : la direction supervise les étapes, le bureau voit le tableau de la direction,
  // les autres d'après leurs qualités, puis la logistique.
  if (peut(user, "etape_deverrouillage")) return <TableauDirection />;
  if (peut(user, "tableau_direction")) return <TableauCommercial />;
  if (aQualite(user, "ingenieur") || aQualite(user, "dessinateur")) return <TableauPersonnel variante="etudes" />;
  if (["responsable_chantier", "chef_chantier", "chef_region"].some((q) => aQualite(user, q))) return <TableauPersonnel variante="chantier" />;
  if (aQualite(user, "commercial")) return <TableauPersonnel variante="agent" />;
  if (peut(user, "logistique")) return <TableauLogistique />;
  // Ventes directes, achats et stock : tableau propre aux fonctions qui n'ont que ces modules.
  if (peut(user, "negoce_devis") || peut(user, "negoce_factures")) return <KpiNegoce titre="Ventes directes" />;
  if (peut(user, "negoce_achats") || peut(user, "negoce_stock")) return <KpiNegoce titre="Achats et stock" />;
  const modules = menuPour(user).filter((m) => m.id !== "tdb");
  return (
    <div>
      <p className="text-secondaire">Le tableau de bord de votre rôle arrive bientôt. En attendant, voici vos modules.</p>
      <div className="mt-6 grid grid-cols-2 gap-2 sm:gap-4 xl:grid-cols-3">
        {modules.map((m) => (
          <Link key={m.id} href={m.href} className="rounded-xl border border-bordure bg-white p-5 transition-colors hover:border-marine">
            <div className="font-display text-[15px] font-bold">{m.label}</div>
            <div className="mt-1 text-[13px] text-attenue">{m.pret ? "Disponible" : "En cours de développement"}</div>
          </Link>
        ))}
      </div>
    </div>
  );
}
