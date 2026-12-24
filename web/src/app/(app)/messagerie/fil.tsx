"use client";

import { forwardRef, Fragment, useCallback, useEffect, useImperativeHandle, useLayoutEffect, useRef, useState } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { ArrowDown, ArrowLeft, BellOff, Download, Info, X } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { TexteAvecLiens } from "@/lib/liens";
import { signalerConversation } from "@/lib/messagerie";
import { useActualisation } from "@/lib/temps-reel";
import { cn, formatDateHeure, formatTaille } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/modal";
import { FicheGroupe } from "./groupe";
import { Rond } from "./liste";
import { estImage, heure, jour, type Detail, type Envoi, type Joint, type Message, type PageFil, type Personne } from "./types";

const PAGE = 50;

/** Ce que la page demande au fil : relire les nouveautés après un envoi, avant de retirer le message en attente. */
export type FilRef = { nouveautes: () => Promise<void>; suivre: () => void };

/** Vrai si `b` suit `a` de près, de la même personne, le même jour, sans séparateur entre les deux. */
const suitDePres = (a: Message | undefined, b: Message | undefined, separation?: string) => !!a && !!b && !a.evenement && !b.evenement && a.auteurId === b.auteurId
  && separation !== b.id && jour(a.date) === jour(b.date) && +new Date(b.date) - +new Date(a.date) < 5 * 60_000;

function Bulle({ deMoi, attente, children }: { deMoi: boolean; attente?: boolean; children: React.ReactNode }) {
  return <div className={cn("w-fit max-w-full rounded-2xl px-3 py-2 text-[14px] leading-snug", deMoi ? "ml-auto rounded-br-md bg-marine text-white" : "rounded-bl-md border border-bordure bg-white", attente && "opacity-70")}>{children}</div>;
}

/** Fichiers d'un message : les images courantes s'affichent dans un cadre de taille fixe (le fil ne saute pas), le reste se télécharge. */
function Fichiers({ fichiers, deMoi, onImage }: { fichiers: Joint[]; deMoi: boolean; onImage: (f: Joint) => void }) {
  return (
    <div className={cn("flex flex-col gap-1.5", deMoi && "items-end")}>
      {fichiers.map((f) => estImage(f.contentType) ? (
        <button key={f.id} type="button" onClick={() => onImage(f)} aria-label={`Agrandir ${f.nom}`} className="h-44 w-60 max-w-full cursor-pointer overflow-hidden rounded-2xl border border-bordure bg-neutre-fond">
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img src={`/api/fichiers/${f.id}/contenu`} alt={f.nom} className="h-full w-full object-cover" />
        </button>
      ) : (
        <a key={f.id} href={`/api/fichiers/${f.id}/contenu`} download={f.nom} className="flex w-64 max-w-full items-center gap-3 rounded-2xl border border-bordure bg-white px-3 py-2.5 text-texte hover:border-marine">
          <span className="flex h-9 w-11 shrink-0 items-center justify-center rounded-md bg-neutre-fond font-display text-[11px] font-bold text-neutre-texte">{f.nom.includes(".") ? f.nom.split(".").pop()!.slice(0, 4).toUpperCase() : "?"}</span>
          <span className="min-w-0 flex-1">
            <span className="block truncate text-[13px] font-semibold">{f.nom}</span>
            <span className="block text-[12px] text-secondaire">{formatTaille(f.taille)}</span>
          </span>
          <Download size={16} aria-label="Télécharger" className="shrink-0 text-secondaire" />
        </a>
      ))}
    </div>
  );
}

/**
 * Fil d'une conversation, ou d'une personne à qui l'on n'a pas encore écrit (`id` nul). Les messages se lisent par pages en remontant ;
 * les nouveautés arrivent en direct et sont marquées lues quand le bas du fil est à l'écran.
 */
export const Fil = forwardRef<FilRef, {
  id: string | null; personne: Personne | null; moi: string; personnes: Personne[]; envois: Envoi[];
  onRetour: () => void; onPerdue: () => void; onReessayer: (cle: string) => void; onAbandonner: (cle: string) => void; children: React.ReactNode;
}>(function Fil({ id, personne, moi, personnes, envois: partis, onRetour, onPerdue, onReessayer, onAbandonner, children }, ref) {
  const [detail, setDetail] = useState<Detail | null>(null);
  const [messages, setMessages] = useState<Message[] | null>(id ? null : []);
  const [suite, setSuite] = useState(false);
  const [vu, setVu] = useState<number | null>(null);
  /** Dernier message lu avant l'ouverture : le séparateur « Nouveaux messages » se place juste après. */
  const [repere, setRepere] = useState<number | null>(null);
  const [erreur, setErreur] = useState("");
  const [plusBas, setPlusBas] = useState(false);
  const [fiche, setFiche] = useState(false);
  const [aSupprimer, setASupprimer] = useState<Message | null>(null);
  const [image, setImage] = useState<Joint | null>(null);
  const zone = useRef<HTMLDivElement>(null);
  const enBas = useRef(true);
  /** Hauteur sous le premier message affiché, relevée avant d'ajouter des messages plus anciens. */
  const ancre = useRef<number | null>(null);
  const lu = useRef(0);
  const liste = useRef<Message[]>([]);
  const remonte = useRef(false);
  const perdue = useRef(onPerdue);
  perdue.current = onPerdue;

  const poser = useCallback((m: Message[]) => { liste.current = m; setMessages(m); }, []);
  const echec = useCallback((e: unknown) => {
    // Retirée du groupe, ou adresse d'une conversation qui n'est pas la sienne : rien n'en reste à l'écran.
    if (e instanceof ApiError && e.status === 404) { poser([]); perdue.current(); }
    else setErreur(e instanceof ApiError ? e.message : "Chargement impossible.");
  }, [poser]);

  /** Marque lu jusqu'au dernier message affiché, si le bas du fil est sous les yeux. */
  const marquer = useCallback(() => {
    const dernier = liste.current[liste.current.length - 1]?.numero ?? 0;
    if (!id || document.visibilityState !== "visible" || !enBas.current || dernier <= lu.current) return;
    const avant = lu.current;
    lu.current = dernier;
    api(`/conversations/${id}/lue`, { method: "POST", body: JSON.stringify({ jusqua: dernier }) }, { garderSaisie: true }).catch(() => { lu.current = Math.min(lu.current, avant); });
  }, [id]);

  const charger = useCallback(async () => {
    if (!id) return;
    try {
      const [d, p] = await Promise.all([api<Detail>(`/conversations/${id}`), api<PageFil>(`/conversations/${id}/messages?taille=${PAGE}`)]);
      setDetail(d);
      lu.current = p.luNumero;
      const nouveau = p.items.find((m) => m.numero > p.luNumero && !m.deMoi && !m.evenement && !m.supprime);
      setRepere(nouveau ? p.luNumero : null);
      setSuite(p.suite); setVu(p.vuNumero); setErreur("");
      poser(p.items);
    } catch (e) { echec(e); }
  }, [id, poser, echec]);
  useEffect(() => { void charger(); }, [charger]);

  const enCours = useRef<Promise<void> | null>(null);
  const nouveautes = useCallback(async () => {
    if (!id) return;
    // Une relecture à la fois : la suivante attend, puis relit ce qui est arrivé entre-temps.
    while (enCours.current) await enCours.current;
    const travail = (async () => {
      try {
        for (;;) {
          const l = liste.current;
          if (l.length === 0) return;
          const [d, p] = await Promise.all([api<Detail>(`/conversations/${id}`), api<PageFil>(`/conversations/${id}/messages?apres=${l[l.length - 1].numero}&depuis=${l[0].numero}&taille=100`)]);
          const supprimes = new Set(p.supprimes);
          const connus = liste.current;
          setDetail(d); setVu(p.vuNumero); setErreur("");
          if (p.items.length > 0 || connus.some((m) => supprimes.has(m.numero) && !m.supprime))
            poser([...connus.map((m) => (supprimes.has(m.numero) ? { ...m, supprime: true, texte: null, fichiers: [] } : m)), ...p.items]);
          // Arrivé page en arrière-plan, ou plus haut dans le fil : le séparateur le signale.
          if (p.items.some((m) => !m.deMoi && !m.evenement) && (document.visibilityState !== "visible" || !enBas.current)) setRepere((r) => r ?? lu.current);
          if (!p.suite) return;
        }
      } catch (e) { echec(e); }
    })();
    enCours.current = travail;
    await travail;
    enCours.current = null;
  }, [id, poser, echec]);
  useActualisation(id ? [`Conversation:${id}`] : null, () => { if (liste.current.length === 0) void charger(); else void nouveautes(); }, { delai: 120, forcer: true });

  useEffect(() => {
    signalerConversation(id);
    const auRetour = () => { if (document.visibilityState === "visible") marquer(); };
    document.addEventListener("visibilitychange", auRetour);
    return () => { signalerConversation(null); document.removeEventListener("visibilitychange", auRetour); };
  }, [id, marquer]);

  const plusAnciens = useCallback(async () => {
    const premier = liste.current[0];
    if (!id || !premier || remonte.current) return;
    remonte.current = true;
    try {
      const p = await api<PageFil>(`/conversations/${id}/messages?avant=${premier.numero}&taille=${PAGE}`);
      const el = zone.current;
      if (el) ancre.current = el.scrollHeight - el.scrollTop;
      setSuite(p.suite);
      poser([...p.items, ...liste.current]);
    } catch (e) { echec(e); }
    finally { remonte.current = false; }
  }, [id, poser, echec]);

  // Un envoi déjà dans le fil n'y figure pas deux fois, même si la réponse du serveur s'est perdue.
  const envois = partis.filter((e) => !messages?.some((m) => m.cle === e.cle));

  // Place du fil : même message sous les yeux après une remontée ; en bas, il suit les nouveautés ; sinon un bouton y ramène.
  const premier = messages?.[0]?.numero, dernier = messages?.[messages.length - 1]?.numero, attente = envois.length;
  useLayoutEffect(() => {
    const el = zone.current;
    if (!el) return;
    if (ancre.current !== null) { el.scrollTop = el.scrollHeight - ancre.current; ancre.current = null; }
  }, [premier]);
  const ouverte = useRef(false);
  useLayoutEffect(() => {
    const el = zone.current;
    if (!el || messages === null) return;
    if (!ouverte.current) {
      ouverte.current = true;
      // À l'ouverture : au premier message non lu s'il y en a plus d'un écran, sinon en bas.
      const separateur = el.querySelector<HTMLElement>("[role=separator]");
      el.scrollTop = el.scrollHeight;
      if (separateur && separateur.offsetTop < el.scrollTop) el.scrollTop = separateur.offsetTop - 12;
      enBas.current = el.scrollHeight - el.scrollTop - el.clientHeight < 60;
      setPlusBas(!enBas.current);
    } else if (enBas.current) el.scrollTop = el.scrollHeight;
    else setPlusBas(true);
    marquer();
  }, [dernier, attente, messages, marquer]);
  // Clavier du téléphone, zone de saisie qui grandit : le bas du fil reste en vue.
  useEffect(() => {
    const el = zone.current;
    if (!el || typeof ResizeObserver === "undefined") return;
    const o = new ResizeObserver(() => { if (enBas.current) el.scrollTop = el.scrollHeight; });
    o.observe(el);
    return () => o.disconnect();
  }, []);
  const allerEnBas = useCallback(() => {
    const el = zone.current;
    enBas.current = true; setPlusBas(false);
    if (el) el.scrollTop = el.scrollHeight;
    marquer();
  }, [marquer]);
  useImperativeHandle(ref, () => ({ nouveautes, suivre: () => { setRepere(null); allerEnBas(); } }), [nouveautes, allerEnBas]);

  async function supprimer(m: Message) {
    setASupprimer(null);
    try {
      const r = await api<Message>(`/conversations/${id}/messages/${m.id}`, { method: "DELETE" }, { garderSaisie: true });
      poser(liste.current.map((x) => (x.id === r.id ? r : x)));
    } catch (e) { echec(e); }
  }

  const autre = detail?.autre ?? (personne ? { ...personne, actif: true } : null);
  const nom = detail?.nom ?? autre?.nom ?? "";
  const separation = repere === null ? undefined : messages?.find((m) => m.numero > repere && !m.deMoi && !m.evenement && !m.supprime)?.id;
  // « Vu » : sous le dernier de mes messages que l'autre a lu.
  const dernierVu = vu === null ? undefined : messages?.filter((m) => m.deMoi && !m.evenement && !m.supprime && m.numero <= vu).pop()?.id;
  const sousTitre = detail?.groupe ? `${detail.participants.length} personne${detail.participants.length > 1 ? "s" : ""} : ${detail.participants.map((p) => (p.id === moi ? "vous" : p.nom)).join(", ")}`
    : autre?.actif === false ? "Compte désactivé" : autre?.fonction ?? "";

  return (
    <section aria-label={nom ? `Conversation : ${nom}` : "Conversation"} className="flex min-h-0 flex-1 flex-col">
      <header className="flex items-center gap-2 border-b border-bordure bg-white px-2 py-2 md:px-4">
        <button type="button" onClick={onRetour} aria-label="Retour aux conversations" className="flex h-11 w-10 shrink-0 cursor-pointer items-center justify-center rounded-lg text-secondaire hover:bg-neutre-fond md:hidden"><ArrowLeft size={20} /></button>
        {nom && <Rond nom={nom} groupe={detail?.groupe} inactif={autre?.actif === false} />}
        <div className="min-w-0 flex-1">
          <h2 className="flex items-center gap-2 text-[15px] font-bold leading-tight"><span title={nom} className="line-clamp-2 [overflow-wrap:anywhere]">{nom}</span>{detail?.sourdine && <BellOff size={14} aria-label="En sourdine" className="shrink-0 text-attenue" />}</h2>
          <div className="truncate text-[12.5px] text-secondaire">{sousTitre}</div>
        </div>
        {detail?.groupe && <Button variant="outline" className="h-11 shrink-0 px-3 md:h-9" onClick={() => setFiche(true)}><Info size={16} aria-hidden /><span className="max-sm:sr-only">Groupe</span></Button>}
      </header>

      <div className="relative min-h-0 flex-1">
        <div ref={zone} role="log" aria-label="Messages" tabIndex={0} style={{ overflowAnchor: "none" }}
          onScroll={(e) => {
            const el = e.currentTarget;
            enBas.current = el.scrollHeight - el.scrollTop - el.clientHeight < 60;
            if (enBas.current) { setPlusBas(false); marquer(); }
            if (el.scrollTop < 240 && suite) void plusAnciens();
          }}
          className="relative h-full space-y-2 overflow-y-auto overscroll-contain bg-fond px-3 py-4 md:px-5">
          {messages === null && !erreur && <p className="py-10 text-center text-[13px] text-secondaire">Chargement des messages...</p>}
          {suite && <p className="py-1 text-center text-[12px] text-secondaire">Messages plus anciens...</p>}
          {messages?.length === 0 && envois.length === 0 && nom && <p className="mx-auto max-w-sm py-10 text-center text-[13px] text-secondaire">Aucun message pour l&apos;instant. Ce que vous écrivez ici n&apos;est lu que de vous et de {nom}.</p>}
          {messages?.map((m, i) => {
            const precedent = messages[i - 1];
            const nouveauJour = !precedent || jour(precedent.date) !== jour(m.date);
            // Messages rapprochés d'une même personne : ni le nom ni l'heure ne se répètent.
            const proche = suitDePres(precedent, m, separation), avantProche = suitDePres(m, messages[i + 1], separation);
            return (
              <Fragment key={m.id}>
                {nouveauJour && <div className="py-1 text-center text-[11.5px] font-semibold text-secondaire first-letter:uppercase">{jour(m.date)}</div>}
                {separation === m.id && (
                  <div role="separator" className="flex items-center gap-2 py-1 text-[11.5px] font-bold text-rouge-texte">
                    <span className="h-px flex-1 bg-rouge-vif/40" />Nouveaux messages<span className="h-px flex-1 bg-rouge-vif/40" />
                  </div>
                )}
                {m.evenement ? (
                  <p title={formatDateHeure(m.date)} className="mx-auto max-w-[92%] text-center text-[12px] text-secondaire [overflow-wrap:anywhere]">{m.texte} <span className="whitespace-nowrap">{heure(m.date)}</span></p>
                ) : (
                  <div className={cn("flex items-end gap-2", m.deMoi && "flex-row-reverse")} data-numero={m.numero}>
                    {!m.deMoi && detail?.groupe && <span className={cn(proche && "invisible")}><Rond nom={m.auteur} petit /></span>}
                    <div className="min-w-0 max-w-[85%] md:max-w-[70%]">
                      {!proche && !m.deMoi && detail?.groupe && <div className="mb-0.5 truncate px-1 text-[12px] font-semibold">{m.auteur}</div>}
                      {m.supprime ? <div className={cn("w-fit rounded-2xl border border-dashed border-bordure-forte px-3 py-2 text-[14px] italic text-secondaire", m.deMoi && "ml-auto")}>Message supprimé</div> : (
                        <div className="space-y-1.5">
                          {m.texte && <Bulle deMoi={m.deMoi}><TexteAvecLiens texte={m.texte} className="whitespace-pre-wrap [overflow-wrap:anywhere]" /></Bulle>}
                          {m.fichiers.length > 0 && <Fichiers fichiers={m.fichiers} deMoi={m.deMoi} onImage={setImage} />}
                        </div>
                      )}
                      <div className={cn("mt-0.5 flex items-center gap-x-2 px-1 text-[11.5px] text-secondaire", m.deMoi ? "justify-end" : avantProche && "hidden")}>
                        {m.deMoi && !m.supprime && <button type="button" aria-label={`Supprimer mon message de ${heure(m.date)}`} onClick={() => setASupprimer(m)} className="cursor-pointer py-0.5 hover:text-rouge-texte hover:underline max-md:py-1.5">Supprimer</button>}
                        {!avantProche && <span title={formatDateHeure(m.date)}>{heure(m.date)}</span>}
                        {dernierVu === m.id && <span className="font-semibold text-marine">Vu</span>}
                      </div>
                    </div>
                  </div>
                )}
              </Fragment>
            );
          })}
          {envois.map((e) => (
            <div key={e.cle} className="ml-auto w-fit max-w-[85%] md:max-w-[70%]">
              <Bulle deMoi attente>{e.texte && <span className="whitespace-pre-wrap [overflow-wrap:anywhere]">{e.texte}</span>}{e.fichiers.map((f, i) => <span key={i} className="block truncate text-[13px] underline-offset-2">{f}</span>)}</Bulle>
              <div className="mt-0.5 px-1 text-right text-[11.5px] text-secondaire">
                {e.echec ? (
                  <span role="alert" className="text-rouge-texte">Non envoyé. {e.echec} <button type="button" onClick={() => onReessayer(e.cle)} className="cursor-pointer py-1.5 font-semibold underline">Réessayer</button> <button type="button" onClick={() => onAbandonner(e.cle)} className="cursor-pointer py-1.5 font-semibold underline">Retirer</button></span>
                ) : "Envoi..."}
              </div>
            </div>
          ))}
        </div>
        {plusBas && (
          <button type="button" onClick={allerEnBas} className="absolute bottom-3 left-1/2 flex min-h-9 -translate-x-1/2 cursor-pointer items-center gap-1.5 whitespace-nowrap rounded-full bg-marine px-4 py-1.5 text-[12.5px] font-semibold text-white shadow-lg">
            <ArrowDown size={14} aria-hidden />Messages récents
          </button>
        )}
      </div>

      {erreur && <div role="alert" className="flex items-center gap-3 border-t border-bordure bg-rouge-fond px-4 py-2 text-[13px] text-rouge-texte"><span className="flex-1">{erreur}</span><button type="button" onClick={() => void (messages === null ? charger() : nouveautes())} className="cursor-pointer font-semibold underline">Réessayer</button></div>}
      {detail && !detail.gestes.ecrire ? <p className="border-t border-bordure bg-white px-4 py-3 text-[13px] text-secondaire">Ce compte est désactivé : on ne peut plus lui écrire. L&apos;historique reste lisible.</p> : children}

      {fiche && detail?.groupe && <FicheGroupe detail={detail} moi={moi} personnes={personnes} onClose={() => setFiche(false)} onChange={setDetail} onParti={onRetour} />}
      {aSupprimer && (
        <Modal open onOpenChange={(o) => { if (!o) setASupprimer(null); }} title={"Supprimer ce message\u00a0?"} description="Son texte et ses fichiers sont effacés pour tout le monde, sans retour possible. « Message supprimé » reste à sa place."
          footer={<><Button variant="outline" onClick={() => setASupprimer(null)}>Annuler</Button><Button variant="danger" onClick={() => void supprimer(aSupprimer)}>Supprimer</Button></>} />
      )}
      {image && (
        <Dialog.Root open onOpenChange={(o) => { if (!o) setImage(null); }}>
          <Dialog.Portal>
            <Dialog.Overlay className="fixed inset-0 z-50 bg-texte/85" />
            <Dialog.Content className="fixed inset-0 z-50 flex flex-col p-3 focus:outline-none sm:p-6">
              <div className="mb-3 flex items-center gap-2 text-white">
                <Dialog.Title className="min-w-0 flex-1 truncate text-[14px] font-semibold">{image.nom}</Dialog.Title>
                <Dialog.Description className="sr-only">Image jointe au message</Dialog.Description>
                <a href={`/api/fichiers/${image.id}/contenu`} download={image.nom} aria-label={`Télécharger ${image.nom}`} className="flex h-11 w-11 items-center justify-center rounded-lg hover:bg-white/15"><Download size={19} /></a>
                <Dialog.Close aria-label="Fermer l'image" className="flex h-11 w-11 cursor-pointer items-center justify-center rounded-lg hover:bg-white/15"><X size={21} /></Dialog.Close>
              </div>
              {/* eslint-disable-next-line @next/next/no-img-element */}
              <img src={`/api/fichiers/${image.id}/contenu`} alt={image.nom} className="min-h-0 flex-1 object-contain" />
            </Dialog.Content>
          </Dialog.Portal>
        </Dialog.Root>
      )}
    </section>
  );
});
