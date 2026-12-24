export type NavItem = { id: string; label: string; href: string; icon: string; pret?: boolean };

const ITEMS: Record<string, NavItem> = {
  tdb: { id: "tdb", label: "Tableau de bord", href: "/", icon: "M3 3h8v10H3zM13 3h8v6h-8zM13 11h8v10h-8zM3 15h8v6H3z", pret: true },
  // Mes tâches (décidé le 2026-12-24) : ouvert à toutes les fonctions, sans module d'habilitation.
  taches: { id: "taches", label: "Mes tâches", href: "/taches", pret: true, icon: "M4 6l1.5 1.5L8 5M4 12l1.5 1.5L8 11M4 18l1.5 1.5L8 17M12 6h8M12 12h8M12 18h8" },
  // Messagerie entre utilisateurs (décidée le 2026-12-24) : ouverte à toutes les fonctions. Le chat d'un projet reste dans sa fiche.
  messagerie: { id: "messagerie", label: "Messagerie", href: "/messagerie", pret: true, icon: "M21 11.5a8.4 8.4 0 0 1-9 8.4 9.6 9.6 0 0 1-3.9-.8L3 21l1.9-4.6A8 8 0 0 1 3 11.5 8.4 8.4 0 0 1 12 3a8.4 8.4 0 0 1 9 8.5zM8 10.5h8M8 14h5" },
  projets: { id: "projets", label: "Projets", href: "/projets", pret: true, icon: "M3 7l9-4 9 4-9 4-9-4zM3 12l9 4 9-4M3 17l9 4 9-4" },
  planning: { id: "planning", label: "Planning", href: "/planning", pret: true, icon: "M4 5h16v16H4zM4 10h16M8 3v4M16 3v4M8 14h3M8 17h6" },
  devis: { id: "devis", label: "Devis", href: "/devis", pret: true, icon: "M6 2h9l5 5v15H6zM14 2v6h6M9 13h6M9 17h6" },
  clients: { id: "clients", label: "Clients et partenaires", href: "/clients", pret: true, icon: "M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM22 21v-2a4 4 0 0 0-3-3.9M16 3.1a4 4 0 0 1 0 7.8" },
  livraisons: { id: "livraisons", label: "Livraisons", href: "/livraisons", pret: true, icon: "M1 5h14v11H1zM15 9h4l4 4v3h-8zM5.5 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM18.5 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4z" },
  facturation: { id: "facturation", label: "Facturation", href: "/facturation", pret: true, icon: "M5 2h14v20l-3-2-2 2-2-2-2 2-2-2-3 2zM9 8h6M9 12h6" },
  tresorerie: { id: "tresorerie", label: "Trésorerie", href: "/tresorerie", pret: true, icon: "M2 6h20v12H2zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z" },
  etude: { id: "etude", label: "Étude", href: "/etudes", pret: true, icon: "M3 17l10-10 4 4L7 21H3zM14 6l2-2 4 4-2 2M9 11l4 4" },
  execution: { id: "execution", label: "Exécution", href: "/execution", pret: true, icon: "M4 4h12l4 4v12H4zM16 4v4h4M8 13h8M8 17h5M8 9h3" },
  chantier: { id: "chantier", label: "Chantier", href: "/chantier", pret: true, icon: "M3 21h18M5 21V9l7-5 7 5v12M9 21v-6h6v6M9 11h.01M15 11h.01" },
  logistique: { id: "logistique", label: "Logistique", href: "/logistique", pret: true, icon: "M21 8l-9-5-9 5v8l9 5 9-5zM3 8l9 5 9-5M12 13v8" },
  repIng: { id: "repIng", label: "Répartition des ingénieurs", href: "/repartition/ingenieurs", pret: true, icon: "M4 4h4v16H4zM10 4h4v10h-4zM16 4h4v13h-4z" },
  perfDes: { id: "perfDes", label: "Performance des dessinateurs", href: "/performance/dessinateurs", pret: true, icon: "M3 3v18h18M7 15l4-5 3 3 5-7" },
  perfIng: { id: "perfIng", label: "Performance des ingénieurs", href: "/performance/ingenieurs", pret: true, icon: "M3 3v18h18M8 17V11M13 17V7M18 17v-4" },
  niveaux: { id: "niveaux", label: "Niveaux des dalles", href: "/niveaux", pret: true, icon: "M4 20h16M4 15h16M4 10h16M4 5h16" },
  // Synthèse (décidée le 2026-12-17) : états de consultation et d'impression, réservés au directeur, au chef de projet et au responsable administratif.
  synthese: { id: "synthese", label: "Synthèse", href: "/synthese", pret: true, icon: "M4 19h16M6 16V9M11 16V5M16 16v-5M20 5l-4 4-3-2-4 4" },
  param: { id: "param", label: "Paramétrage", href: "/parametrage", pret: true, icon: "M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M16 4v4M10 10v4M18 16v4" },
};

/** Module d'habilitation de chaque entrée du menu. Le tableau de bord, « Mes tâches » et la Messagerie n'en dépendent pas. */
const MODULES: Record<string, string> = {
  projets: "projets", planning: "planning", devis: "devis", clients: "clients", livraisons: "livraisons", facturation: "facturation", tresorerie: "tresorerie",
  etude: "etude", execution: "execution", chantier: "chantier", logistique: "logistique", repIng: "repartition_ingenieurs", perfDes: "performance_dessinateurs", perfIng: "performance_ingenieurs",
  niveaux: "niveaux", param: "parametrage",
};

/** Modules de consultation : ils n'ont pas de niveau « écriture ». */
const CONSULTATION = ["tresorerie", "performance_dessinateurs", "performance_ingenieurs"];

type Droits = { droits?: Record<string, number>; role?: string };

/** Fonctions (de référence) qui voient la Synthèse : les mêmes que la politique « synthese » de l'API (Policies.RolesSynthese). */
const ROLES_SYNTHESE = ["directeur", "chef_projet", "responsable_administratif"];

/** La Synthèse ne dépend pas d'un module d'habilitation : elle suit la fonction de référence, comme l'API. */
export const voitSynthese = (u: Droits) => ROLES_SYNTHESE.includes(u.role ?? "");

/** Regroupement du menu par domaine. L'ordre des groupes est celui de l'affichage. */
const GROUPES: { label: string; ids: string[]; icon?: string; plat?: boolean }[] = [
  { label: "Suivi", ids: ["tdb", "taches", "messagerie", "planning", "projets"], plat: true },
  { label: "Commercial", ids: ["devis", "clients", "livraisons", "facturation", "tresorerie"], icon: "tresorerie" },
  { label: "Études et chantier", ids: ["etude", "execution", "chantier", "logistique", "repIng", "perfDes", "perfIng", "niveaux"], icon: "chantier" },
  { label: "Synthèse", ids: ["synthese"], plat: true },
  { label: "Réglages", ids: ["param"], plat: true },
];

/** Une entrée apparaît dès que la fonction de la personne a au moins la lecture sur son module. */
const visible = (u: Droits, id: string) => id === "synthese" ? voitSynthese(u) : !MODULES[id] || (u.droits?.[MODULES[id]] ?? 0) >= 1;

/**
 * Menu de la personne, par groupes non vides. Un groupe `plat` (Suivi, Réglages) ou réduit à une seule entrée s'affiche à plat ;
 * les autres sont des rubriques repliables, avec l'icône du domaine.
 */
export function groupesPour(u: Droits): { label: string; icon: string; plat: boolean; items: NavItem[] }[] {
  return GROUPES.map((g) => {
    const items = g.ids.filter((i) => visible(u, i)).map((i) => ITEMS[i]);
    return { label: g.label, icon: ITEMS[g.icon ?? g.ids[0]].icon, plat: !!g.plat || items.length <= 1, items };
  }).filter((g) => g.items.length > 0);
}

/** Entrées mises en avant dans la barre du bas sur téléphone, par fonction, après le tableau de bord. */
const RACCOURCIS: Record<string, string[]> = {
  chef_chantier: ["chantier", "projets", "logistique"],
  chef_region: ["chantier", "projets", "logistique"],
  responsable_chantier: ["chantier", "projets", "logistique"],
  gestionnaire_stock: ["logistique", "chantier", "projets"],
  responsable_logistique: ["logistique", "chantier", "projets"],
  ingenieur: ["planning", "etude", "execution", "projets"],
  ingenieur_chef: ["planning", "etude", "execution", "projets"],
  dessinateur: ["execution", "etude", "projets"],
  dessinateur_chef: ["execution", "etude", "projets"],
  agent_commercial: ["planning", "projets", "devis", "clients"],
  administrateur: ["projets", "devis", "facturation"],
  responsable_administratif: ["projets", "devis", "facturation"],
  directeur: ["projets", "synthese", "facturation"],
};
const RACCOURCIS_PAR_DEFAUT = ["projets", "chantier", "devis", "facturation", "etude", "logistique"];

/**
 * Barre du bas sur téléphone : le tableau de bord, les deux premières entrées utiles à la fonction parmi celles qu'elle voit,
 * puis « Mes tâches » ; le reste du menu s'ouvre par « Plus ».
 */
export function raccourcisPour(u: Droits & { role?: string }): NavItem[] {
  const voulus = [...(RACCOURCIS[u.role ?? ""] ?? []), ...RACCOURCIS_PAR_DEFAUT, ...Object.keys(ITEMS)];
  const ids = [...new Set(voulus)].filter((i) => i !== "tdb" && i !== "taches" && i !== "messagerie" && visible(u, i)).slice(0, 2);
  return [ITEMS.tdb, ...ids.map((i) => ITEMS[i]), ITEMS.taches];
}

export function menuPour(u: Droits): NavItem[] {
  return Object.keys(ITEMS).filter((i) => visible(u, i)).map((i) => ITEMS[i]);
}

/** Accès de la personne à la page ouverte : son module, son niveau, et si ce module connaît l'écriture. */
export function accesPage(u: Droits, pathname: string): { module: string; label: string; niveau: number; consultation: boolean } | null {
  const item = Object.values(ITEMS).filter((i) => i.href !== "/").find((i) => pathname.startsWith(i.href));
  const code = item && MODULES[item.id];
  return item && code ? { module: code, label: item.label, niveau: u.droits?.[code] ?? 0, consultation: CONSULTATION.includes(code) } : null;
}

export function titrePour(pathname: string): string {
  const item = Object.values(ITEMS).filter((i) => i.href !== "/").find((i) => pathname.startsWith(i.href));
  return item?.label ?? "Tableau de bord";
}
