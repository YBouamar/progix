import { POST_TENSION, type ActiviteResume } from "@/lib/activites";

export type NavItem = { id: string; label: string; href: string; icon: string; pret?: boolean };

const ITEMS: Record<string, NavItem> = {
  tdb: { id: "tdb", label: "Tableau de bord", href: "/", icon: "M3 3h8v10H3zM13 3h8v6h-8zM13 11h8v10h-8zM3 15h8v6H3z", pret: true },
  // Mes tâches (décidé le 2026-12-24) : ouvert à toute personne connectée, sans droit à cocher.
  taches: { id: "taches", label: "Mes tâches", href: "/taches", pret: true, icon: "M4 6l1.5 1.5L8 5M4 12l1.5 1.5L8 11M4 18l1.5 1.5L8 17M12 6h8M12 12h8M12 18h8" },
  // Messagerie entre utilisateurs (décidée le 2026-12-24) : ouverte à toute personne connectée. Le chat d'un projet reste dans sa fiche.
  messagerie: { id: "messagerie", label: "Messagerie", href: "/messagerie", pret: true, icon: "M21 11.5a8.4 8.4 0 0 1-9 8.4 9.6 9.6 0 0 1-3.9-.8L3 21l1.9-4.6A8 8 0 0 1 3 11.5 8.4 8.4 0 0 1 12 3a8.4 8.4 0 0 1 9 8.5zM8 10.5h8M8 14h5" },
  projets: { id: "projets", label: "Tous les projets", href: "/projets", pret: true, icon: "M3 7l9-4 9 4-9 4-9-4zM3 12l9 4 9-4M3 17l9 4 9-4" },
  planning: { id: "planning", label: "Planning", href: "/planning", pret: true, icon: "M4 5h16v16H4zM4 10h16M8 3v4M16 3v4M8 14h3M8 17h6" },
  devis: { id: "devis", label: "Devis", href: "/devis", pret: true, icon: "M6 2h9l5 5v15H6zM14 2v6h6M9 13h6M9 17h6" },
  clients: { id: "clients", label: "Clients et partenaires", href: "/clients", pret: true, icon: "M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM22 21v-2a4 4 0 0 0-3-3.9M16 3.1a4 4 0 0 1 0 7.8" },
  livraisons: { id: "livraisons", label: "Livraisons", href: "/livraisons", pret: true, icon: "M1 5h14v11H1zM15 9h4l4 4v3h-8zM5.5 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM18.5 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4z" },
  facturation: { id: "facturation", label: "Facturation", href: "/facturation", pret: true, icon: "M5 2h14v20l-3-2-2 2-2-2-2 2-2-2-3 2zM9 8h6M9 12h6" },
  tresorerie: { id: "tresorerie", label: "Trésorerie", href: "/tresorerie", pret: true, icon: "M2 6h20v12H2zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z" },
  etude: { id: "etude", label: "Études de devis", href: "/etudes", pret: true, icon: "M3 17l10-10 4 4L7 21H3zM14 6l2-2 4 4-2 2M9 11l4 4" },
  execution: { id: "execution", label: "Plans d'exécution", href: "/execution", pret: true, icon: "M4 4h12l4 4v12H4zM16 4v4h4M8 13h8M8 17h5M8 9h3" },
  interventions: { id: "interventions", label: "Interventions", href: "/interventions", pret: true, icon: "M14.7 6.3a4 4 0 0 0-5.4 5.4L3 18l3 3 6.3-6.3a4 4 0 0 0 5.4-5.4l-2.5 2.5-2.4-.6-.6-2.4z" },
  chantier: { id: "chantier", label: "Chantier post-tension", href: "/chantier", pret: true, icon: "M3 21h18M5 21V9l7-5 7 5v12M9 21v-6h6v6M9 11h.01M15 11h.01" },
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
  // Activité commerciale (intégration d'Accroch', lot 0) : les pages absentes affichent « Écran en cours de développement » jusqu'à leur lot.
  cTableau: { id: "cTableau", label: "Synthèse commerciale", href: "/commercial", pret: true, icon: "M3 3v18h18M7 14l3-3 3 3 5-6" },
  cProspects: { id: "cProspects", label: "Prospects", href: "/commercial/prospects", pret: true, icon: "M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4 21v-1a6 6 0 0 1 9-5.2M19 15v6M16 18h6" },
  cAffaires: { id: "cAffaires", label: "Affaires", href: "/commercial/affaires", pret: true, icon: "M3 7h18v13H3zM8 7V4h8v3M3 12h18" },
  // Demandes de devis (décidées le 2026-12-14) : créées côté Commercial, décidées par le chef de projet (même page, rangée aussi sous Projets).
  demandesDevis: { id: "demandesDevis", label: "Demandes de devis", href: "/demandes-devis", pret: true, icon: "M6 2h9l5 5v15H6zM14 2v6h6M12 11v6M9 14h6" },
  cCarnet: { id: "cCarnet", label: "Carnet de commandes", href: "/commercial/carnet", pret: true, icon: "M4 4h16v16H4zM4 9h16M9 4v16" },
  cClients: { id: "cClients", label: "Portefeuille clients", href: "/commercial/clients", pret: true, icon: "M3 7h18v12H3zM8 7V5h8v2M3 12h18M12 11v2" },
  cReclamations: { id: "cReclamations", label: "Réclamations", href: "/commercial/reclamations", pret: true, icon: "M12 9v4M12 17h.01M10.3 3.9L2 18a2 2 0 0 0 1.7 3h16.6a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z" },
  cRecouvrement: { id: "cRecouvrement", label: "Recouvrement", href: "/commercial/recouvrement", pret: true, icon: "M12 2v20M17 5H9.5a3.5 3.5 0 0 0 0 7h5a3.5 3.5 0 0 1 0 7H6" },
  cValidations: { id: "cValidations", label: "Validations", href: "/commercial/validations", pret: true, icon: "M9 11l3 3 8-8M20 12v7a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h9" },
  cObjectifs: { id: "cObjectifs", label: "Objectifs", href: "/commercial/objectifs", pret: true, icon: "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20zM12 18a6 6 0 1 0 0-12 6 6 0 0 0 0 12zM12 14a2 2 0 1 0 0-4 2 2 0 0 0 0 4z" },
  cCa: { id: "cCa", label: "CA commercial", href: "/commercial/chiffre-affaires", pret: true, icon: "M3 3v18h18M8 17V12M13 17V8M18 17V5" },
  cParametres: { id: "cParametres", label: "Paramètres commerciaux", href: "/commercial/parametres", pret: true, icon: "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-2.9 1.2V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-2.9-1.2l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1A1.7 1.7 0 0 0 3 15H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.2-2.9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1A1.7 1.7 0 0 0 9 4.6V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 2.9 1.2l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1A1.7 1.7 0 0 0 19.4 9H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z" },
  // Synthèse (décidée le 2026-12-17) : états de consultation et d'impression, droit « synthese » (directeur, chef de projet, responsable administratif).
  synthese: { id: "synthese", label: "États de synthèse", href: "/synthese", pret: true, icon: "M4 19h16M6 16V9M11 16V5M16 16v-5M20 5l-4 4-3-2-4 4" },
  param: { id: "param", label: "Paramétrage", href: "/parametrage", pret: true, icon: "M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M16 4v4M10 10v4M18 16v4" },
};

/** Pages proposées comme page d'arrivée d'une fonction (écran « Fonctions et droits »). */
export const pagesArrivee = () => Object.values(ITEMS).map((i) => ({ href: i.href, label: i.id === "tdb" ? "Tableau de bord (accueil)" : i.label }));

/** Module d'habilitation de chaque entrée du menu. Le tableau de bord, « Mes tâches » et la Messagerie n'en dépendent pas. */
const MODULES: Record<string, string> = {
  projets: "projets", planning: "planning", interventions: "interventions", devis: "devis", clients: "clients", livraisons: "livraisons", facturation: "facturation", tresorerie: "tresorerie",
  etude: "etude", execution: "execution", chantier: "chantier", logistique: "logistique", repIng: "repartition_ingenieurs", perfDes: "performance_dessinateurs", perfIng: "performance_ingenieurs",
  niveaux: "niveaux", param: "parametrage",
  vDevis: "negoce_devis", vLivraisons: "negoce_livraisons", vFactures: "negoce_factures", vGroupes: "negoce_groupes",
  aArticles: "negoce_articles", aFournisseurs: "negoce_fournisseurs", aCommandes: "negoce_achats", aStock: "negoce_stock",
  pProduction: "production_declarations",
  demandesDevis: "com_demandes_devis",
  cTableau: "com_tableau", cProspects: "com_prospects", cAffaires: "com_affaires", cCarnet: "com_carnet", cClients: "com_tiers", cReclamations: "com_reclamations",
  cRecouvrement: "com_recouvrement", cValidations: "com_tiers", cObjectifs: "com_objectifs", cCa: "com_ca", cParametres: "com_parametres",
  synthese: "synthese",
};

/** Écrans qui réunissent plusieurs fonctionnalités : le niveau de la page est le plus haut d'entre elles (pas de bandeau « lecture seule » pour qui écrit sur l'une). */
const AUSSI: Record<string, string[]> = { pProduction: ["production_essais", "production_types_essais", "production_lignes"] };

/**
 * Autres fonctionnalités qui ouvrent aussi une entrée du menu : la page Interventions reste ouverte à qui consulte les projets,
 * et s'ouvre au responsable des chantiers par son droit propre (décidé le 2026-12-13).
 */
const OU: Record<string, string[]> = {
  interventions: ["projets"],
  // Activité commerciale : les validations s'ouvrent à qui traite une étape d'un circuit ; les affaires aux ingénieurs (celles qu'ils étudient,
  // filtrées par le serveur) ; les réclamations à la Qualité. Le responsable désigné d'une réclamation y arrive par l'avis reçu.
  cValidations: ["com_ouverture_validation", "com_ouverture_revue", "com_ouverture_saisie", "com_plafond_avis", "com_plafond_decision"],
  cAffaires: ["etude"],
  cReclamations: ["com_reclamations_qualite"],
  // Qui décide des demandes de devis (chef de projet, direction) ouvre la liste sans les créer.
  demandesDevis: ["demandes_devis_decision"],
};

/**
 * Entrées rangées dans un espace seulement pour certains droits : la liste des demandes de devis apparaît sous Projets pour qui les décide,
 * sous Commercial pour qui les crée ou les suit.
 */
const RESTREINTS: Record<string, Record<string, string[]>> = {
  projets: { demandesDevis: ["demandes_devis_decision"] },
  commercial: { demandesDevis: ["com_demandes_devis"] },
};

/** Modules de consultation : ils n'ont pas de niveau « écriture ». */
const CONSULTATION = ["tresorerie", "performance_dessinateurs", "performance_ingenieurs", "interventions", "com_tableau", "com_recouvrement", "synthese"];

type Droits = { droits?: Record<string, number> };

export type Espace = { id: string; label: string; icon: string; groupes: { titre: string; items: NavItem[] }[] };

/**
 * Espaces de travail : la barre marine n'affiche qu'eux, la barre blanche affiche les pages de l'espace ouvert (un groupe titré y devient un sous-menu).
 * Un nouveau module se range dans un espace existant, la barre ne s'allonge pas.
 */
const ESPACES: { id: string; label: string; icon: string; groupes: { titre: string; ids: string[] }[] }[] = [
  { id: "accueil", label: "Accueil", icon: ITEMS.tdb.icon, groupes: [{ titre: "", ids: ["tdb", "taches", "messagerie"] }] },
  // Les interventions des services se lisent par activité (décidé le 2026-12-14) : inspection sous Technique, travaux sous Chantier.
  { id: "projets", label: "Projets", icon: ITEMS.projets.icon, groupes: [{ titre: "", ids: ["projets", "planning", "demandesDevis"] }] },
  {
    id: "commercial", label: "Commercial", icon: ITEMS.devis.icon,
    groupes: [
      { titre: "", ids: ["devis", "clients"] },
      { titre: "Activité commerciale", ids: ["cTableau", "cProspects", "cAffaires", "demandesDevis", "cCarnet"] },
      { titre: "Suivi des clients", ids: ["cClients", "cReclamations", "cRecouvrement", "cValidations"] },
      { titre: "Pilotage commercial", ids: ["cObjectifs", "cCa", "cParametres"] },
    ],
  },
  { id: "technique", label: "Technique", icon: ITEMS.etude.icon, groupes: [{ titre: "Ingénieurs", ids: ["etude"] }, { titre: "Dessinateurs", ids: ["execution"] }, { titre: "", ids: ["niveaux"] }] },
  { id: "chantier", label: "Chantier", icon: ITEMS.chantier.icon, groupes: [{ titre: "", ids: ["chantier"] }] },
  { id: "logistique", label: "Logistique", icon: ITEMS.logistique.icon, groupes: [{ titre: "", ids: ["logistique", "livraisons"] }] },
  { id: "finance", label: "Finance", icon: ITEMS.tresorerie.icon, groupes: [{ titre: "", ids: ["facturation", "tresorerie"] }] },
  {
    id: "negoce", label: "Négoce", icon: ITEMS.aCommandes.icon,
    groupes: [{ titre: "Ventes directes", ids: ["vDevis", "vLivraisons", "vFactures", "vGroupes"] }, { titre: "Achats et stock", ids: ["aArticles", "aFournisseurs", "aCommandes", "aStock"] }, { titre: "Usine", ids: ["pProduction"] }],
  },
  { id: "pilotage", label: "Pilotage", icon: ITEMS.perfDes.icon, groupes: [{ titre: "", ids: ["perfDes", "perfIng", "repIng"] }] },
  // Synthèse : une seule entrée, la page d'accueil range les états par thème.
  { id: "synthese", label: "Synthèse", icon: ITEMS.synthese.icon, groupes: [{ titre: "", ids: ["synthese"] }] },
];

/** Les réglages ne sont pas un espace de la barre : ils s'ouvrent par leur bouton, à droite de la barre marine. */
export const REGLAGES = ITEMS.param;

/** Une entrée apparaît dès que la fonction de la personne a au moins la lecture sur son module. */
const visible = (u: Droits, id: string) => !MODULES[id] || [MODULES[id], ...(OU[id] ?? [])].some((c) => (u.droits?.[c] ?? 0) >= 1);

/**
 * Activités rangées sous Technique (décidé le 2026-12-14) : les études et inspections ne sont pas des travaux de réalisation.
 * Seule l'inspection l'est aujourd'hui ; le paramétrage des activités n'a pas d'option pour le régler.
 */
const ACTIVITES_TECHNIQUE = ["inspection"];

/** Entrée du menu propre à une activité : son module d'habilitation, les autres droits qui l'ouvrent et son espace. */
type ItemActivite = NavItem & { activite: string; module: string; ou: string[]; espace: "chantier" | "technique" };

/**
 * Une page par activité de réalisation (décidé le 2026-12-14) : la post-tension garde « /chantier » (suivi des dalles en 11 étapes) ;
 * une activité de service ouvre ses interventions (`/interventions/{code}`, mêmes droits que la page Interventions), une autre activité
 * ses zones à poser (`/chantier/{code}`, droit Chantier). Les activités viennent du paramétrage ; une activité désactivée n'a plus d'entrée.
 */
export function itemsActivites(activites: ActiviteResume[]): ItemActivite[] {
  return activites.filter((a) => a.actif && !a.postTension && a.code !== POST_TENSION).map((a) => {
    const service = !!a.prestation;
    const technique = ACTIVITES_TECHNIQUE.includes(a.code);
    return {
      id: `activite:${a.code}`, label: a.libelle, activite: a.code, pret: true,
      href: service ? `/interventions/${a.code}` : `/chantier/${a.code}`,
      icon: technique ? ITEMS.interventions.icon : ITEMS.chantier.icon,
      module: service ? MODULES.interventions : MODULES.chantier,
      ou: service ? OU.interventions : [],
      espace: technique ? "technique" : "chantier",
    };
  });
}

/** Une entrée restreinte dans un espace n'y apparaît qu'avec l'un des droits nommés (voir RESTREINTS). */
const visibleDans = (u: Droits, espace: string, id: string) => !RESTREINTS[espace]?.[id] || RESTREINTS[espace][id].some((c) => (u.droits?.[c] ?? 0) >= 1);

const visibleActivite = (u: Droits, i: ItemActivite) => [i.module, ...i.ou].some((c) => (u.droits?.[c] ?? 0) >= 1);

/** Libellés courts dans le menu de l'espace (le titre complet sert ailleurs : recherche, page d'arrivée, barre du bas). */
const COURTS: Record<string, string> = { chantier: "Post-tension" };

/** Espaces de la personne, avec leurs pages visibles ; un espace sans page visible disparaît. Les activités ajoutent leurs pages. */
export function espacesPour(u: Droits, activites: ActiviteResume[] = []): Espace[] {
  const parActivite = itemsActivites(activites).filter((i) => visibleActivite(u, i));
  return ESPACES.map((e) => ({
    id: e.id, label: e.label, icon: e.icon,
    groupes: [
      ...e.groupes.map((g) => ({ titre: g.titre, items: g.ids.filter((i) => visible(u, i) && visibleDans(u, e.id, i)).map((i) => (COURTS[i] ? { ...ITEMS[i], label: COURTS[i] } : ITEMS[i])) })),
      ...(e.id === "chantier" || e.id === "technique" ? [{ titre: "", items: parActivite.filter((i) => i.espace === e.id) as NavItem[] }] : []),
    ].filter((g) => g.items.length > 0),
  })).filter((e) => e.groupes.length > 0);
}

export const pagesEspace = (e: Espace) => e.groupes.flatMap((g) => g.items);

/** La page ouverte appartient à la page du menu dont l'adresse est la plus longue à la précéder. */
export function itemPour(pathname: string, activites: ActiviteResume[] = []): NavItem | undefined {
  return [...Object.values(ITEMS), ...itemsActivites(activites)].filter((i) => (i.href === "/" ? pathname === "/" : pathname === i.href || pathname.startsWith(`${i.href}/`)))
    .sort((a, b) => b.href.length - a.href.length)[0];
}

/** Espace de la page ouverte, parmi ceux de la personne. Une fiche de projet appartient à l'espace Projets. */
export function espaceCourant(espaces: Espace[], pathname: string, activites: ActiviteResume[] = []): Espace | undefined {
  const item = itemPour(pathname, activites);
  return espaces.find((e) => pagesEspace(e).some((m) => m.id === item?.id));
}

const RACCOURCIS_PAR_DEFAUT = ["projets", "chantier", "devis", "facturation", "etude", "logistique"];

/**
 * Barre du bas sur téléphone : l'accueil, les deux premières entrées utiles à la fonction parmi celles qu'elle voit, puis « Mes tâches » ;
 * le reste du menu s'ouvre par « Plus ».
 */
export function raccourcisPour(u: Droits & { pageArrivee?: string | null; seulementAffectations?: boolean }): NavItem[] {
  // La page d'arrivée de la fonction d'abord, puis les pages les plus courantes.
  const arrivee = u.pageArrivee ? itemPour(u.pageArrivee)?.id : undefined;
  // Ingénieur ou commercial : le planning porte ses demandes et leurs dates d'envoi.
  const voulus = [...(arrivee ? [arrivee] : []), ...(u.seulementAffectations ? ["planning"] : []), ...RACCOURCIS_PAR_DEFAUT, ...Object.keys(ITEMS)];
  const ids = [...new Set(voulus)].filter((i) => i !== "tdb" && i !== "param" && i !== "taches" && i !== "messagerie" && visible(u, i)).slice(0, 2);
  return [ITEMS.tdb, ...ids.map((i) => ITEMS[i]), ITEMS.taches];
}

/** Page d'arrivée après la connexion : celle réglée sur la fonction, si la personne la voit ; sinon le tableau de bord. */
export function arriveePour(u: Droits & { pageArrivee?: string | null }): string {
  const item = u.pageArrivee ? itemPour(u.pageArrivee) : undefined;
  return item && visible(u, item.id) ? item.href : "/";
}

export function menuPour(u: Droits): NavItem[] {
  return Object.keys(ITEMS).filter((i) => visible(u, i)).map((i) => ITEMS[i]);
}

/**
 * Pages dont l'accès est jugé par l'API, sans garde d'écran : la fiche commerciale (droit sur les fiches ou les prospects, pas la synthèse) et
 * les réclamations, que le responsable désigné ouvre sans droit commercial (D17) ; l'écran affiche le refus ou l'absence renvoyés par l'API.
 */
const ACCES_PAR_API = [/^\/commercial\/fiches\/[^/]+$/, /^\/commercial\/reclamations(\/(?!nouvelle$)[^/]+)?$/];

/**
 * Accès de la personne à la page ouverte : son module, son niveau, et si ce module connaît l'écriture.
 * Une page d'activité (`/chantier/{code}`, `/interventions/{code}`) a les droits de la page qui la précède, même avant la lecture des activités.
 */
export function accesPage(u: Droits, pathname: string, activites: ActiviteResume[] = []): { module: string; label: string; niveau: number; consultation: boolean } | null {
  if (ACCES_PAR_API.some((r) => r.test(pathname))) return null;
  const item = itemPour(pathname, activites);
  const parActivite = item && "module" in item ? (item as ItemActivite) : undefined;
  const code = parActivite?.module ?? (item && item.href !== "/" ? MODULES[item.id] : undefined);
  if (!item || !code) return null;
  const niveau = Math.max(u.droits?.[code] ?? 0, ...(parActivite?.ou ?? OU[item.id] ?? []).map((c) => u.droits?.[c] ?? 0),
    ...(AUSSI[item.id] ?? []).map((c) => Math.min(u.droits?.[code] ?? 0, 1) * (u.droits?.[c] ?? 0)));
  return { module: code, label: item.label, niveau, consultation: CONSULTATION.includes(code) };
}

export function titrePour(pathname: string, activites: ActiviteResume[] = []): string {
  if (/^\/projets\/[^/]+$/.test(pathname) && pathname !== "/projets/nouveau") return "Projet";
  return itemPour(pathname, activites)?.label ?? "Tableau de bord";
}

/** Accès aux ventes directes : au moins une des entrées du menu « Ventes directes » qui portent des documents (devis et commandes, livraisons, factures). Sert à l'onglet de la fiche projet. */
export const accesVentesDirectes = (u: Droits) => ["vDevis", "vLivraisons", "vFactures"].some((i) => visible(u, i));
