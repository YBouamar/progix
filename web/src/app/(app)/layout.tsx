"use client";

import { useCallback, useEffect, useState } from "react";
import Image from "next/image";
import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import * as Dialog from "@radix-ui/react-dialog";
import { ChevronDown, LogOut, Menu as IconeMenu, PanelLeftClose, PanelLeftOpen, Search, X } from "lucide-react";
import { api } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { accesPage, groupesPour, raccourcisPour, titrePour } from "@/lib/nav";
import { cn } from "@/lib/utils";
import { MonCompte } from "@/components/mon-compte";
import { Recherche } from "@/components/recherche";
import { Notifications } from "@/components/notifications";
import { messagerieSeule, TempsReel, useActualisation } from "@/lib/temps-reel";
import { EtiquettesTableaux } from "@/lib/tableaux-cartes";

const CLE_MENU = "progix-menu-replie";

export default function AppLayout({ children }: { children: React.ReactNode }) {
  const { user, loading, logout } = useAuth();
  const router = useRouter();
  const pathname = usePathname();
  const [replie, setReplie] = useState(false);
  const [tiroir, setTiroir] = useState(false);
  const [recherche, setRecherche] = useState(false);
  // Rubrique du menu ouverte : une seule à la fois ; elle suit la page ouverte.
  const [ouvert, setOuvert] = useState<string | null>(null);

  useEffect(() => { if (!loading && !user) router.replace("/login"); }, [loading, user, router]);
  // Le choix du menu replié est gardé sur l'appareil.
  useEffect(() => { try { setReplie(localStorage.getItem(CLE_MENU) === "1"); } catch { /* stockage indisponible */ } }, []);
  useEffect(() => {
    if (!user) return;
    const g = groupesPour(user).find((x) => !x.plat && x.items.some((m) => (m.href === "/" ? pathname === "/" : pathname.startsWith(m.href))));
    if (g) setOuvert(g.label);
  }, [pathname, user]);
  // Le menu mobile se referme à chaque changement de page.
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
    ]).then(([a, t, b]) => { if (actuel) setATraiter({ ...a, ...t, ...b }); });
    return () => { actuel = false; };
  }, [pathname, connecte, voitDevis, relecture]);

  // Messages non lus : relus dès qu'une conversation reçoit un message ou se lit, ici ou ailleurs.
  const [messages, setMessages] = useState(0);
  const relireMessages = useCallback(() => { api<{ messages: number }>("/conversations/non-lus").then((r) => setMessages(r.messages)).catch(() => undefined); }, []);
  useEffect(() => { if (connecte) relireMessages(); }, [connecte, relireMessages]);
  useActualisation(connecte ? ["type:Conversation", "type:LectureConversation"] : null, relireMessages, { delai: 500, forcer: true });
  const pastilles: Record<string, number> = { ...aTraiter, messagerie: messages };
  const quoi = (id: string) => (id === "messagerie" ? "non lus" : "à traiter");

  if (loading || !user) {
    return (
      <div role="status" aria-label="Chargement" className="flex min-h-screen items-center justify-center">
        <Image src="/marque/icone.png" alt="" width={56} height={56} priority className="attente h-14 w-14 bg-transparent" />
      </div>
    );
  }

  const groupes = groupesPour(user);
  const acces = accesPage(user, pathname);
  const actif = (href: string) => (href === "/" ? pathname === "/" : pathname.startsWith(href));
  const basculer = () => setReplie((r) => { try { localStorage.setItem(CLE_MENU, r ? "0" : "1"); } catch { /* idem */ } return !r; });

  /** Contenu du menu, partagé entre la barre latérale et le tiroir mobile. `court` : icônes seules. */
  const menu = (court: boolean) => (
    <>
      <nav aria-label="Menu principal" className={cn("flex-1 overflow-y-auto pb-3", court ? "px-2" : "px-3")}>
        {groupes.map((g, gi) => {
          const lien = (m: (typeof g.items)[number], sous: boolean) => (
            <Link key={m.id} href={m.href} title={court ? m.label : undefined} aria-current={actif(m.href) ? "page" : undefined}
              className={cn("relative flex items-center gap-3 rounded-lg text-[14px] transition-colors",
                sous ? "px-2.5 py-2 text-[13.5px]" : "py-2.5",
                court ? "justify-center px-0" : sous ? "" : "px-3",
                actif(m.href) ? "bg-white/15 font-bold text-white" : "font-medium text-[#dfe3f5] hover:bg-white/10")}>
              {actif(m.href) && !sous && <span className="absolute inset-y-2 left-0 w-[3px] rounded-full bg-gaine" aria-hidden />}
              {!sous && (
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden className="shrink-0">
                  <path d={m.icon} />
                </svg>
              )}
              {court ? <span className="sr-only">{m.label}</span> : <span className={sous ? "leading-snug" : "truncate"}>{m.label}</span>}
              {pastilles[m.id] > 0 && (
                <span title={`${pastilles[m.id]} ${quoi(m.id)}`}
                  className={cn("rounded-full bg-gaine font-display text-[11px] font-bold leading-none text-marine", court ? "absolute right-1 top-1 px-1 py-0.5" : "ml-auto px-1.5 py-1")}>
                  {pastilles[m.id] > 99 ? "99+" : pastilles[m.id]}<span className="sr-only"> {quoi(m.id)}</span>
                </span>
              )}
            </Link>
          );
          // Barre repliée en icônes, ou rubrique à plat : les entrées s'affichent directement, séparées par un trait entre groupes.
          if (court || g.plat) {
            return (
              <div key={g.label} className={cn(gi > 0 && (court ? "mt-4" : "mt-1"))}>
                {court && gi > 0 && <div className="mx-2 mb-3 border-t border-white/15" />}
                <div className="space-y-0.5">{g.items.map((m) => lien(m, false))}</div>
              </div>
            );
          }
          const ouverte = ouvert === g.label;
          const nb = g.items.reduce((t, m) => t + (aTraiter[m.id] || 0), 0);
          const idListe = `menu-${gi}`;
          return (
            <div key={g.label} className="mt-1">
              <button type="button" aria-expanded={ouverte} aria-controls={idListe} onClick={() => setOuvert(ouverte ? null : g.label)}
                className={cn("flex w-full cursor-pointer items-center gap-3 rounded-lg px-3 py-2.5 text-left text-[14px] transition-colors hover:bg-white/10",
                  ouverte ? "bg-white/10 font-semibold text-white" : "font-medium text-[#dfe3f5]")}>
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden className="shrink-0">
                  <path d={g.icon} />
                </svg>
                <span className="flex-1 leading-tight">{g.label}</span>
                {nb > 0
                  ? <span title={`${nb} à traiter`} className="rounded-full bg-gaine px-1.5 py-1 font-display text-[11px] font-bold leading-none text-marine">{nb > 99 ? "99+" : nb}<span className="sr-only"> à traiter</span></span>
                  : <span className="rounded-full bg-white/15 px-1.5 py-0.5 text-[11px] font-semibold leading-none text-white/85">{g.items.length}</span>}
                <ChevronDown size={14} aria-hidden className={cn("shrink-0 transition-transform", ouverte && "rotate-180")} />
              </button>
              {ouverte && (
                <div id={idListe} className="ml-[21px] mt-0.5 space-y-px border-l border-white/20 pl-2.5">{g.items.map((m) => lien(m, true))}</div>
              )}
            </div>
          );
        })}
      </nav>
      <div className={cn("flex items-center gap-1 border-t border-white/15 px-2 py-2", court && "flex-col")}>
        {!court && <MonCompte />}
        <button onClick={() => logout()} title="Se déconnecter" aria-label="Se déconnecter"
          className="cursor-pointer rounded-lg p-2 text-white/70 hover:bg-white/10 hover:text-white">
          <LogOut size={16} />
        </button>
      </div>
    </>
  );

  const marque = (court: boolean) => (
    <Link href="/" className={cn("flex items-center gap-3 py-5", court ? "justify-center px-0" : "px-5")} aria-label="PROGIX, tableau de bord">
      <Image src="/marque/icone.png" alt="" width={40} height={40} priority className="h-10 w-10 shrink-0" />
      {!court && <span className="font-display text-xl font-bold tracking-wide">PROGIX</span>}
    </Link>
  );

  return (
    <div className="flex min-h-screen" style={{ "--largeur-menu": replie ? "68px" : "248px" } as React.CSSProperties}>
      <TempsReel />
      <EtiquettesTableaux />
      <a href="#contenu" className="sr-only focus:not-sr-only focus:fixed focus:left-3 focus:top-3 focus:z-[70] focus:rounded-lg focus:bg-white focus:px-4 focus:py-2 focus:font-semibold focus:text-marine">
        Aller au contenu
      </a>

      {/* Barre latérale : écrans larges. Repliable pour laisser la place aux tableaux. */}
      <aside className={cn("sticky top-0 hidden h-screen shrink-0 flex-col bg-marine text-white transition-[width] duration-150 lg:flex", replie ? "w-[68px]" : "w-[248px]")}>
        {marque(replie)}
        {menu(replie)}
      </aside>

      {/* Tiroir : tablettes et téléphones. */}
      <Dialog.Root open={tiroir} onOpenChange={setTiroir}>
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 z-40 bg-texte/40 lg:hidden" />
          <Dialog.Content className="fixed inset-y-0 left-0 z-50 flex w-[280px] max-w-[85vw] flex-col bg-marine text-white shadow-2xl focus:outline-none lg:hidden">
            <Dialog.Title className="sr-only">Menu</Dialog.Title>
            <Dialog.Description className="sr-only">Navigation de l&apos;application</Dialog.Description>
            <div className="flex items-center justify-between pr-3">
              {marque(false)}
              <Dialog.Close aria-label="Fermer le menu" className="cursor-pointer rounded-lg p-2 text-white/70 hover:bg-white/10 hover:text-white"><X size={18} /></Dialog.Close>
            </div>
            {menu(false)}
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
          <button type="button" onClick={basculer} aria-label={replie ? "Déplier le menu" : "Replier le menu"} title={replie ? "Déplier le menu" : "Replier le menu"}
            className="-ml-2 hidden cursor-pointer rounded-lg p-2 text-secondaire hover:bg-neutre-fond hover:text-texte lg:block">
            {replie ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
          </button>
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

      {/* Barre du bas sur téléphone : le tableau de bord, deux entrées de la fonction, « Mes tâches » et « Plus » pour le menu complet. */}
      <nav aria-label="Navigation rapide" style={{ gridTemplateColumns: `repeat(${raccourcisPour(user).length + 1}, minmax(0, 1fr))` }}
        className="fixed inset-x-0 bottom-0 z-30 grid border-t border-bordure bg-white px-1 pt-1.5 pb-[max(env(safe-area-inset-bottom),8px)] md:hidden">
        {raccourcisPour(user).map((m) => (
          <Link key={m.id} href={m.href} aria-current={actif(m.href) ? "page" : undefined}
            className={cn("relative flex min-h-12 flex-col items-center justify-center gap-0.5 rounded-lg text-[11px] leading-tight",
              actif(m.href) ? "font-bold text-marine" : "font-semibold text-secondaire")}>
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={actif(m.href) ? 2.2 : 1.8} strokeLinecap="round" strokeLinejoin="round" aria-hidden>
              <path d={m.icon} />
            </svg>
            <span className="max-w-full truncate px-0.5">{m.id === "tdb" ? "Accueil" : m.label}</span>
            {aTraiter[m.id] > 0 && (
              <span className="absolute left-1/2 top-0.5 ml-1.5 min-w-[18px] rounded-full bg-gaine px-1 py-0.5 text-center font-display text-[10px] font-bold leading-none text-marine">
                {aTraiter[m.id] > 99 ? "99+" : aTraiter[m.id]}<span className="sr-only"> à traiter</span>
              </span>
            )}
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
