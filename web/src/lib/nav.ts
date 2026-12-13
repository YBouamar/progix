export type NavItem = { id: string; label: string; href: string; icon: string; pret?: boolean };

const ITEMS: Record<string, NavItem> = {
  tdb: { id: "tdb", label: "Tableau de bord", href: "/", icon: "M3 3h8v10H3zM13 3h8v6h-8zM13 11h8v10h-8zM3 15h8v6H3z", pret: true },
  projets: { id: "projets", label: "Tous les projets", href: "/projets", pret: true, icon: "M3 7l9-4 9 4-9 4-9-4zM3 12l9 4 9-4M3 17l9 4 9-4" },
  devis: { id: "devis", label: "Devis", href: "/devis", pret: true, icon: "M6 2h9l5 5v15H6zM14 2v6h6M9 13h6M9 17h6" },
  clients: { id: "clients", label: "Clients et partenaires", href: "/clients", pret: true, icon: "M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM22 21v-2a4 4 0 0 0-3-3.9M16 3.1a4 4 0 0 1 0 7.8" },
  livraisons: { id: "livraisons", label: "Livraisons", href: "/livraisons", pret: true, icon: "M1 5h14v11H1zM15 9h4l4 4v3h-8zM5.5 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM18.5 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4z" },
  facturation: { id: "facturation", label: "Facturation", href: "/facturation", pret: true, icon: "M5 2h14v20l-3-2-2 2-2-2-2 2-2-2-3 2zM9 8h6M9 12h6" },
  tresorerie: { id: "tresorerie", label: "Trésorerie", href: "/tresorerie", pret: true, icon: "M2 6h20v12H2zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z" },
  etude: { id: "etude", label: "Études de devis", href: "/etudes", pret: true, icon: "M3 17l10-10 4 4L7 21H3zM14 6l2-2 4 4-2 2M9 11l4 4" },
  execution: { id: "execution", label: "Plans d'exécution", href: "/execution", pret: true, icon: "M4 4h12l4 4v12H4zM16 4v4h4M8 13h8M8 17h5M8 9h3" },
  interventions: { id: "interventions", label: "Interventions", href: "/interventions", pret: true, icon: "M14.7 6.3a4 4 0 0 0-5.4 5.4L3 18l3 3 6.3-6.3a4 4 0 0 0 5.4-5.4l-2.5 2.5-2.4-.6-.6-2.4z" },
  chantier: { id: "chantier", label: "Mes chantiers", href: "/chantier", pret: true, icon: "M3 21h18M5 21V9l7-5 7 5v12M9 21v-6h6v6M9 11h.01M15 11h.01" },
  logistique: { id: "logistique", label: "Commandes usine", href: "/logistique", pret: true, icon: "M21 8l-9-5-9 5v8l9 5 9-5zM3 8l9 5 9-5M12 13v8" },
  repIng: { id: "repIng", label: "Charge des ingénieurs", href: "/repartition/ingenieurs", pret: true, icon: "M4 4h4v16H4zM10 4h4v10h-4zM16 4h4v13h-4z" },
  perfDes: { id: "perfDes", label: "Performance des dessinateurs", href: "/performance/dessinateurs", pret: true, icon: "M3 3v18h18M7 15l4-5 3 3 5-7" },
  perfIng: { id: "perfIng", label: "Performance des ingénieurs", href: "/performance/ingenieurs", pret: true, icon: "M3 3v18h18M8 17V11M13 17V7M18 17v-4" },
  niveaux: { id: "niveaux", label: "Niveaux des dalles", href: "/niveaux", pret: true, icon: "M4 20h16M4 15h16M4 10h16M4 5h16" },
  vDevis: { id: "vDevis", label: "Devis et commandes", href: "/ventes-directes/devis", pret: true, icon: "M6 2h9l5 5v15H6zM14 2v6h6M9 13h6M9 17h6" },
  vLivraisons: { id: "vLivraisons", label: "Bons de livraison", href: "/ventes-directes/livraisons", pret: true, icon: "M1 5h14v11H1zM15 9h4l4 4v3h-8zM5.5 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM18.5 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4z" },
  vFactures: { id: "vFactures", label: "Factures et avoirs", href: "/ventes-directes/factures", pret: true, icon: "M5 2h14v20l-3-2-2 2-2-2-2 2-2-2-3 2zM9 8h6M9 12h6" },
  vGroupes: { id: "vGroupes", label: "Groupes de clients", href: "/ventes-directes/groupes", pret: true, icon: "M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM17 11l2 2 4-4" },
  aArticles: { id: "aArticles", label: "Articles et prix", href: "/achats-stock/articles", pret: true, icon: "M20.6 13.4l-7.2 7.2a2 2 0 0 1-2.8 0L3 13V3h10l7.6 7.6a2 2 0 0 1 0 2.8zM7.5 7.5h.01" },
  aFournisseurs: { id: "aFournisseurs", label: "Fournisseurs", href: "/achats-stock/fournisseurs", pret: true, icon: "M3 21h18M5 21V7l8-4v18M19 21V11l-6-4M9 9v.01M9 13v.01M9 17v.01" },
  aCommandes: { id: "aCommandes", label: "Commandes d'achat", href: "/achats-stock/commandes", pret: true, icon: "M6 2L3 6v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V6l-3-4zM3 6h18M16 10a4 4 0 0 1-8 0" },
  aStock: { id: "aStock", label: "Stock", href: "/achats-stock/stock", pret: true, icon: "M21 8l-9-5-9 5v8l9 5 9-5zM3 8l9 5 9-5M12 13v8" },
  pProduction: { id: "pProduction", label: "Production de l'usine", href: "/production", pret: true, icon: "M2 20h20M4 20V10l5 3V10l5 3V6l6 4v10M8 16h.01M12 16h.01M16 16h.01" },
  param: { id: "param", label: "Paramétrage", href: "/parametrage", pret: true, icon: "M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M16 4v4M10 10v4M18 16v4" },
};

/** Pages proposées comme page d'arrivée d'une fonction (écran « Fonctions et droits »). */
export const pagesArrivee = () => Object.values(ITEMS).map((i) => ({ href: i.href, label: i.id === "tdb" ? "Tableau de bord (accueil)" : i.label }));

/** Module d'habilitation de chaque entrée du menu. Le tableau de bord n'en dépend pas. */
const MODULES: Record<string, string> = {
  projets: "projets", interventions: "interventions", devis: "devis", clients: "clients", livraisons: "livraisons", facturation: "facturation", tresorerie: "tresorerie",
  etude: "etude", execution: "execution", chantier: "chantier", logistique: "logistique", repIng: "repartition_ingenieurs", perfDes: "performance_dessinateurs", perfIng: "performance_ingenieurs",
  niveaux: "niveaux", param: "parametrage",
  vDevis: "negoce_devis", vLivraisons: "negoce_livraisons", vFactures: "negoce_factures", vGroupes: "negoce_groupes",
  aArticles: "negoce_articles", aFournisseurs: "negoce_fournisseurs", aCommandes: "negoce_achats", aStock: "negoce_stock",
  pProduction: "production_declarations",
};

/** Écrans qui réunissent plusieurs fonctionnalités : le niveau de la page est le plus haut d'entre elles (pas de bandeau « lecture seule » pour qui écrit sur l'une). */
const AUSSI: Record<string, string[]> = { pProduction: ["production_essais", "production_types_essais", "production_lignes"] };

/**
 * Autres fonctionnalités qui ouvrent aussi une entrée du menu : la page Interventions reste ouverte à qui consulte les projets,
 * et s'ouvre au responsable des chantiers par son droit propre (décidé le 2026-12-13).
 */
const OU: Record<string, string[]> = { interventions: ["projets"] };

/** Modules de consultation : ils n'ont pas de niveau « écriture ». */
const CONSULTATION = ["tresorerie", "performance_dessinateurs", "performance_ingenieurs", "interventions"];

type Droits = { droits?: Record<string, number> };

export type Espace = { id: string; label: string; icon: string; groupes: { titre: string; items: NavItem[] }[] };

/**
 * Espaces de travail : la barre de gauche n'affiche qu'eux, le panneau voisin affiche les pages de l'espace ouvert.
 * Un nouveau module se range dans un espace existant, la barre ne s'allonge pas.
 */
const ESPACES: { id: string; label: string; icon: string; groupes: { titre: string; ids: string[] }[] }[] = [
  { id: "accueil", label: "Accueil", icon: ITEMS.tdb.icon, groupes: [{ titre: "", ids: ["tdb"] }] },
  { id: "projets", label: "Projets", icon: ITEMS.projets.icon, groupes: [{ titre: "", ids: ["projets", "interventions"] }] },
  { id: "commercial", label: "Commercial", icon: ITEMS.devis.icon, groupes: [{ titre: "", ids: ["devis", "clients"] }] },
  { id: "technique", label: "Technique", icon: ITEMS.etude.icon, groupes: [{ titre: "Ingénieurs", ids: ["etude"] }, { titre: "Dessinateurs", ids: ["execution"] }, { titre: "", ids: ["niveaux"] }] },
  { id: "chantier", label: "Chantier", icon: ITEMS.chantier.icon, groupes: [{ titre: "", ids: ["chantier"] }] },
  { id: "logistique", label: "Logistique", icon: ITEMS.logistique.icon, groupes: [{ titre: "", ids: ["logistique", "livraisons"] }] },
  { id: "finance", label: "Finance", icon: ITEMS.tresorerie.icon, groupes: [{ titre: "", ids: ["facturation", "tresorerie"] }] },
  {
    id: "negoce", label: "Négoce", icon: ITEMS.aCommandes.icon,
    groupes: [{ titre: "Ventes directes", ids: ["vDevis", "vLivraisons", "vFactures", "vGroupes"] }, { titre: "Achats et stock", ids: ["aArticles", "aFournisseurs", "aCommandes", "aStock"] }, { titre: "Usine", ids: ["pProduction"] }],
  },
  { id: "pilotage", label: "Pilotage", icon: ITEMS.perfDes.icon, groupes: [{ titre: "", ids: ["perfDes", "perfIng", "repIng"] }] },
];

/** Les réglages ne sont pas un espace de la barre : ils s'ouvrent par le bouton du bas. */
export const REGLAGES = ITEMS.param;

/** Une entrée apparaît dès que la fonction de la personne a au moins la lecture sur son module. */
const visible = (u: Droits, id: string) => !MODULES[id] || [MODULES[id], ...(OU[id] ?? [])].some((c) => (u.droits?.[c] ?? 0) >= 1);

/** Espaces de la personne, avec leurs pages visibles ; un espace sans page visible disparaît. */
export function espacesPour(u: Droits): Espace[] {
  return ESPACES.map((e) => ({
    id: e.id, label: e.label, icon: e.icon,
    groupes: e.groupes.map((g) => ({ titre: g.titre, items: g.ids.filter((i) => visible(u, i)).map((i) => ITEMS[i]) })).filter((g) => g.items.length > 0),
  })).filter((e) => e.groupes.length > 0);
}

export const pagesEspace = (e: Espace) => e.groupes.flatMap((g) => g.items);

/** La page ouverte appartient à la page du menu dont l'adresse est la plus longue à la précéder. */
export function itemPour(pathname: string): NavItem | undefined {
  return Object.values(ITEMS).filter((i) => (i.href === "/" ? pathname === "/" : pathname === i.href || pathname.startsWith(`${i.href}/`)))
    .sort((a, b) => b.href.length - a.href.length)[0];
}

/** Espace de la page ouverte, parmi ceux de la personne. Une fiche de projet appartient à l'espace Projets. */
export function espaceCourant(espaces: Espace[], pathname: string): Espace | undefined {
  const item = itemPour(pathname);
  return espaces.find((e) => pagesEspace(e).some((m) => m.id === item?.id));
}

const RACCOURCIS_PAR_DEFAUT = ["projets", "chantier", "devis", "facturation", "etude", "logistique"];

/**
 * Barre du bas sur téléphone : l'accueil puis trois entrées utiles à la fonction, parmi celles qu'elle voit ;
 * le reste du menu s'ouvre par « Plus ».
 */
export function raccourcisPour(u: Droits & { pageArrivee?: string | null }): NavItem[] {
  // La page d'arrivée de la fonction d'abord, puis les pages les plus courantes.
  const arrivee = u.pageArrivee ? itemPour(u.pageArrivee)?.id : undefined;
  const voulus = [...(arrivee ? [arrivee] : []), ...RACCOURCIS_PAR_DEFAUT, ...Object.keys(ITEMS)];
  const ids = [...new Set(voulus)].filter((i) => i !== "tdb" && i !== "param" && visible(u, i)).slice(0, 3);
  return [ITEMS.tdb, ...ids.map((i) => ITEMS[i])];
}

/** Page d'arrivée après la connexion : celle réglée sur la fonction, si la personne la voit ; sinon le tableau de bord. */
export function arriveePour(u: Droits & { pageArrivee?: string | null }): string {
  const item = u.pageArrivee ? itemPour(u.pageArrivee) : undefined;
  return item && visible(u, item.id) ? item.href : "/";
}

export function menuPour(u: Droits): NavItem[] {
  return Object.keys(ITEMS).filter((i) => visible(u, i)).map((i) => ITEMS[i]);
}

/** Accès de la personne à la page ouverte : son module, son niveau, et si ce module connaît l'écriture. */
export function accesPage(u: Droits, pathname: string): { module: string; label: string; niveau: number; consultation: boolean } | null {
  const item = itemPour(pathname);
  const code = item && item.href !== "/" ? MODULES[item.id] : undefined;
  if (!item || !code) return null;
  const niveau = Math.max(u.droits?.[code] ?? 0, ...(OU[item.id] ?? []).map((c) => u.droits?.[c] ?? 0),
    ...(AUSSI[item.id] ?? []).map((c) => Math.min(u.droits?.[code] ?? 0, 1) * (u.droits?.[c] ?? 0)));
  return { module: code, label: item.label, niveau, consultation: CONSULTATION.includes(code) };
}

export function titrePour(pathname: string): string {
  if (/^\/projets\/[^/]+$/.test(pathname) && pathname !== "/projets/nouveau") return "Projet";
  return itemPour(pathname)?.label ?? "Tableau de bord";
}

/** Accès aux ventes directes : au moins une des entrées du menu « Ventes directes » qui portent des documents (devis et commandes, livraisons, factures). Sert à l'onglet de la fiche projet. */
export const accesVentesDirectes = (u: Droits) => ["vDevis", "vLivraisons", "vFactures"].some((i) => visible(u, i));
