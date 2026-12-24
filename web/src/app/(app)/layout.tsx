"use client";

import { useCallback, useEffect, useState } from "react";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import * as Dialog from "@radix-ui/react-dialog";
import { ChevronDown, ChevronLeft, LogOut, Menu as IconeMenu, Search, X } from "lucide-react";
import { api } from "@/lib/api";
import { useAuth, type User } from "@/lib/auth";
import type { ActiviteResume } from "@/lib/activites";
import { accesPage, espaceCourant, espacesPour, itemPour, pagesEspace, raccourcisPour, REGLAGES, titrePour, type Espace, type NavItem } from "@/lib/nav";
import { useDeroulant } from "@/lib/deroulant";
import { ProjetCourantProvider, sectionsProjet, useProjetCourant } from "@/lib/sections-projet";
import { cn } from "@/lib/utils";
import { MenuCompte, MonCompte } from "@/components/mon-compte";
import { Recherche } from "@/components/recherche";
import { Notifications } from "@/components/notifications";
import { messagerieSeule, TempsReel, useActualisation } from "@/lib/temps-reel";
import { EtiquettesTableaux } from "@/lib/tableaux-cartes";
import { ThemesEntiteProvider } from "@/lib/themes-entite";

/** Une fiche de projet : son sommaire remplace les pages de l'espace dans la barre blanche. */
const estFicheProjet = (pathname: string) => /^\/projets\/[^/]+$/.test(pathname) && pathname !== "/projets/nouveau";

/** Bouton d'espace de la barre marine, et bouton de réglages : l'espace courant sur fond clair. */
const CLASSE_ESPACE = "relative flex h-[38px] items-center gap-1.5 rounded-lg px-3 text-[14px] text-white transition-colors";
/** Lien ou groupe de la barre blanche : la page courante et son groupe sur fond gris, texte marine, soulignés de marine. */
const classeEntree = (courant: boolean) => cn("flex h-9 items-center gap-1.5 whitespace-nowrap rounded-lg px-3 text-[14px] transition-colors",
  courant ? "bg-neutre-fond font-semibold text-marine shadow-[inset_0_-2px_0_var(--color-marine)]" : "font-medium text-neutre-texte hover:bg-neutre-fond hover:text-texte");

function Icone({ d, taille = 20, epais = 1.8 }: { d: string; taille?: number; epais?: number }) {
  return (
    <svg width={taille} height={taille} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={epais} strokeLinecap="round" strokeLinejoin="round" aria-hidden className="shrink-0">
      <path d={d} />
    </svg>
  );
}

/** Ce que compte la pastille d'une entrée du menu. */
const quoi = (id: string) => (id === "messagerie" ? "non lus" : "à traiter");

function Pastille({ nb, id = "", className }: { nb: number; /** Entrée du menu, pour dire ce qui est compté. */ id?: string; className?: string }) {
  if (!nb) return null;
  return (
    <span title={`${nb} ${quoi(id)}`} className={cn("rounded-full bg-gaine px-1.5 py-0.5 text-center font-display text-[11px] font-bold leading-none text-marine", className)}>
      {nb > 99 ? "99+" : nb}<span className="sr-only"> {quoi(id)}</span>
    </span>
  );
}

export default function AppLayout({ children }: { children: React.ReactNode }) {
  return <ThemesEntiteProvider><ProjetCourantProvider><Cadre>{children}</Cadre></ProjetCourantProvider></ThemesEntiteProvider>;
}

function Cadre({ children }: { children: React.ReactNode }) {
  const { user, loading, logout } = useAuth();
  const router = useRouter();
  const pathname = usePathname();
  const [tiroir, setTiroir] = useState(false);
  const [recherche, setRecherche] = useState(false);

  useEffect(() => { if (!loading && !user) router.replace("/login"); }, [loading, user, router]);
  // Le menu du téléphone se referme à chaque changement de page.
  useEffect(() => { setTiroir(false); }, [pathname]);
  // Chiffres du menu : ce qui reste à traiter, au nom de la personne ou au total selon sa fonction. Relus à chaque changement de page.
  const [aTraiter, setATraiter] = useState<Record<string, number>>({});
  // Les chiffres du menu suivent aussi les modifications faites ailleurs (relus au plus toutes les 3 s).
  const [relecture, setRelecture] = useState(0);
  useActualisation(user ? (s) => !messagerieSeule(s) || s.includes("type:Remarque") : null, () => setRelecture((n) => n + 1), { delai: 3000, forcer: true });
  const voitDevis = (user?.droits?.devis ?? 0) >= 1;
  const connecte = !!user;
  useEffect(() => {
    if (!connecte) return;
    let actuel = true;
    Promise.all([
      api<Record<string, number>>("/a-traiter").catch(() => ({} as Record<string, number>)),
      api<{ taches: number }>("/taches/a-traiter").catch(() => ({})),
      voitDevis ? api<{ nb: number }>("/devis/a-traiter").then((r) => ({ devis: r.nb })).catch(() => ({})) : Promise.resolve({}),
      // Activité commerciale : validations à traiter et réclamations hors délai (clés des entrées du menu).
      api<Record<string, number>>("/commercial/a-traiter").catch(() => ({} as Record<string, number>)),
    ]).then(([a, t, b, c]) => { if (actuel) setATraiter({ ...a, ...t, ...b, ...c }); });
    return () => { actuel = false; };
  }, [pathname, connecte, voitDevis, relecture]);
  // Activités du paramétrage : une page de chantier (ou de Technique, pour l'inspection) par activité (décidé le 2026-12-14).
  const [activites, setActivites] = useState<ActiviteResume[]>([]);
  useEffect(() => {
    if (!connecte) return;
    api<{ activites: ActiviteResume[] }>("/parametres/activites").then((r) => setActivites(r.activites)).catch(() => setActivites([]));
  }, [connecte]);

  // Messages non lus : relus dès qu'une conversation reçoit un message ou se lit, ici ou ailleurs.
  const [messages, setMessages] = useState(0);
  const relireMessages = useCallback(() => { api<{ messages: number }>("/conversations/non-lus").then((r) => setMessages(r.messages)).catch(() => undefined); }, []);
  useEffect(() => { if (connecte) relireMessages(); }, [connecte, relireMessages]);
  useActualisation(connecte ? ["type:Conversation", "type:LectureConversation"] : null, relireMessages, { delai: 500, forcer: true });
  const pastilles: Record<string, number> = { ...aTraiter, messagerie: messages };

  if (loading || !user) {
    return (
      <div role="status" aria-label="Chargement" className="flex min-h-screen items-center justify-center">
        <Image src="/marque/icone.png" alt="" width={56} height={56} priority className="attente h-14 w-14 bg-transparent" />
      </div>
    );
  }

  const espaces = espacesPour(user, activites);
  const fiche = estFicheProjet(pathname);
  const espace = espaceCourant(espaces, pathname, activites);
  const acces = accesPage(user, pathname, activites);
  const actif = (href: string) => (href === "/" ? pathname === "/" : pathname === href || pathname.startsWith(`${href}/`));
  // Page courante du menu : celle dont l'adresse est la plus longue à précéder l'adresse ouverte (« Synthèse commerciale » ne couvre pas les autres pages commerciales).
  const courante = itemPour(pathname, activites)?.id;
  const estCourante = (m: NavItem) => m.id === courante;
  const reglages = (user.droits?.parametrage ?? 0) >= 1;
  const nbEspace = (e: Espace) => pagesEspace(e).reduce((t, m) => t + (pastilles[m.id] || 0), 0);
  const espaceAffiche = fiche ? espaces.find((e) => e.id === "projets") : espace;
  // Fil d'Ariane au-dessus du titre (ordinateur) : l'espace, puis le groupe de la page.
  const groupeCourant = espace?.groupes.find((g) => g.items.some(estCourante))?.titre;
  const fil = [espaceAffiche?.label, fiche ? "" : groupeCourant].filter(Boolean).join("  ›  ");

  return (
    <div className="min-h-screen">
      <TempsReel />
      <EtiquettesTableaux />
      <a href="#contenu" className="sr-only focus:not-sr-only focus:fixed focus:left-3 focus:top-3 focus:z-[70] focus:rounded-lg focus:bg-white focus:px-4 focus:py-2 focus:font-semibold focus:text-marine">
        Aller au contenu
      </a>

      {/*
        Téléphone : une barre blanche (logo, titre, notifications, recherche) ; le menu complet s'ouvre par « Plus » dans la barre du bas.
        À partir de 768 px : deux barres. La marine choisit l'espace et porte la recherche, les notifications, les réglages et le compte ;
        la blanche montre les pages de l'espace (pages seules en lien direct, groupes titrés en sous-menu) ou le sommaire du projet ouvert.
        Elles passent à la ligne entre 768 et 1280 px, et ne restent collées en haut qu'au-delà, où elles tiennent sur une ligne chacune.
      */}
      <header className="sticky top-0 z-20 md:static xl:sticky">
        <div className="flex h-14 items-center gap-2 border-b border-bordure bg-white px-3 sm:gap-3 md:h-auto md:min-h-[52px] md:flex-wrap md:gap-x-1 md:gap-y-0 md:border-0 md:bg-marine md:px-6 md:py-[7px] md:text-white">
          <Link href="/" aria-label="PROGIX, tableau de bord" className="flex shrink-0 items-center gap-2.5 md:mr-4">
            <Image src="/marque/icone.png" alt="" width={32} height={32} className="h-8 w-8 md:h-7 md:w-7" />
            <span className="font-display text-[16px] font-bold tracking-wide max-md:hidden">PROGIX</span>
          </Link>
          <h1 className="min-w-0 truncate text-lg font-bold md:hidden">{titrePour(pathname, activites)}</h1>
          <nav aria-label="Espaces" className="flex-1 flex-wrap gap-0.5 max-md:hidden md:flex">
            {espaces.map((e) => {
              const courant = espaceAffiche?.id === e.id;
              return (
                <Link key={e.id} href={pagesEspace(e)[0].href} aria-current={courant ? "page" : undefined}
                  className={cn(CLASSE_ESPACE, courant ? "bg-white/[.18] font-semibold" : "font-medium hover:bg-white/10")}>
                  {e.label}
                  <Pastille nb={nbEspace(e)} className="px-1" />
                </Link>
              );
            })}
          </nav>
          <div className="ml-auto flex shrink-0 items-center gap-1 md:ml-0 md:gap-1.5">
            <Notifications userId={user.id} />
            <button type="button" onClick={() => setRecherche(true)} aria-label="Rechercher" title="Rechercher (Ctrl K)"
              className="flex h-11 min-w-11 cursor-pointer items-center justify-center gap-2 rounded-lg border border-bordure-forte bg-fond px-3 text-[13px] text-secondaire hover:border-marine hover:text-texte sm:h-10 sm:w-60 sm:justify-start md:-order-1 md:h-[38px] md:w-[38px] md:min-w-0 md:justify-center md:border-0 md:bg-transparent md:p-0 md:text-white md:hover:bg-white/10 md:hover:text-white">
              <Search size={16} aria-hidden className="md:h-[18px] md:w-[18px]" />
              <span className="flex-1 truncate text-left max-sm:hidden md:hidden">Rechercher</span>
              <kbd className="rounded border border-bordure-forte bg-white px-1.5 py-0.5 font-sans text-[11px] font-semibold max-sm:hidden md:hidden">Ctrl K</kbd>
            </button>
            {reglages && (
              <Link href={REGLAGES.href} aria-label="Paramétrage" title="Paramétrage" aria-current={actif(REGLAGES.href) ? "page" : undefined}
                className={cn("h-[38px] w-[38px] items-center justify-center rounded-lg text-white max-md:hidden md:flex", actif(REGLAGES.href) ? "bg-white/[.18]" : "hover:bg-white/10")}>
                <Icone d={REGLAGES.icon} taille={18} epais={2} />
              </Link>
            )}
            <div className="max-md:hidden"><MenuCompte /></div>
          </div>
        </div>
        <div className="border-b border-bordure bg-white max-md:hidden">
          {fiche ? <SommaireProjet user={user} /> : espace ? (
            <nav aria-label={`Pages : ${espace.label}`} className="flex min-h-12 flex-wrap items-center gap-1 px-6 py-1.5">
              {espace.groupes.map((g, i) => g.titre
                ? <GroupeDeroulant key={g.titre} titre={g.titre} items={g.items} estCourante={estCourante} aTraiter={pastilles} />
                : g.items.map((m) => <LienPage key={`${i}-${m.id}`} item={m} courant={estCourante(m)} nb={pastilles[m.id] || 0} />))}
            </nav>
          ) : actif(REGLAGES.href) ? (
            <nav aria-label="Réglages" className="flex min-h-12 flex-wrap items-center gap-1 px-6 py-1.5">
              <LienPage item={REGLAGES} courant nb={0} />
            </nav>
          ) : null}
        </div>
      </header>

      {/* Menu complet du téléphone, ouvert par « Plus » : tous les espaces et leurs pages. */}
      <Dialog.Root open={tiroir} onOpenChange={setTiroir}>
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 z-40 bg-texte/40 md:hidden" />
          <Dialog.Content className="fixed inset-y-0 left-0 z-50 flex w-[300px] max-w-[88vw] flex-col bg-white shadow-2xl focus:outline-none md:hidden">
            <Dialog.Title className="sr-only">Menu</Dialog.Title>
            <Dialog.Description className="sr-only">Navigation de l&apos;application</Dialog.Description>
            <div className="flex items-center justify-between bg-marine px-4 py-3 text-white">
              <Link href="/" className="flex items-center gap-3" aria-label="PROGIX, tableau de bord">
                <Image src="/marque/icone.png" alt="" width={32} height={32} className="h-8 w-8" />
                <span className="font-display text-lg font-bold tracking-wide">PROGIX</span>
              </Link>
              <Dialog.Close aria-label="Fermer le menu" className="cursor-pointer rounded-lg p-2 text-white/70 hover:bg-white/10 hover:text-white"><X size={18} /></Dialog.Close>
            </div>
            <nav aria-label="Menu principal" className="flex-1 space-y-4 overflow-y-auto px-3 py-4">
              {espaces.map((e) => (
                <div key={e.id}>
                  <div className="flex items-center gap-2 px-2 pb-1 text-[12px] font-bold text-marine"><Icone d={e.icon} taille={16} />{e.label}</div>
                  <PagesEspace espace={e} estCourante={estCourante} aTraiter={pastilles} />
                </div>
              ))}
              {reglages && (
                <Link href={REGLAGES.href} className={cn("flex min-h-10 items-center gap-2 rounded-lg px-2.5 text-[14px]", actif(REGLAGES.href) ? "bg-[#eef0f8] font-semibold text-marine" : "text-texte")}>
                  <Icone d={REGLAGES.icon} taille={16} />Réglages
                </Link>
              )}
            </nav>
            <div className="flex items-center gap-1 border-t border-bordure px-2 py-2 pb-[max(env(safe-area-inset-bottom),8px)]">
              <MonCompte clair />
              <button onClick={() => logout()} title="Se déconnecter" aria-label="Se déconnecter" className="cursor-pointer rounded-lg p-2.5 text-secondaire hover:bg-neutre-fond hover:text-texte">
                <LogOut size={16} />
              </button>
            </div>
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>

      {/* Rien ne doit élargir la page au-delà de l'écran du téléphone (le suivi passerait alors en petite fenêtre). */}
      <div className="min-w-0 overflow-x-clip">
        <main id="contenu" className="p-4 pb-28 md:px-6 md:pb-6 md:pt-5 lg:px-8">
          {/* Ordinateur : le fil d'Ariane ; le titre reste pour les lecteurs d'écran, chaque page affichant déjà le sien. */}
          <div className="mb-3 max-md:hidden">
            {fil && <div className="text-[13px] text-secondaire">{fil}</div>}
            <h1 className="sr-only">{titrePour(pathname, activites)}</h1>
          </div>
          {acces && acces.niveau === 0 ? (
            <div role="alert" className="rounded-xl border border-bordure bg-white px-6 py-14 text-center">
              <div className="font-display font-bold">Votre fonction n&apos;a pas accès au module « {acces.label} »</div>
              <div className="text-secondaire">Les accès se règlent dans le paramétrage, par le directeur ou le chef de projet.</div>
            </div>
          ) : (
            <>
              {acces && acces.niveau === 1 && !acces.consultation && (
                <p role="status" className="mb-4 rounded-lg bg-violet-fond px-4 py-2.5 text-[13px] text-violet-texte">
                  Lecture seule : votre fonction consulte ce module sans pouvoir y enregistrer.
                </p>
              )}
              {children}
            </>
          )}
        </main>
      </div>

      {/* Barre du bas sur téléphone : l'accueil, deux entrées de la fonction, « Mes tâches » et « Plus » pour le menu complet. */}
      <nav aria-label="Navigation rapide" style={{ gridTemplateColumns: `repeat(${raccourcisPour(user).length + 1}, minmax(0, 1fr))` }}
        className="fixed inset-x-0 bottom-0 z-30 grid border-t border-bordure bg-white px-1 pt-1.5 pb-[max(env(safe-area-inset-bottom),8px)] md:hidden">
        {raccourcisPour(user).map((m) => (
          <Link key={m.id} href={m.href} aria-current={actif(m.href) ? "page" : undefined}
            className={cn("relative flex min-h-12 flex-col items-center justify-center gap-0.5 rounded-lg text-[11px] leading-tight",
              actif(m.href) ? "font-bold text-marine" : "font-semibold text-secondaire")}>
            <Icone d={m.icon} taille={22} epais={actif(m.href) ? 2.2 : 1.8} />
            <span className="max-w-full truncate px-0.5">{m.id === "tdb" ? "Accueil" : m.id === "projets" ? "Projets" : m.id === "chantier" ? "Chantier" : m.label}</span>
            <Pastille id={m.id} nb={aTraiter[m.id] || 0} className="absolute left-1/2 top-0.5 ml-1.5 min-w-[18px] px-1 text-[10px]" />
          </Link>
        ))}
        <button type="button" onClick={() => setTiroir(true)} aria-label={messages > 0 ? `Plus : menu complet, ${messages} message${messages > 1 ? "s" : ""} non lu${messages > 1 ? "s" : ""}` : "Plus : menu complet"}
          className="relative flex min-h-12 cursor-pointer flex-col items-center justify-center gap-0.5 rounded-lg text-[11px] font-semibold leading-tight text-secondaire">
          <IconeMenu size={22} strokeWidth={1.8} aria-hidden />Plus
          {/* La Messagerie s'ouvre par ce menu : ses messages non lus s'y annoncent. */}
          {messages > 0 && <span aria-hidden className="absolute left-1/2 top-0.5 ml-1.5 min-w-[18px] rounded-full bg-gaine px-1 py-0.5 text-center font-display text-[10px] font-bold leading-none text-marine">{messages > 99 ? "99+" : messages}</span>}
        </button>
      </nav>

      <Recherche open={recherche} onOpenChange={setRecherche} />
    </div>
  );
}

/** Page seule de la barre blanche : lien direct. */
function LienPage({ item, courant, nb }: { item: NavItem; courant: boolean; nb: number }) {
  return (
    <Link href={item.href} aria-current={courant ? "page" : undefined} className={classeEntree(courant)}>
      {item.label}<Pastille id={item.id} nb={nb} />
    </Link>
  );
}

/** Groupe titré de la barre blanche : bouton à chevron qui déroule ses pages ; marqué quand il contient la page ouverte. */
function GroupeDeroulant({ titre, items, estCourante, aTraiter }: { titre: string; items: NavItem[]; estCourante: (m: NavItem) => boolean; aTraiter: Record<string, number> }) {
  const d = useDeroulant();
  const pathname = usePathname();
  const { fermer } = d;
  useEffect(() => { fermer(); }, [pathname, fermer]);
  const courant = items.some(estCourante);
  const nb = items.reduce((t, m) => t + (aTraiter[m.id] || 0), 0);
  return (
    <div ref={d.ref} className="relative" onKeyDown={d.clavier}>
      <button type="button" onClick={d.basculer} aria-expanded={d.ouvert} className={cn(classeEntree(courant), "cursor-pointer")}>
        {titre}<Pastille nb={nb} />
        <ChevronDown size={14} strokeWidth={2.5} aria-hidden className={cn("transition-transform", d.ouvert && "rotate-180")} />
      </button>
      {d.ouvert && (
        <div data-sous-menu className={cn("absolute top-[calc(100%+4px)] z-30 min-w-[240px] rounded-[10px] border border-bordure bg-white p-1.5 shadow-[0_12px_28px_rgba(20,32,90,.16)]",
          d.aDroite ? "right-0" : "left-0")}>
          {items.map((m) => (
            <Link key={m.id} href={m.href} onClick={fermer} aria-current={estCourante(m) ? "page" : undefined}
              className={cn("flex items-center gap-2 whitespace-nowrap rounded-md px-2.5 py-2 text-[14px] hover:bg-neutre-fond focus-visible:bg-neutre-fond",
                estCourante(m) ? "bg-neutre-fond font-semibold text-marine" : "text-texte")}>
              <span className="flex-1">{m.label}</span>
              <Pastille id={m.id} nb={aTraiter[m.id] || 0} />
            </Link>
          ))}
        </div>
      )}
    </div>
  );
}

/** Pages d'un espace dans le menu du téléphone, rangées par groupe, avec le nombre de ce qui attend. */
function PagesEspace({ espace, estCourante, aTraiter }: { espace: Espace; estCourante: (m: NavItem) => boolean; aTraiter: Record<string, number> }) {
  return (
    <div className="space-y-3">
      {espace.groupes.map((g, i) => (
        <div key={i} className="space-y-px">
          {g.titre && <div className="px-2.5 pb-1 text-[11px] font-semibold text-attenue">{g.titre}</div>}
          {g.items.map((m) => (
            <Link key={m.id} href={m.href} aria-current={estCourante(m) ? "page" : undefined}
              className={cn("flex min-h-[38px] items-center gap-2 rounded-lg px-2.5 text-[14px] transition-colors",
                estCourante(m) ? "bg-[#eef0f8] font-semibold text-marine shadow-[inset_3px_0_0_var(--color-marine)]" : "text-texte hover:bg-neutre-fond")}>
              <span className="flex-1">{m.label}</span>
              <Pastille id={m.id} nb={aTraiter[m.id] || 0} />
            </Link>
          ))}
        </div>
      ))}
    </div>
  );
}

/** Onglets de la fiche projet dans la barre blanche (ordinateur) : retour aux projets, puis les onglets (code et libellé sont en tête de la fiche). */
function SommaireProjet({ user }: { user: User }) {
  const { projet } = useProjetCourant();
  const sections = projet ? sectionsProjet(user, projet) : [];
  return (
    <nav aria-label="Onglets du projet" className="flex min-h-12 flex-wrap items-center gap-1 px-6 py-1.5">
      <Link href="/projets" className="flex h-9 items-center gap-1 rounded-lg pr-2 text-[14px] font-semibold text-marine hover:underline">
        <ChevronLeft size={15} aria-hidden />Projets
      </Link>
      <span aria-hidden className="mx-1 h-5 border-l border-bordure" />
      {sections.map((s) => (
        <a key={s.code} href={`/projets/${projet!.id}#${s.code}`} aria-current={projet!.courante === s.code ? "location" : undefined}
          onClick={(e) => { if (!e.ctrlKey && !e.metaKey && !e.shiftKey) { e.preventDefault(); projet!.ouvrir(s.code); } }}
          className={cn(classeEntree(projet!.courante === s.code), "px-2.5 max-2xl:px-2 max-2xl:text-[13.5px]")}>
          {s.label}
          {projet?.alertes[s.code] && <span role="img" aria-label={projet.alertes[s.code]} title={projet.alertes[s.code]} className="h-2 w-2 rounded-full bg-orange-texte" />}
          {projet?.compteurs[s.code] && <span className="font-display text-[12px] font-semibold text-attenue">{projet.compteurs[s.code]}</span>}
        </a>
      ))}
    </nav>
  );
}
