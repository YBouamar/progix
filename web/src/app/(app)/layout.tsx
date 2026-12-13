"use client";

import { useEffect, useState } from "react";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import * as Dialog from "@radix-ui/react-dialog";
import { ChevronLeft, LogOut, Menu as IconeMenu, PanelLeftClose, PanelLeftOpen, Search, X } from "lucide-react";
import { api } from "@/lib/api";
import { useAuth, type User } from "@/lib/auth";
import { accesPage, espaceCourant, espacesPour, pagesEspace, raccourcisPour, REGLAGES, titrePour, type Espace } from "@/lib/nav";
import { ProjetCourantProvider, sectionsProjet, useProjetCourant, useSectionOuverte } from "@/lib/sections-projet";
import { cn } from "@/lib/utils";
import { MonCompte } from "@/components/mon-compte";
import { Recherche } from "@/components/recherche";
import { Notifications } from "@/components/notifications";
import { TempsReel, useActualisation } from "@/lib/temps-reel";
import { EtiquettesTableaux } from "@/lib/tableaux-cartes";

const CLE_MENU = "progix-menu-replie";

/** Une fiche de projet : son sommaire remplace les pages de l'espace dans le panneau. */
const estFicheProjet = (pathname: string) => /^\/projets\/[^/]+$/.test(pathname) && pathname !== "/projets/nouveau";

function Icone({ d, taille = 20, epais = 1.8 }: { d: string; taille?: number; epais?: number }) {
  return (
    <svg width={taille} height={taille} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={epais} strokeLinecap="round" strokeLinejoin="round" aria-hidden className="shrink-0">
      <path d={d} />
    </svg>
  );
}

function Pastille({ nb, className }: { nb: number; className?: string }) {
  if (!nb) return null;
  return (
    <span title={`${nb} à traiter`} className={cn("rounded-full bg-gaine px-1.5 py-0.5 text-center font-display text-[11px] font-bold leading-none text-marine", className)}>
      {nb > 99 ? "99+" : nb}<span className="sr-only"> à traiter</span>
    </span>
  );
}

export default function AppLayout({ children }: { children: React.ReactNode }) {
  return <ProjetCourantProvider><Cadre>{children}</Cadre></ProjetCourantProvider>;
}

function Cadre({ children }: { children: React.ReactNode }) {
  const { user, loading, logout } = useAuth();
  const router = useRouter();
  const pathname = usePathname();
  const [replie, setReplie] = useState(false);
  const [tiroir, setTiroir] = useState(false);
  const [recherche, setRecherche] = useState(false);

  useEffect(() => { if (!loading && !user) router.replace("/login"); }, [loading, user, router]);
  // Le choix du panneau replié est gardé sur l'appareil.
  useEffect(() => { try { setReplie(localStorage.getItem(CLE_MENU) === "1"); } catch { /* stockage indisponible */ } }, []);
  // Le menu mobile se referme à chaque changement de page.
  useEffect(() => { setTiroir(false); }, [pathname]);
  // Chiffres du menu : ce qui reste à traiter, au nom de la personne ou au total selon sa fonction. Relus à chaque changement de page.
  const [aTraiter, setATraiter] = useState<Record<string, number>>({});
  // Les chiffres du menu suivent aussi les modifications faites ailleurs (relus au plus toutes les 3 s).
  const [relecture, setRelecture] = useState(0);
  useActualisation(user ? () => true : null, () => setRelecture((n) => n + 1), { delai: 3000, forcer: true });
  const voitDevis = (user?.droits?.devis ?? 0) >= 1;
  const connecte = !!user;
  useEffect(() => {
    if (!connecte) return;
    let actuel = true;
    Promise.all([
      api<Record<string, number>>("/a-traiter").catch(() => ({} as Record<string, number>)),
      voitDevis ? api<{ nb: number }>("/devis/a-traiter").then((r) => ({ devis: r.nb })).catch(() => ({})) : Promise.resolve({}),
      // Activité commerciale : validations à traiter et réclamations hors délai (clés des entrées du menu).
      api<Record<string, number>>("/commercial/a-traiter").catch(() => ({} as Record<string, number>)),
    ]).then(([a, b, c]) => { if (actuel) setATraiter({ ...a, ...b, ...c }); });
    return () => { actuel = false; };
  }, [pathname, connecte, voitDevis, relecture]);

  if (loading || !user) {
    return (
      <div role="status" aria-label="Chargement" className="flex min-h-screen items-center justify-center">
        <Image src="/marque/icone.png" alt="" width={56} height={56} priority className="attente h-14 w-14 bg-transparent" />
      </div>
    );
  }

  const espaces = espacesPour(user);
  const fiche = estFicheProjet(pathname);
  const espace = espaceCourant(espaces, pathname);
  const acces = accesPage(user, pathname);
  const actif = (href: string) => (href === "/" ? pathname === "/" : pathname === href || pathname.startsWith(`${href}/`));
  const reglages = (user.droits?.parametrage ?? 0) >= 1;
  const nbEspace = (e: Espace) => pagesEspace(e).reduce((t, m) => t + (aTraiter[m.id] || 0), 0);
  const basculer = () => setReplie((r) => { try { localStorage.setItem(CLE_MENU, r ? "0" : "1"); } catch { /* idem */ } return !r; });

  return (
    <div className="flex min-h-screen">
      <TempsReel />
      <EtiquettesTableaux />
      <a href="#contenu" className="sr-only focus:not-sr-only focus:fixed focus:left-3 focus:top-3 focus:z-[70] focus:rounded-lg focus:bg-white focus:px-4 focus:py-2 focus:font-semibold focus:text-marine">
        Aller au contenu
      </a>

      {/* Écrans larges : la barre des espaces, puis le panneau des pages de l'espace ou le sommaire du projet ouvert. */}
      <aside className="sticky top-0 hidden h-screen shrink-0 lg:flex">
        <nav aria-label="Espaces" className="flex w-[72px] flex-col items-center gap-1 overflow-y-auto bg-marine py-4 text-white">
          <Link href="/" aria-label="PROGIX, tableau de bord" className="mb-3">
            <Image src="/marque/icone.png" alt="" width={36} height={36} priority className="h-9 w-9" />
          </Link>
          {espaces.map((e) => {
            const courant = !fiche ? espace?.id === e.id : e.id === "projets";
            return (
              <Link key={e.id} href={pagesEspace(e)[0].href} aria-current={courant ? "page" : undefined}
                className={cn("relative flex min-h-[54px] w-[62px] flex-col items-center justify-center gap-1 rounded-[10px] text-[11px] leading-tight transition-colors",
                  courant ? "bg-white font-semibold text-marine" : "text-[#c9d0ea] hover:bg-white/10 hover:text-white")}>
                <Icone d={e.icon} />
                <span>{e.label}</span>
                <Pastille nb={nbEspace(e)} className="absolute right-1 top-1 px-1" />
              </Link>
            );
          })}
          <span className="flex-1" />
          {reglages && (
            <Link href={REGLAGES.href} aria-current={actif(REGLAGES.href) ? "page" : undefined}
              className={cn("flex min-h-[52px] w-[62px] flex-col items-center justify-center gap-1 rounded-[10px] text-[11px]",
                actif(REGLAGES.href) ? "bg-white font-semibold text-marine" : "text-[#c9d0ea] hover:bg-white/10 hover:text-white")}>
              <Icone d={REGLAGES.icon} />Réglages
            </Link>
          )}
          <button type="button" onClick={basculer} aria-label={replie ? "Afficher le panneau" : "Masquer le panneau"} title={replie ? "Afficher le panneau" : "Masquer le panneau"}
            className="cursor-pointer rounded-lg p-2.5 text-[#c9d0ea] hover:bg-white/10 hover:text-white">
            {replie ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
          </button>
          <button type="button" onClick={() => logout()} title="Se déconnecter" aria-label="Se déconnecter"
            className="cursor-pointer rounded-lg p-2.5 text-[#c9d0ea] hover:bg-white/10 hover:text-white">
            <LogOut size={18} />
          </button>
        </nav>
        {!replie && (
          <div className="flex w-[232px] flex-col border-r border-bordure bg-white">
            <div className="flex-1 overflow-y-auto px-3 py-4">
              {fiche ? <SommaireProjet user={user} /> : espace ? <PagesEspace espace={espace} actif={actif} aTraiter={aTraiter} /> : null}
            </div>
            <div className="border-t border-bordure px-2 py-2"><MonCompte clair /></div>
          </div>
        )}
      </aside>

      {/* Tiroir : tablettes et téléphones. Tous les espaces et leurs pages. */}
      <Dialog.Root open={tiroir} onOpenChange={setTiroir}>
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 z-40 bg-texte/40 lg:hidden" />
          <Dialog.Content className="fixed inset-y-0 left-0 z-50 flex w-[300px] max-w-[88vw] flex-col bg-white shadow-2xl focus:outline-none lg:hidden">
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
                  <PagesEspace espace={e} actif={actif} aTraiter={aTraiter} sansTitre />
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
      <div className="min-w-0 flex-1 overflow-x-clip">
        <header className="sticky top-0 z-10 flex h-14 items-center gap-2 border-b border-bordure bg-white px-3 sm:gap-3 md:h-16 md:px-4 lg:px-8">
          {/* Téléphone : le menu complet s'ouvre par « Plus » dans la barre du bas. */}
          <Link href="/" aria-label="PROGIX, tableau de bord" className="shrink-0 md:hidden">
            <Image src="/marque/icone.png" alt="" width={32} height={32} className="h-8 w-8" />
          </Link>
          <button type="button" onClick={() => setTiroir(true)} aria-label="Ouvrir le menu"
            className="hidden cursor-pointer rounded-lg p-2 text-secondaire hover:bg-neutre-fond md:block lg:hidden"><IconeMenu size={20} /></button>
          <h1 className="min-w-0 truncate text-lg font-bold md:text-xl">{titrePour(pathname)}</h1>
          <span className="ml-auto"><Notifications userId={user.id} /></span>
          <button type="button" onClick={() => setRecherche(true)} aria-label="Rechercher"
            className="flex h-11 min-w-11 cursor-pointer items-center justify-center gap-2 rounded-lg border border-bordure-forte bg-fond px-3 text-[13px] text-secondaire hover:border-marine hover:text-texte sm:h-10 sm:w-60 sm:justify-start">
            <Search size={16} aria-hidden />
            <span className="flex-1 truncate text-left max-sm:hidden">Rechercher</span>
            <kbd className="rounded border border-bordure-forte bg-white px-1.5 py-0.5 font-sans text-[11px] font-semibold max-sm:hidden">Ctrl K</kbd>
          </button>
        </header>
        <main id="contenu" className="p-4 pb-28 md:pb-4 lg:p-8">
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

      {/* Barre du bas sur téléphone : l'accueil, trois entrées de la fonction et « Plus » pour le menu complet. */}
      <nav aria-label="Navigation rapide" style={{ gridTemplateColumns: `repeat(${raccourcisPour(user).length + 1}, minmax(0, 1fr))` }}
        className="fixed inset-x-0 bottom-0 z-30 grid border-t border-bordure bg-white px-1 pt-1.5 pb-[max(env(safe-area-inset-bottom),8px)] md:hidden">
        {raccourcisPour(user).map((m) => (
          <Link key={m.id} href={m.href} aria-current={actif(m.href) ? "page" : undefined}
            className={cn("relative flex min-h-12 flex-col items-center justify-center gap-0.5 rounded-lg text-[11px] leading-tight",
              actif(m.href) ? "font-bold text-marine" : "font-semibold text-secondaire")}>
            <Icone d={m.icon} taille={22} epais={actif(m.href) ? 2.2 : 1.8} />
            <span className="max-w-full truncate px-0.5">{m.id === "tdb" ? "Accueil" : m.id === "projets" ? "Projets" : m.label}</span>
            <Pastille nb={aTraiter[m.id] || 0} className="absolute left-1/2 top-0.5 ml-1.5 min-w-[18px] px-1 text-[10px]" />
          </Link>
        ))}
        <button type="button" onClick={() => setTiroir(true)} aria-label="Plus : menu complet"
          className="flex min-h-12 cursor-pointer flex-col items-center justify-center gap-0.5 rounded-lg text-[11px] font-semibold leading-tight text-secondaire">
          <IconeMenu size={22} strokeWidth={1.8} aria-hidden />Plus
        </button>
      </nav>

      <Recherche open={recherche} onOpenChange={setRecherche} />
    </div>
  );
}

/** Pages d'un espace, rangées par groupe, avec le nombre de ce qui attend. */
function PagesEspace({ espace, actif, aTraiter, sansTitre }: { espace: Espace; actif: (href: string) => boolean; aTraiter: Record<string, number>; sansTitre?: boolean }) {
  return (
    <div className="space-y-3">
      {!sansTitre && <div className="px-2 font-display text-[18px] font-bold">{espace.label}</div>}
      {espace.groupes.map((g, i) => (
        <div key={i} className="space-y-px">
          {g.titre && <div className="px-2.5 pb-1 text-[11px] font-semibold text-attenue">{g.titre}</div>}
          {g.items.map((m) => (
            <Link key={m.id} href={m.href} aria-current={actif(m.href) ? "page" : undefined}
              className={cn("flex min-h-[38px] items-center gap-2 rounded-lg px-2.5 text-[14px] transition-colors",
                actif(m.href) ? "bg-[#eef0f8] font-semibold text-marine shadow-[inset_3px_0_0_var(--color-marine)]" : "text-texte hover:bg-neutre-fond")}>
              <span className="flex-1">{m.label}</span>
              <Pastille nb={aTraiter[m.id] || 0} />
            </Link>
          ))}
        </div>
      ))}
    </div>
  );
}

/** Sommaire de la fiche projet : ses sections en colonne, à la place des onglets. */
function SommaireProjet({ user }: { user: User }) {
  const { projet } = useProjetCourant();
  const sections = sectionsProjet(user, projet?.masquees);
  const [courante] = useSectionOuverte(sections);
  const groupes = [...new Set(sections.map((s) => s.groupe))];
  return (
    <div className="space-y-4">
      <div className="space-y-1 px-1.5">
        <Link href="/projets" className="inline-flex items-center gap-1 text-[13px] font-semibold text-marine hover:underline"><ChevronLeft size={15} aria-hidden />Projets</Link>
        {projet ? (
          <>
            <div className="pt-1 font-display text-[13px] font-semibold text-attenue">{projet.code}</div>
            <div className="font-display text-[17px] font-bold leading-snug break-words">{projet.libelle}</div>
          </>
        ) : <div className="attente mt-2 h-10" />}
      </div>
      <nav aria-label="Sections du projet" className="space-y-3">
        {groupes.map((g) => (
          <div key={g} className="space-y-px">
            <div className="px-2.5 pb-1 text-[11px] font-semibold text-attenue">{g}</div>
            {sections.filter((s) => s.groupe === g).map((s) => (
              <a key={s.code} href={`#${s.code}`} aria-current={courante === s.code ? "location" : undefined}
                className={cn("flex min-h-[38px] items-center gap-2 rounded-lg px-2.5 text-[14px] transition-colors",
                  courante === s.code ? "bg-[#eef0f8] font-semibold text-marine shadow-[inset_3px_0_0_var(--color-marine)]" : "text-texte hover:bg-neutre-fond")}>
                <span className="flex-1">{s.label}</span>
                {projet?.alertes[s.code] && <span role="img" aria-label={projet.alertes[s.code]} title={projet.alertes[s.code]} className="h-2 w-2 rounded-full bg-orange-texte" />}
                {projet?.compteurs[s.code] && <span className="font-display text-[12px] font-semibold text-attenue">{projet.compteurs[s.code]}</span>}
              </a>
            ))}
          </div>
        ))}
      </nav>
    </div>
  );
}
