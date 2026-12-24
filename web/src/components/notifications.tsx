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

type Avis = { id: string; genre: "a_tour" | "a_valider" | "affecte" | "refus_bct" | "plans_renvoyes" | "remarque" | "dessin" | "alerte" | "message" | "informations" | "tache"; le: string; titre: string; texte: string; par: string | null; lien: string; lu?: boolean; commercial?: boolean;
  /** Date limite du planning ou d'une tâche : proche ou dépassée. */
  niveau?: "proche" | "retard" | null;
};
type Reponse = { maintenant: string; items: Avis[] };

/** Intervalle de relecture, en millisecondes. */
const PERIODE = 60_000;
/** Sources des avis : /api/notifications/<nom>. */
const SOURCES = ["etapes", "commercial", "ecarts", "messages", "planning", "informations", "taches", "messagerie"];
const cleVu = (userId: string) => `progix-notifications-vu-${userId}`;

function lire(cle: string) { try { return localStorage.getItem(cle); } catch { return null; } }
function ecrire(cle: string, v: string) { try { localStorage.setItem(cle, v); } catch { /* stockage indisponible */ } }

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
    // Étapes des projets, activité commerciale, hausses de prix de la pré-exécution (2026-12-17), messages non lus des projets (2026-12-22),
    // planning des demandes et informations reçues des clients (2026-12-23), tâches et messagerie (2026-12-24).
    const lues = await Promise.all((seule ? [seule] : SOURCES).map(async (nom) => {
      const r = await api<Reponse>(`/notifications/${nom}`).catch(() => null);
      // La conversation ouverte à l'écran ne prévient pas : elle se lit déjà.
      if (r) sources.current[nom] = nom === "commercial" ? r.items.map((a) => ({ ...a, commercial: true })) : r.items.filter((a) => !avisALEcran(a.lien));
      return r !== null;
    }));
    if (!lues.some(Boolean)) return;
    const items = Object.values(sources.current).flat().sort((a, b) => (a.le < b.le ? 1 : -1));
    setAvis(items);
    // Première lecture de la session : ce qui existe déjà ne sonne pas, seuls les avis apparus ensuite déclenchent une notification.
    if (dejaMontres.current === null) { if (!seule) dejaMontres.current = new Set(items.map((a) => a.id)); return; }
    const nouveaux = items.filter((a) => !dejaMontres.current!.has(a.id));
    nouveaux.forEach((a) => dejaMontres.current!.add(a.id));
    if (typeof Notification !== "undefined" && Notification.permission === "granted")
      for (const a of nouveaux.slice(0, 5).reverse()) await afficher(a, ouvrir);
  }, [ouvrir]);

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

  // Demande du planning affectée, envoyée ou dont la date change : ses avis suivent aussitôt.
  useActualisation(["type:DemandePlanning"], () => void relire("planning"), { delai: 1200, forcer: true });

  // Informations envoyées par un client, ou traitées ici ou ailleurs.
  useActualisation(["type:ReceptionInformations", "type:Partenaire"], () => void relire("informations"), { delai: 1200, forcer: true });

  // Un avis commercial lu (ouvert ou « tout lu ») ne compte plus, même s'il est plus récent que la dernière ouverture de la cloche.
  const nonLu = (a: Avis) => (!vu || a.le > vu) && !a.lu;
  const nonLus = avis.filter(nonLu).length;
  // Tâche confiée, commentée, terminée, ou ouverte dans une autre fenêtre (2026-12-24) : le serveur ne prévient que ses personnes.
  useActualisation(["type:Tache", "type:LectureTache"], () => void relire("taches"), { delai: 1200, forcer: true });

  // Message entre utilisateurs, ou conversation lue ici ou ailleurs (2026-12-24) : le serveur ne prévient que les participants.
  useActualisation(["type:Conversation", "type:LectureConversation"], () => void relire("messagerie"), { delai: 1000, forcer: true });

  const marquerVus = () => { const t = new Date().toISOString(); ecrire(cleVu(userId), t); setVu(t); };
  const ouvrirAvis = (a: Avis) => {
    if (a.commercial && !a.lu) {
      setAvis((l) => l.map((x) => (x.id === a.id ? { ...x, lu: true } : x)));
      api(`/notifications/commercial/${a.id}/lu`, { method: "POST" }).catch(() => undefined);
    }
    ouvrir(a.lien);
  };
  // « Tout marquer comme lu » : les avis commerciaux sont marqués lus sur le serveur, les avis d'étapes par la date de dernière consultation.
  const toutLu = () => {
    marquerVus();
    if (avis.some((a) => a.commercial && !a.lu)) {
      setAvis((l) => l.map((x) => (x.commercial ? { ...x, lu: true } : x)));
      api("/notifications/commercial/tout-lu", { method: "POST" }).catch(() => undefined);
    }
  };
  const activer = async () => setPermission(await Notification.requestPermission());
  const Icone = permission === "granted" ? (nonLus > 0 ? BellRing : Bell) : BellOff;

  return (
    <Dialog.Root onOpenChange={(o) => { if (!o) marquerVus(); }}>
      <Dialog.Trigger asChild>
        <button type="button" aria-label={nonLus > 0 ? `Notifications : ${nonLus} nouvelle${nonLus > 1 ? "s" : ""}` : "Notifications"} title="Notifications"
          className="relative cursor-pointer rounded-lg p-2 text-secondaire hover:bg-neutre-fond hover:text-texte md:p-[9px] md:text-white md:hover:bg-white/10 md:hover:text-white">
          <Icone size={20} aria-hidden className="md:h-[18px] md:w-[18px]" />
          {nonLus > 0 && <span className="absolute -right-0.5 -top-0.5 rounded-full bg-gaine px-1.5 py-0.5 font-display text-[11px] font-bold leading-none text-marine">{nonLus > 9 ? "9+" : nonLus}</span>}
        </button>
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40" />
        <Dialog.Content className="fixed right-3 top-[60px] z-50 w-[min(94vw,400px)] rounded-xl border border-bordure bg-white shadow-xl focus:outline-none md:right-6 md:top-[56px]">
          <div className="border-b border-bordure px-4 py-3">
            <div className="flex items-center justify-between gap-3">
              <Dialog.Title className="text-[15px] font-bold">Notifications</Dialog.Title>
              {nonLus > 0 && (
                <button type="button" onClick={toutLu} className="cursor-pointer text-[12px] font-semibold text-marine hover:underline">Tout marquer comme lu</button>
              )}
            </div>
            <Dialog.Description className="text-[12px] text-secondaire">Les étapes et validations qui attendent votre fonction, la suite donnée aux plans d&apos;exécution, les remarques de vos dalles, vos nouvelles affectations et les messages non lus de vos projets, depuis sept jours ; vos conversations non lues ; les dates d&apos;envoi proches ou dépassées du planning ; les informations reçues des clients, tant qu&apos;elles restent à traiter ; vos tâches confiées, commentées, terminées, ou à faire sans attendre.</Dialog.Description>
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
          <ul className="max-h-[60vh] overflow-y-auto">
            {avis.map((a) => (
              <li key={a.id} className="border-b border-bordure last:border-0">
                <Dialog.Close asChild>
                  <button type="button" onClick={() => ouvrirAvis(a)} className={cn("block w-full cursor-pointer px-4 py-3 text-left hover:bg-fond", nonLu(a) && "bg-orange-fond/40")}>
                    {a.niveau && <Badge ton={a.niveau === "retard" ? "rouge" : "orange"} className="mb-1">{a.niveau === "retard" ? "En retard" : "Dans les 24 h"}</Badge>}
                    <div className="text-[13px] font-bold break-words text-marine">{a.titre}</div>
                    <div className="text-[13px]">{a.texte}</div>
                    <div className="mt-0.5 text-[12px] text-secondaire">{formatDateHeure(a.le)}{a.par ? ` · ${a.par}` : ""}</div>
                  </button>
                </Dialog.Close>
              </li>
            ))}
          </ul>
          {avis.length === 0 && <p className="px-4 py-8 text-center text-[13px] text-secondaire">Aucune étape, affectation ni message nouveau depuis sept jours, aucune date d&apos;envoi à surveiller, aucune information client à traiter et aucune tâche à signaler.</p>}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
