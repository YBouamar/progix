"use client";

import { Fragment, useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import { ArrowDown, MessageCircle, Send, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { OUVRIR_MESSAGERIE, useActualisation } from "@/lib/temps-reel";
import { cn, formatDateHeure, initiales } from "@/lib/utils";
import { Button } from "@/components/ui/button";

type Trace = { action: string; ancienTexte: string; par: string; date: string };
type Message = {
  id: string; auteur: string; role: string; date: string; texte: string | null;
  supprime: boolean; supprimePar: string | null; supprimeLe: string | null;
  modifiePar: string | null; modifieLe: string | null;
  /** Modifiable par la personne connectée : son message, qui n'est pas une trace automatique. */
  mienne: boolean;
  /** Supprimable : son message, ou celui de n'importe qui pour le directeur. */
  supprimable: boolean; deMoi: boolean; systeme: boolean; historique: Trace[];
};
type Lecture = { nonLus: number; luLe: string };

const TEXTE_MAX = 4000;
const jour = (iso: string) => new Date(iso).toLocaleDateString("fr-FR", { weekday: "long", day: "numeric", month: "long", year: "numeric" });
const heure = (iso: string) => new Date(iso).toLocaleTimeString("fr-FR", { hour: "2-digit", minute: "2-digit" });

/** Premier message non lu : on remonte le fil du nombre de non-lus compté par le serveur (messages des autres, non supprimés). */
function premierNonLu(messages: Message[], nonLus: number) {
  let reste = nonLus, id: string | null = null;
  for (let i = messages.length - 1; i >= 0 && reste > 0; i--) if (!messages[i].deMoi && !messages[i].supprime) { id = messages[i].id; reste--; }
  return id;
}

/**
 * Messagerie du projet (décidée le 2026-12-22) : bulle flottante en bas à droite de la fiche, sur tous les onglets, avec le nombre de messages non lus.
 * Le fil reçoit les messages en direct sans recharger la page ni effacer le texte en cours. Le contenu du fil est marqué lu quand il est à l'écran.
 */
export function MessagerieProjet({ projetId, titre, ecriture, ouvertAuDepart }: { projetId: string; titre: string; ecriture: boolean; ouvertAuDepart?: boolean }) {
  const { user } = useAuth();
  const [ouvert, setOuvert] = useState(false);
  const [nonLus, setNonLus] = useState(0);
  const [messages, setMessages] = useState<Message[] | null>(null);
  // Séparateur « Nouveaux messages » : posé à l'ouverture, ou au premier message arrivé pendant que la page était en arrière-plan.
  const [repere, setRepere] = useState<string | null>(null);
  const [texte, setTexte] = useState("");
  const [edition, setEdition] = useState<{ id: string; texte: string } | null>(null);
  const [historique, setHistorique] = useState<string | null>(null);
  const [erreur, setErreur] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [plusBas, setPlusBas] = useState(false);
  const fil = useRef<HTMLDivElement>(null);
  const champ = useRef<HTMLTextAreaElement>(null);
  const bulle = useRef<HTMLButtonElement>(null);
  const enBas = useRef(true);
  const ouvertRef = useRef(false);
  const base = `/projets/${projetId}/remarques`;
  const lecture = `/messagerie/${projetId}`;

  const compter = useCallback(() => { api<Lecture>(lecture).then((r) => setNonLus(r.nonLus)).catch(() => undefined); }, [lecture]);
  useEffect(() => { compter(); }, [compter]);

  /** Relit le fil ; le marque lu jusqu'au dernier message reçu s'il est à l'écran, sinon garde les non-lus. */
  const relire = useCallback(async (ouverture: boolean) => {
    try {
      const [l, liste] = await Promise.all([api<Lecture>(lecture), api<Message[]>(base)]);
      const ordre = [...liste].reverse();
      setMessages(ordre);
      const visible = ouvertRef.current && document.visibilityState === "visible";
      if (ouverture || !visible) setRepere((r) => (ouverture ? premierNonLu(ordre, l.nonLus) : r ?? premierNonLu(ordre, l.nonLus)));
      if (visible && l.nonLus > 0) {
        const apres = await api<Lecture>(`${lecture}/lu`, { method: "POST", body: JSON.stringify({ jusqua: ordre[ordre.length - 1]?.date ?? null }) }, { garderSaisie: true });
        setNonLus(apres.nonLus);
      } else setNonLus(l.nonLus);
      setErreur("");
    } catch { setErreur("Les messages n'ont pas pu être chargés."); }
  }, [base, lecture]);

  const ouvrir = useCallback(() => { ouvertRef.current = true; enBas.current = true; setOuvert(true); void relire(true); }, [relire]);
  const fermer = useCallback(() => { ouvertRef.current = false; setOuvert(false); setRepere(null); setEdition(null); setHistorique(null); bulle.current?.focus(); }, []);
  useEffect(() => { if (ouvertAuDepart) ouvrir(); }, [ouvertAuDepart, ouvrir]);
  useEffect(() => {
    const surDemande = () => { if (!ouvertRef.current) ouvrir(); };
    window.addEventListener(OUVRIR_MESSAGERIE, surDemande);
    return () => window.removeEventListener(OUVRIR_MESSAGERIE, surDemande);
  }, [ouvrir]);

  // Messages en direct, d'une autre personne ou d'une autre fenêtre ; une lecture faite ailleurs par la même personne remet la pastille à jour.
  useActualisation((s) => (s.includes(`projet:${projetId}`) && s.includes("type:Remarque")) || (!!user && s.includes(`lecture:${user.id}:${projetId}`)),
    () => { if (ouvertRef.current) void relire(false); else compter(); }, { delai: 150, forcer: true });
  // De retour sur la page, le fil ouvert est lu.
  useEffect(() => {
    const auRetour = () => { if (document.visibilityState === "visible" && ouvertRef.current) void relire(false); };
    document.addEventListener("visibilitychange", auRetour);
    return () => document.removeEventListener("visibilitychange", auRetour);
  }, [relire]);
  useEffect(() => {
    if (!ouvert) return;
    // Sur ordinateur, on écrit aussitôt ; sur téléphone, le clavier ne s'ouvre pas d'office.
    if (window.matchMedia("(pointer: fine)").matches) champ.current?.focus();
    const touche = (e: KeyboardEvent) => { if (e.key === "Escape" && !document.querySelector("[role=dialog][data-state=open]")) fermer(); };
    document.addEventListener("keydown", touche);
    return () => document.removeEventListener("keydown", touche);
  }, [ouvert, fermer]);

  // Le fil suit les nouveaux messages si l'on est en bas ; plus haut, un bouton y ramène.
  const dernier = messages?.[messages.length - 1]?.id;
  useLayoutEffect(() => {
    const el = fil.current;
    if (!el || !ouvert) return;
    if (enBas.current) { el.scrollTop = el.scrollHeight; setPlusBas(false); } else setPlusBas(true);
  }, [dernier, ouvert]);
  const allerEnBas = () => { const el = fil.current; if (el) { enBas.current = true; el.scrollTop = el.scrollHeight; setPlusBas(false); } };

  async function envoyer() {
    const t = texte.trim();
    if (!t || envoi) return;
    setEnvoi(true); setErreur("");
    try {
      const r = await api<Message>(base, { method: "POST", body: JSON.stringify({ texte: t }) }, { garderSaisie: true });
      enBas.current = true;
      setMessages((l) => (l?.some((m) => m.id === r.id) ? l : [...(l ?? []), r]));
      // Seul le texte envoyé s'efface : ce qui a été tapé pendant l'envoi reste.
      setTexte((x) => (x.trim() === t ? "" : x));
      setRepere(null);
    } catch (e) {
      setErreur(e instanceof ApiError ? e.message : "Envoi impossible.");
    } finally { setEnvoi(false); champ.current?.focus(); }
  }

  async function corriger(id: string, nouveau: string | null) {
    setErreur("");
    try {
      const r = await api<Message>(`${base}/${id}`, nouveau === null ? { method: "DELETE" } : { method: "PUT", body: JSON.stringify({ texte: nouveau }) }, { garderSaisie: true });
      setMessages((l) => (l ?? []).map((m) => (m.id === r.id ? r : m)));
      setEdition(null);
    } catch (e) { setErreur(e instanceof ApiError ? e.message : "Action impossible."); }
  }

  if (!ouvert) {
    return (
      <button ref={bulle} type="button" onClick={ouvrir} title="Messages du projet"
        aria-label={nonLus > 0 ? `Messages du projet, ${nonLus} non lu${nonLus > 1 ? "s" : ""}` : "Messages du projet"}
        className="fixed bottom-[calc(76px+max(env(safe-area-inset-bottom),8px))] right-4 z-30 flex h-14 w-14 cursor-pointer items-center justify-center rounded-full bg-marine text-white shadow-lg transition-colors hover:bg-marine-fonce md:bottom-6 md:right-6">
        <MessageCircle size={26} aria-hidden />
        {nonLus > 0 && (
          <span data-non-lus={nonLus} className="absolute -right-1 -top-1 flex h-6 min-w-6 items-center justify-center rounded-full border-2 border-white bg-rouge-vif px-1 font-display text-[12px] font-bold leading-none">
            {nonLus > 99 ? "99+" : nonLus}
          </span>
        )}
      </button>
    );
  }

  return (
    // Fenêtre non bloquante : la fiche reste utilisable à côté. « data-sans-saisie » : un message en cours ne retient pas l'actualisation de la fiche.
    <section role="region" aria-label="Messages du projet" data-sans-saisie
      className="fixed inset-0 z-40 flex flex-col bg-white md:inset-auto md:bottom-6 md:right-6 md:h-[min(620px,calc(100vh-112px))] md:w-[400px] md:overflow-hidden md:rounded-2xl md:border md:border-bordure md:shadow-2xl">
      <header className="flex items-center gap-3 bg-marine px-4 py-3 text-white">
        <MessageCircle size={20} aria-hidden className="shrink-0" />
        <div className="min-w-0 flex-1">
          <h3 className="text-[15px] font-bold leading-tight">Messages du projet</h3>
          <div className="truncate text-[12px] text-white/75">{titre}</div>
        </div>
        <button type="button" onClick={fermer} aria-label="Fermer les messages" className="flex h-10 w-10 cursor-pointer items-center justify-center rounded-lg hover:bg-white/15"><X size={20} /></button>
      </header>

      <div className="relative min-h-0 flex-1">
        <div ref={fil} aria-live="polite" onScroll={(e) => { const el = e.currentTarget; enBas.current = el.scrollHeight - el.scrollTop - el.clientHeight < 60; if (enBas.current) setPlusBas(false); }}
          className="h-full space-y-2 overflow-y-auto bg-fond px-3 py-4">
          {messages === null && !erreur && <p className="py-10 text-center text-[13px] text-secondaire">Chargement des messages...</p>}
          {messages?.length === 0 && <p className="py-10 text-center text-[13px] text-secondaire">Aucun message pour l&apos;instant.{ecriture && " Écrivez le premier : toute l'équipe du projet le verra."}</p>}
          {messages?.map((m, i) => {
            const precedent = messages[i - 1];
            const nouveauJour = !precedent || jour(precedent.date) !== jour(m.date);
            // Messages rapprochés d'une même personne : le nom ne se répète pas.
            const suite = !nouveauJour && precedent && !precedent.systeme && precedent.auteur === m.auteur && repere !== m.id && +new Date(m.date) - +new Date(precedent.date) < 5 * 60_000;
            return (
              <Fragment key={m.id}>
                {nouveauJour && <div className="py-1 text-center text-[11.5px] font-semibold text-secondaire first-letter:uppercase">{jour(m.date)}</div>}
                {repere === m.id && (
                  <div role="separator" className="flex items-center gap-2 py-1 text-[11.5px] font-bold text-rouge-texte">
                    <span className="h-px flex-1 bg-rouge-vif/40" />Nouveaux messages<span className="h-px flex-1 bg-rouge-vif/40" />
                  </div>
                )}
                {m.systeme ? (
                  <div className="mx-auto max-w-[92%] rounded-lg border border-bordure bg-white px-3 py-1.5 text-center text-[12px] text-secondaire">
                    <span className="break-words">{m.texte}</span>
                    <div className="text-[11px] text-attenue">{m.auteur} · {heure(m.date)}</div>
                  </div>
                ) : (
                  <div className={cn("flex items-end gap-2", m.deMoi && "flex-row-reverse")}>
                    {!m.deMoi && (
                      <span aria-hidden title={m.auteur} className={cn("flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-marine/10 font-display text-[11px] font-bold text-marine", suite && "invisible")}>{initiales(m.auteur)}</span>
                    )}
                    <div className={cn("max-w-[80%]", edition?.id === m.id && "w-full max-w-full")}>
                      {!suite && !m.deMoi && <div className="mb-0.5 px-1 text-[12px]"><span className="font-semibold">{m.auteur}</span> <span className="text-attenue">· {m.role}</span></div>}
                      {edition?.id === m.id ? (
                        <div className="rounded-2xl border border-marine bg-white p-2">
                          <textarea rows={3} autoFocus maxLength={TEXTE_MAX} aria-label="Modifier le message" value={edition.texte} onChange={(e) => setEdition({ id: m.id, texte: e.target.value })}
                            className="w-full resize-none rounded-lg px-2 py-1 text-[14px] max-md:text-[16px] focus:outline-none" />
                          <div className="flex justify-end gap-2">
                            <Button size="sm" variant="outline" onClick={() => setEdition(null)}>Annuler</Button>
                            <Button size="sm" disabled={!edition.texte.trim()} onClick={() => corriger(m.id, edition.texte)}>Enregistrer</Button>
                          </div>
                        </div>
                      ) : (
                        <div className={cn("rounded-2xl px-3 py-2 text-[14px] leading-snug", m.supprime ? "border border-dashed border-bordure-forte bg-transparent italic text-secondaire" : m.deMoi ? "rounded-br-md bg-marine text-white" : "rounded-bl-md border border-bordure bg-white")}>
                          <span className="whitespace-pre-line break-words">{m.supprime ? "Message supprimé." : m.texte}</span>
                        </div>
                      )}
                      <div className={cn("mt-0.5 flex flex-wrap items-center gap-x-2 px-1 text-[11px] text-attenue", m.deMoi && "justify-end")}>
                        <span title={formatDateHeure(m.date)}>{heure(m.date)}</span>
                        {/* Message supprimé : son texte n'est envoyé qu'au chef de projet et au directeur. */}
                        {(m.supprime || m.modifieLe) && m.historique.length > 0 && (
                          <button type="button" aria-expanded={historique === m.id} onClick={() => setHistorique(historique === m.id ? null : m.id)} className="cursor-pointer underline">{m.supprime ? "supprimé" : "modifié"}</button>
                        )}
                        {m.supprimable && !m.supprime && ecriture && edition?.id !== m.id && (
                          <>
                            {m.mienne && <button type="button" onClick={() => setEdition({ id: m.id, texte: m.texte ?? "" })} className="cursor-pointer font-semibold text-secondaire hover:text-marine">Modifier</button>}
                            <button type="button" onClick={() => corriger(m.id, null)} className="cursor-pointer font-semibold text-secondaire hover:text-rouge-texte">Supprimer</button>
                          </>
                        )}
                      </div>
                      {historique === m.id && m.historique.length > 0 && (
                        <ul className="mt-1 space-y-1 rounded-lg bg-white px-3 py-2 text-[12px] text-secondaire">
                          {m.historique.map((t, k) => <li key={k}>{t.action === "suppression" ? "Supprimé" : "Modifié"} par {t.par} le {formatDateHeure(t.date)}. Texte d&apos;avant : {t.ancienTexte}</li>)}
                        </ul>
                      )}
                    </div>
                  </div>
                )}
              </Fragment>
            );
          })}
        </div>
        {plusBas && (
          <button type="button" onClick={allerEnBas} className="absolute bottom-3 left-1/2 flex -translate-x-1/2 cursor-pointer items-center gap-1.5 rounded-full bg-marine px-3 py-1.5 text-[12px] font-semibold text-white shadow-lg">
            <ArrowDown size={14} aria-hidden />Message plus récent
          </button>
        )}
      </div>

      {erreur && <div role="alert" className="border-t border-bordure bg-rouge-fond px-4 py-2 text-[13px] text-rouge-texte">{erreur}</div>}
      {ecriture ? (
        <form onSubmit={(e) => { e.preventDefault(); void envoyer(); }} className="flex items-end gap-2 border-t border-bordure bg-white p-3 pb-[max(env(safe-area-inset-bottom),12px)]">
          <textarea ref={champ} rows={2} maxLength={TEXTE_MAX} aria-label="Votre message" placeholder="Votre message" value={texte} onChange={(e) => setTexte(e.target.value)}
            onKeyDown={(e) => { if (e.key === "Enter" && !e.shiftKey && !e.nativeEvent.isComposing && window.matchMedia("(pointer: fine)").matches) { e.preventDefault(); void envoyer(); } }}
            className="max-h-32 min-h-11 flex-1 resize-none rounded-xl border border-bordure-forte px-3 py-2 text-[14px] focus:border-marine focus:outline-none focus:ring-2 focus:ring-marine/15 max-md:text-[16px]" />
          <Button type="submit" size="icon" className="h-11 w-11 shrink-0 rounded-full" disabled={envoi || !texte.trim()} aria-label="Envoyer"><Send size={18} /></Button>
        </form>
      ) : <p className="border-t border-bordure bg-white px-4 py-3 text-[13px] text-secondaire">Lecture seule : vous ne pouvez pas écrire dans ce fil.</p>}
    </section>
  );
}
