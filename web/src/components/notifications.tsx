"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { useRouter } from "next/navigation";
import * as Dialog from "@radix-ui/react-dialog";
import { Bell, BellOff, BellRing } from "lucide-react";
import { api } from "@/lib/api";
import { avisALEcran } from "@/lib/messagerie";
import { peutLire, useAuth } from "@/lib/auth";
import { OUVRIR_MESSAGERIE, useActualisation } from "@/lib/temps-reel";
import { cn, formatDateHeure } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";

type Avis = { id: string; genre: "a_tour" | "a_valider" | "affecte" | "refus_bct" | "plans_renvoyes" | "remarque" | "dessin" | "alerte" | "accord" | "message" | "informations" | "tache"; le: string; titre: string; texte: string; par: string | null; lien: string; /** Date limite du planning, d'une étude ou d'une tâche : proche ou dépassée. */ niveau?: "proche" | "retard" | null };
type Reponse = { maintenant: string; items: Avis[] };

/** Intervalle de relecture, en millisecondes. */
const PERIODE = 60_000;
/** Sources des avis : /api/notifications/<nom>. */
const SOURCES = ["etapes", "etudes", "ecarts", "messages", "planning", "informations", "taches", "messagerie"];
const cleVu = (userId: string) => `progix-notifications-vu-${userId}`;

function lire(cle: string) { try { return localStorage.getItem(cle); } catch { return null; } }
function ecrire(cle: string, v: string) { try { localStorage.setItem(cle, v); } catch { /* stockage indisponible */ } }

/**
 * Échéance d'une étude : la veille, le jour même, en retard (2026-12-26). Ces avis naissent à minuit, quand PROGIX est le plus souvent fermé :
 * l'ouverture suivante les annonce, une seule fois par appareil. Les autres avis déjà là à l'ouverture ne sonnent pas.
 */
const estEcheance = (a: Avis) => /-etude-(veille|jour|retard)-/.test(a.id);
const cleAnnoncees = (userId: string) => `progix-notifications-echeances-${userId}`;
const lireAnnoncees = (userId: string) => { try { return new Set(JSON.parse(lire(cleAnnoncees(userId)) ?? "[]") as string[]); } catch { return new Set<string>(); } };

/** Affiche une notification du navigateur ; sur téléphone, elle passe par le service worker. */
async function afficher(a: Avis, ouvrir: (lien: string) => void) {
  const options = { body: a.texte, tag: a.id, icon: "/icone-192.png", data: { lien: a.lien } };
  try {
    const n = new Notification(a.titre, options);
    n.onclick = () => { window.focus(); ouvrir(a.lien); n.close(); };
  } catch {
    const sw = await navigator.serviceWorker?.getRegistration();
    await sw?.showNotification(a.titre, options).catch(() => undefined);
  }
}

/**
 * Cloche de l'en-tête : avis de changement d'étape des sept derniers jours pour la personne connectée,
 * relus toutes les minutes tant que PROGIX est ouvert. Chaque nouvel avis déclenche une notification du navigateur, si elle est autorisée.
 */
export function Notifications({ userId }: { userId: string }) {
  const router = useRouter();
  const { user } = useAuth();
  const chantierSeul = !peutLire(user, "projets") && peutLire(user, "chantier");
  /** Ouvre le lien d'un avis : sur l'onglet et la dalle voulus, y compris quand la fiche du projet est déjà à l'écran. */
  const ouvrir = useCallback((lien: string) => {
    const u = new URL(lien, window.location.origin);
    const projet = /^\/projets\/([^/]+)$/.exec(u.pathname)?.[1], dalle = u.searchParams.get("suivi");
    // Sans le menu Projets, la dalle s'ouvre dans le menu Chantier.
    if (chantierSeul && projet && dalle) { router.push(`/chantier?projet=${projet}&dalle=${dalle}`); return; }
    // Fiche déjà à l'écran : la messagerie s'ouvre sans changer d'onglet.
    if (projet && u.hash === "#messages" && u.pathname === window.location.pathname) { window.dispatchEvent(new Event(OUVRIR_MESSAGERIE)); return; }
    if (u.pathname === window.location.pathname) {
      window.history.pushState(null, "", u.pathname + u.search + u.hash);
      window.dispatchEvent(new HashChangeEvent("hashchange"));
    } else router.push(lien);
  }, [router, chantierSeul]);
  const [avis, setAvis] = useState<Avis[]>([]);
  const [vu, setVu] = useState<string | null>(null);
  const [permission, setPermission] = useState<NotificationPermission | "absente">("default");
  const dejaMontres = useRef<Set<string> | null>(null);

  useEffect(() => {
    setPermission(typeof Notification === "undefined" ? "absente" : Notification.permission);
    setVu(lire(cleVu(userId)));
  }, [userId]);

  // Dernière réponse de chaque source : une panne de l'une ne masque pas les autres, et un message ne fait relire que la messagerie.
  const sources = useRef<Record<string, Avis[]>>({});
  const relire = useCallback(async (seule?: string) => {
    // Étapes des projets, dépassements du devis à valider ou validés (2026-12-25), messages non lus des projets (2026-12-22), planning des demandes (2026-12-23), tâches et messagerie (2026-12-24).
    const lues = await Promise.all((seule ? [seule] : SOURCES).map(async (nom) => {
      const r = await api<Reponse>(`/notifications/${nom}`).catch(() => null);
      // La conversation ouverte à l'écran ne prévient pas : elle se lit déjà.
      if (r) sources.current[nom] = r.items.filter((a) => !avisALEcran(a.lien));
      return r !== null;
    }));
    if (!lues.some(Boolean)) return;
    const items = Object.values(sources.current).flat().sort((a, b) => (a.le < b.le ? 1 : -1));
    setAvis(items);
    // Première lecture de la session : ce qui existe déjà ne sonne pas, sauf les échéances d'étude ; ensuite, chaque avis apparu déclenche une notification.
    const premiere = dejaMontres.current === null;
    if (premiere && seule) return;
    const connus = dejaMontres.current ?? new Set(items.filter((a) => !estEcheance(a)).map((a) => a.id));
    dejaMontres.current = connus;
    const annoncees = lireAnnoncees(userId);
    const nouveaux = items.filter((a) => !connus.has(a.id) && !annoncees.has(a.id));
    items.forEach((a) => connus.add(a.id));
    if (typeof Notification === "undefined" || Notification.permission !== "granted") return;
    if (sources.current.etudes) ecrire(cleAnnoncees(userId), JSON.stringify(sources.current.etudes.filter(estEcheance).map((a) => a.id)));
    // Beaucoup de retards le même jour ne prennent pas la place des autres avis.
    const parPriorite = [...nouveaux.filter((a) => !estEcheance(a) || a.niveau !== "retard"), ...nouveaux.filter((a) => estEcheance(a) && a.niveau === "retard")];
    for (const a of parPriorite.slice(0, 5).reverse()) await afficher(a, ouvrir);
  }, [ouvrir, userId]);

  useEffect(() => {
    dejaMontres.current = null;
    sources.current = {};
    void relire();
    const t = setInterval(() => void relire(), PERIODE);
    return () => clearInterval(t);
  }, [relire, userId]);
  // Un message arrive, ou le fil est lu ici ou ailleurs : la cloche suit aussitôt. Le délai laisse un fil ouvert à l'écran se marquer lu d'abord.
  useActualisation((s) => s.includes("type:Remarque") || s.some((x) => x.startsWith(`lecture:${userId}:`)), () => void relire("messages"), { delai: 1200, forcer: true });

  // Fichiers ou plans validés, renvoyés, envoyés, dessinateur affecté, remarque de dalle (2026-12-24) : les avis d'étape suivent sans attendre la minute.
  useActualisation(["type:Fichier", "type:Dalle", "type:EtapeDalle", "type:VersionPlan", "type:ControlePlans", "type:EnvoiBct", "type:AffectationExecution", "type:RemarqueDalle"], () => void relire("etapes"), { delai: 1500, forcer: true });

  // Pré-exécution qui dépasse le devis, accord donné (2026-12-25).
  useActualisation(["type:EcartExecution", "type:AccordDepassement"], () => void relire("ecarts"), { delai: 1200, forcer: true });

  // Étude d'un projet (2026-12-26) : ingénieur affecté, date fixée, devis accepté.
  useActualisation(["type:Affectation", "type:Projet", "type:DevisEntete"], () => void relire("etudes"), { delai: 1500, forcer: true });

  // Demande du planning affectée, envoyée ou dont la date change : ses avis suivent aussitôt.
  useActualisation(["type:DemandePlanning"], () => void relire("planning"), { delai: 1200, forcer: true });

  // Informations envoyées par un client, ou traitées ici ou ailleurs (2026-12-23).
  useActualisation(["type:ReceptionInformations", "type:Partenaire"], () => void relire("informations"), { delai: 1200, forcer: true });

  // Tâche confiée, commentée, terminée, ou ouverte dans une autre fenêtre (2026-12-24) : le serveur ne prévient que ses personnes.
  useActualisation(["type:Tache", "type:LectureTache"], () => void relire("taches"), { delai: 1200, forcer: true });

  // Message entre utilisateurs, ou conversation lue ici ou ailleurs (2026-12-24) : le serveur ne prévient que les participants.
  useActualisation(["type:Conversation", "type:LectureConversation"], () => void relire("messagerie"), { delai: 1000, forcer: true });

  const nonLus = avis.filter((a) => !vu || a.le > vu).length;
  const marquerVus = () => { const t = new Date().toISOString(); ecrire(cleVu(userId), t); setVu(t); };
  const activer = async () => setPermission(await Notification.requestPermission());
  const Icone = permission === "granted" ? (nonLus > 0 ? BellRing : Bell) : BellOff;

  return (
    <Dialog.Root onOpenChange={(o) => { if (!o) marquerVus(); }}>
      <Dialog.Trigger asChild>
        <button type="button" aria-label={nonLus > 0 ? `Notifications : ${nonLus} nouvelle${nonLus > 1 ? "s" : ""}` : "Notifications"} title="Notifications"
          className="relative cursor-pointer rounded-lg p-2 text-secondaire hover:bg-neutre-fond hover:text-texte">
          <Icone size={20} aria-hidden />
          {nonLus > 0 && <span className="absolute -right-0.5 -top-0.5 rounded-full bg-gaine px-1.5 py-0.5 font-display text-[11px] font-bold leading-none text-marine">{nonLus > 9 ? "9+" : nonLus}</span>}
        </button>
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40" />
        <Dialog.Content className="fixed right-3 top-[60px] z-50 flex max-h-[calc(100dvh-72px)] w-[min(94vw,400px)] flex-col rounded-xl border border-bordure bg-white shadow-xl focus:outline-none lg:right-8">
          <div className="border-b border-bordure px-4 py-3">
            <Dialog.Title className="text-[15px] font-bold">Notifications</Dialog.Title>
            <Dialog.Description className="text-[12px] text-secondaire">Les étapes qui attendent votre fonction, la suite donnée aux plans d&apos;exécution, les dépassements du devis à valider ou validés, les remarques de vos dalles, vos nouvelles affectations et les messages non lus de vos projets, depuis sept jours ; vos conversations non lues ; les dates d&apos;envoi du planning et de livraison des études, proches, dépassées ou à renouveler, un retard d&apos;étude restant affiché jusqu&apos;à la fin de l&apos;étude ; les informations reçues des clients, tant qu&apos;elles restent à traiter ; vos tâches confiées, commentées, terminées, ou à faire sans attendre.</Dialog.Description>
          </div>
          {permission !== "granted" && (
            <div className="border-b border-bordure bg-fond px-4 py-3 text-[13px]">
              {permission === "default" && (
                <div className="flex flex-wrap items-center gap-3">
                  <span className="min-w-[180px] flex-1">Recevez un avis du navigateur à chaque étape qui vous revient et à chaque message, tant que PROGIX est ouvert.</span>
                  <Button size="sm" onClick={activer}>Activer</Button>
                </div>
              )}
              {permission === "denied" && <span>Les notifications sont bloquées pour ce site : autorisez-les dans les réglages du navigateur (cadenas de la barre d&apos;adresse), puis rechargez la page.</span>}
              {permission === "absente" && <span>Ce navigateur n&apos;affiche pas de notifications : les avis restent consultables ici.</span>}
            </div>
          )}
          <ul className="max-h-[60vh] min-h-0 overflow-y-auto">
            {avis.map((a) => (
              <li key={a.id} className="border-b border-bordure last:border-0">
                <Dialog.Close asChild>
                  <button type="button" onClick={() => ouvrir(a.lien)} className={cn("block w-full cursor-pointer px-4 py-3 text-left hover:bg-fond", (!vu || a.le > vu) && "bg-orange-fond/40")}>
                    {a.niveau && <Badge ton={a.niveau === "retard" ? "rouge" : "orange"} className="mb-1">{a.niveau === "retard" ? "En retard" : "Dans les 24 h"}</Badge>}
                    <div className="text-[13px] font-bold text-marine">{a.titre}</div>
                    <div className="text-[13px]">{a.texte}</div>
                    <div className="mt-0.5 text-[12px] text-secondaire">{formatDateHeure(a.le)}{a.par ? ` · ${a.par}` : ""}</div>
                  </button>
                </Dialog.Close>
              </li>
            ))}
          </ul>
          {avis.length === 0 && <p className="px-4 py-8 text-center text-[13px] text-secondaire">Aucune étape, affectation ni message nouveau depuis sept jours, aucune date d&apos;envoi ou de livraison à surveiller, aucune information client à traiter et aucune tâche à signaler.</p>}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
