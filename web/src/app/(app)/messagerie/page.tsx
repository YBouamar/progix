"use client";

import { Suspense, useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { MessagesSquare } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { envoyerFichier } from "@/lib/fichiers";
import { useActualisation } from "@/lib/temps-reel";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Fil, type FilRef } from "./fil";
import { NouveauGroupe } from "./groupe";
import { Liste } from "./liste";
import { Saisie } from "./saisie";
import { cleCible, FICHIERS_MAX, routeEnvoi, VIDE, type Brouillon, type Cible, type Envoi, type Ligne, type Personne, type Piece } from "./types";

/** L'adresse porte la conversation ouverte (?c=...) ou la personne à qui l'on n'a pas encore écrit (?avec=...) : la cloche s'en sert. */
export default function MessageriePage() {
  return <Suspense fallback={null}><Messagerie /></Suspense>;
}

/** Ordinateur : le cadre va jusqu'en bas de l'écran. Les barres du menu changent de hauteur avec la largeur et les droits : leur bas se mesure. */
function useHauteurRestante() {
  const ref = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const mesurer = () => { const n = ref.current; if (n) n.style.setProperty("--haut", `${Math.round(n.getBoundingClientRect().top + window.scrollY)}px`); };
    mesurer();
    const o = new ResizeObserver(mesurer);
    const barres = document.querySelector("header");
    if (barres) o.observe(barres);
    return () => o.disconnect();
  }, []);
  return ref;
}

/**
 * Sur téléphone, la conversation occupe l'écran entre l'en-tête et la barre du bas ; clavier ouvert, elle suit la partie encore visible de
 * l'écran, zone de saisie juste au-dessus du clavier.
 */
function useClavier(actif: boolean) {
  const [zone, setZone] = useState<{ top: number; height: number } | null>(null);
  useEffect(() => {
    const v = window.visualViewport;
    if (!actif || !v) { setZone(null); return; }
    const mesurer = () => setZone(window.innerWidth < 768 && window.innerHeight - v.height > 120 && v.scale < 1.05 ? { top: v.offsetTop, height: v.height } : null);
    mesurer();
    v.addEventListener("resize", mesurer);
    v.addEventListener("scroll", mesurer);
    return () => { v.removeEventListener("resize", mesurer); v.removeEventListener("scroll", mesurer); };
  }, [actif]);
  return zone;
}

function Messagerie() {
  const { user } = useAuth();
  const router = useRouter();
  const params = useSearchParams();
  const c = params.get("c"), avec = c ? null : params.get("avec");
  const [lignes, setLignes] = useState<Ligne[] | null>(null);
  const [personnes, setPersonnes] = useState<Personne[] | null>(null);
  const [erreur, setErreur] = useState("");
  const [groupe, setGroupe] = useState(false);
  const [perdue, setPerdue] = useState<string | null>(null);
  const fil = useRef<FilRef>(null);

  const charger = useCallback(async () => {
    try { setLignes(await api<Ligne[]>("/conversations")); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError ? e.message : "Chargement impossible."); }
  }, []);
  useEffect(() => { void charger(); api<Personne[]>("/conversations/personnes").then(setPersonnes).catch(() => setErreur("La liste des utilisateurs n'a pas pu être chargée.")); }, [charger]);
  useActualisation(["type:Conversation", "type:LectureConversation"], () => void charger(), { delai: 250, forcer: true });

  // Messages en préparation et en cours d'envoi, par conversation : changer de conversation ne les perd pas. Rien n'est gardé sur l'appareil.
  const [brouillons, setBrouillons] = useState<Record<string, Brouillon>>({});
  const [envois, setEnvois] = useState<Record<string, Envoi[]>>({});
  /** Brouillon écrit pour une personne, passé à la conversation née entre-temps : un dépôt encore en cours l'y retrouve. */
  const suivi = useRef<Record<string, string>>({});
  const modifier = useCallback((k0: string, f: (b: Brouillon) => Brouillon) => setBrouillons((x) => { const k = suivi.current[k0] ?? k0; return { ...x, [k]: f(x[k] ?? VIDE) }; }), []);
  const changerEnvois = useCallback((k: string, f: (e: Envoi[]) => Envoi[]) => setEnvois((x) => ({ ...x, [k]: f(x[k] ?? []) })), []);

  const ouvrir = useCallback((cible: Cible | null, remplacer = false) => {
    setPerdue(null);
    const adresse = !cible ? "/messagerie" : "conversation" in cible ? `/messagerie?c=${cible.conversation}` : `/messagerie?avec=${cible.personne}`;
    router[remplacer ? "replace" : "push"](adresse, { scroll: false });
  }, [router]);
  // Une conversation existe déjà avec cette personne (créée par elle entre-temps, ou adresse gardée) : c'est elle qui s'ouvre.
  const existante = avec ? lignes?.find((l) => l.autre?.id === avec)?.id : undefined;
  /** Le premier message d'un échange fait passer de la personne à la conversation : le texte commencé suit. */
  const passerA = useCallback((personne: string, conversation: string) => {
    const de = cleCible({ personne }), vers = cleCible({ conversation });
    suivi.current[de] = vers;
    setBrouillons((x) => (x[de] && !x[vers]?.texte && !x[vers]?.pieces.length ? { ...x, [vers]: x[de], [de]: VIDE } : x));
    ouvrir({ conversation }, true);
  }, [ouvrir]);
  useEffect(() => { if (avec && existante) passerA(avec, existante); }, [avec, existante, passerA]);

  const cible: Cible | null = c ? { conversation: c } : avec ? { personne: avec } : null;
  const cle = cible ? cleCible(cible) : "";
  const cleOuverte = useRef(cle);
  cleOuverte.current = cle;
  const brouillon = brouillons[cle] ?? VIDE;

  /** File d'envoi d'une conversation : un message après l'autre, dans l'ordre écrit. */
  const files = useRef<Record<string, Promise<void>>>({});
  const transmettre = useCallback((vers: Cible, e: Envoi) => {
    const k = cleCible(vers);
    changerEnvois(k, (l) => (l.some((x) => x.cle === e.cle) ? l.map((x) => (x.cle === e.cle ? { ...e, echec: undefined } : x)) : [...l, e]));
    files.current[k] = (files.current[k] ?? Promise.resolve()).then(async () => {
      try {
        const r = await api<{ conversationId: string }>(routeEnvoi(vers), { method: "POST", body: JSON.stringify({ texte: e.texte, cle: e.cle, depotId: e.depotId }) }, { garderSaisie: true });
        // Le message rejoint le fil avant que sa copie en attente ne s'efface.
        if ("conversation" in vers) { if (cleOuverte.current === k) await fil.current?.nouveautes(); }
        else if (cleOuverte.current === k) passerA(vers.personne, r.conversationId);
        changerEnvois(k, (l) => l.filter((x) => x.cle !== e.cle));
        void charger();
      } catch (x) {
        changerEnvois(k, (l) => l.map((y) => (y.cle === e.cle ? { ...y, echec: x instanceof ApiError ? x.message : "Envoi impossible." } : y)));
      }
    });
  }, [changerEnvois, charger, passerA]);

  function envoyer() {
    if (!cible) return;
    const pieces = brouillon.pieces.filter((p) => p.id);
    transmettre(cible, { cle: crypto.randomUUID(), texte: brouillon.texte.trim(), depotId: pieces.length > 0 ? brouillon.depotId : undefined, fichiers: pieces.map((p) => p.nom), date: new Date().toISOString() });
    setBrouillons((x) => ({ ...x, [cle]: VIDE }));
    fil.current?.suivre();
  }

  async function joindre(fichiers: File[]) {
    if (!cible || fichiers.length === 0) return;
    const k = cle;
    const retenus = fichiers.slice(0, Math.max(0, FICHIERS_MAX - brouillon.pieces.length));
    const nouvelles: Piece[] = retenus.map((f) => ({ cle: crypto.randomUUID(), nom: f.name, taille: f.size, pct: 0 }));
    modifier(k, (b) => ({ ...b, erreur: retenus.length < fichiers.length ? `Un message porte au plus ${FICHIERS_MAX} fichiers.` : undefined, pieces: [...b.pieces, ...nouvelles] }));
    const changer = (p: string, v: Partial<Piece>) => modifier(k, (b) => ({ ...b, pieces: b.pieces.map((x) => (x.cle === p ? { ...x, ...v } : x)) }));
    try {
      // Un dépôt en cours empêche l'envoi : celui du brouillon est encore le bon.
      const depotId = brouillon.depotId ?? (await api<{ id: string }>("/conversations/depots", { method: "POST", body: "{}" }, { garderSaisie: true })).id;
      modifier(k, (b) => ({ ...b, depotId }));
      for (const [i, f] of retenus.entries())
        try { changer(nouvelles[i].cle, { id: (await envoyerFichier<{ id: string }>("messagerie", depotId, undefined, f, undefined, (pct) => changer(nouvelles[i].cle, { pct }))).id }); }
        catch (e) { changer(nouvelles[i].cle, { erreur: e instanceof ApiError ? e.message : "Dépôt impossible." }); }
    } catch (e) {
      const texte = e instanceof ApiError ? e.message : "Dépôt impossible.";
      for (const p of nouvelles) changer(p.cle, { erreur: texte });
    }
  }

  async function retirer(p: string) {
    const piece = brouillon.pieces.find((x) => x.cle === p);
    try { if (piece?.id) await api(`/fichiers/${piece.id}`, { method: "DELETE" }, { garderSaisie: true }); }
    catch (e) { if (!(e instanceof ApiError && e.status === 404)) { modifier(cle, (b) => ({ ...b, erreur: "Ce fichier n'a pas pu être retiré : réessayez." })); return; } }
    modifier(cle, (b) => ({ ...b, erreur: undefined, pieces: b.pieces.filter((x) => x.cle !== p) }));
  }

  // Messages partis alors que la conversation n'existait pas encore : ils s'affichent dans celle qui vient de naître.
  const autre = c ? lignes?.find((l) => l.id === c)?.autre?.id : undefined;
  const cles = autre ? [cleCible({ personne: autre }), cle] : [cle];
  const enAttente = cles.flatMap((k) => envois[k] ?? []);
  const reessayer = (k: string) => {
    const de = cles.find((x) => envois[x]?.some((e) => e.cle === k)), e = enAttente.find((x) => x.cle === k);
    if (de && e && cible) transmettre(de === cle ? cible : { personne: autre! }, e);
  };

  const surPerdue = useCallback(() => { setPerdue(c); void charger(); }, [c, charger]);
  const absente = !!c && perdue === c;
  const personne = avec ? personnes?.find((p) => p.id === avec) ?? null : null;
  const inconnue = !!avec && !!personnes && !!lignes && !personne && !existante;
  const clavier = useClavier(!!cible);
  const cadre = useHauteurRestante();

  return (
    <div ref={cadre} data-sans-saisie className="md:grid md:h-[calc(100dvh-var(--haut,153px)-1.5rem)] md:min-h-[420px] md:grid-cols-[minmax(260px,340px)_minmax(0,1fr)] md:overflow-hidden md:rounded-xl md:border md:border-bordure md:bg-white">
      <aside aria-label="Conversations et utilisateurs" className={cn("flex min-h-0 flex-col border-bordure bg-white max-md:rounded-xl max-md:border md:border-r", cible && "max-md:invisible")}>
        <Liste lignes={lignes} personnes={personnes} ouverte={c} avec={avec} erreur={erreur}
          onConversation={(id) => ouvrir({ conversation: id })} onPersonne={(id) => ouvrir({ personne: id })} onGroupe={() => setGroupe(true)} />
      </aside>
      <div style={clavier ? { top: clavier.top, height: clavier.height, bottom: "auto" } : undefined}
        className={cn("flex min-h-0 min-w-0 flex-col bg-white max-md:fixed max-md:inset-x-0 max-md:bottom-[calc(55px+max(env(safe-area-inset-bottom),8px))] max-md:top-14 max-md:z-20", clavier && "max-md:z-40", !cible && "max-md:hidden")}>
        {cible && !absente && !inconnue && user ? (
          <Fil key={cle} ref={fil} id={c} personne={personne} moi={user.id} personnes={personnes ?? []} envois={enAttente} onRetour={() => ouvrir(null, true)} onPerdue={surPerdue}
            onReessayer={reessayer} onAbandonner={(k) => cles.forEach((x) => changerEnvois(x, (l) => l.filter((e) => e.cle !== k)))}>
            <Saisie brouillon={brouillon} onTexte={(texte) => modifier(cle, (b) => ({ ...b, texte, erreur: undefined }))} onFichiers={(f) => void joindre(f)} onRetirer={(p) => void retirer(p)} onEnvoyer={envoyer} />
          </Fil>
        ) : (
          <div className="flex flex-1 flex-col items-center justify-center bg-fond px-6 text-center">
            <MessagesSquare size={36} aria-hidden className="mb-3 text-attenue" />
            {absente || inconnue ? (
              <div role="status">
                <div className="font-display font-bold">{absente ? "Cette conversation n'existe pas, ou elle ne vous est pas ouverte." : "Cette personne n'est pas joignable."}</div>
                <Button variant="outline" className="mt-4 h-11 md:hidden" onClick={() => ouvrir(null, true)}>Retour aux conversations</Button>
              </div>
            ) : (
              <>
                <div className="font-display font-bold">Choisissez une conversation ou une personne</div>
                <div className="max-w-sm text-secondaire">Seuls ses participants lisent une conversation.</div>
              </>
            )}
          </div>
        )}
      </div>
      {groupe && personnes && <NouveauGroupe personnes={personnes} onClose={() => setGroupe(false)} onCree={(id) => { setGroupe(false); void charger(); ouvrir({ conversation: id }); }} />}
    </div>
  );
}
