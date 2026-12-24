"use client";

import { useState } from "react";
import { BellOff, Search, Users } from "lucide-react";
import { cn, initiales } from "@/lib/utils";
import { AttenteLignes } from "@/components/ui/attente";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { correspond, quand, type Ligne, type Personne } from "./types";

/** Rond d'une personne (initiales) ou d'un groupe. */
export function Rond({ nom, groupe, inactif, petit }: { nom: string; groupe?: boolean; inactif?: boolean; petit?: boolean }) {
  return (
    <span aria-hidden className={cn("flex shrink-0 items-center justify-center rounded-full font-display font-bold", petit ? "h-8 w-8 text-[11px]" : "h-10 w-10 text-[13px]",
      inactif ? "bg-neutre-fond text-attenue" : groupe ? "bg-violet-fond text-violet-texte" : "bg-marine/10 text-marine")}>
      {groupe ? <Users size={petit ? 15 : 18} /> : initiales(nom)}
    </span>
  );
}

/** Colonne de gauche : conversations récentes, puis les autres utilisateurs de PROGIX ; une seule recherche pour les deux. */
export function Liste({ lignes, personnes, ouverte, avec, erreur, onConversation, onPersonne, onGroupe }: {
  lignes: Ligne[] | null; personnes: Personne[] | null; ouverte: string | null; avec: string | null; erreur: string;
  onConversation: (id: string) => void; onPersonne: (id: string) => void; onGroupe: () => void;
}) {
  const [q, setQ] = useState("");
  const nom = (l: Ligne) => l.nom ?? l.autre?.nom ?? "";
  const conversations = lignes?.filter((l) => correspond(q, nom(l), l.autre?.fonction)) ?? [];
  const deja = new Set(lignes?.map((l) => l.autre?.id));
  const autres = lignes && personnes ? personnes.filter((p) => !deja.has(p.id) && correspond(q, p.nom, p.fonction)) : [];
  const titre = "px-4 pb-1 pt-4 text-[12px] font-semibold text-secondaire";
  const rangee = (active: boolean) => cn("flex w-full cursor-pointer items-center gap-3 px-4 py-2.5 text-left hover:bg-fond", active && "bg-marine/[0.07] hover:bg-marine/[0.07]");

  return (
    <>
      <div className="flex items-center gap-2 border-b border-bordure p-3">
        <div className="relative min-w-0 flex-1">
          <Search size={16} aria-hidden className="pointer-events-none absolute left-3 top-3.5 text-attenue md:top-3" />
          <Input type="search" aria-label="Rechercher une personne ou un groupe" placeholder="Rechercher" value={q} onChange={(e) => setQ(e.target.value)} className="h-11 pl-9 max-md:text-[16px] md:h-10" />
        </div>
        <Button variant="outline" className="h-11 shrink-0 px-3 md:h-10" disabled={!personnes} onClick={onGroupe}><Users size={16} aria-hidden />Groupe</Button>
      </div>
      <div className="min-h-0 flex-1 md:overflow-y-auto">
        {erreur && <p role="alert" className="m-3 rounded-lg bg-rouge-fond px-3 py-2 text-[13px] text-rouge-texte">{erreur}</p>}
        {(!lignes || !personnes) && !erreur && <AttenteLignes />}
        {conversations.length > 0 && (
          <section aria-label="Conversations">
            <h2 className={titre}>Conversations</h2>
            <ul>
              {conversations.map((l) => (
                <li key={l.id}>
                  <button type="button" aria-current={l.id === ouverte ? "true" : undefined} onClick={() => onConversation(l.id)} className={rangee(l.id === ouverte)}>
                    <Rond nom={nom(l)} groupe={l.groupe} inactif={l.autre?.actif === false} />
                    <span className="min-w-0 flex-1">
                      <span className="flex items-baseline gap-2">
                        <span title={nom(l)} className={cn("line-clamp-2 min-w-0 flex-1 leading-snug [overflow-wrap:anywhere]", l.nonLus > 0 ? "font-bold" : "font-semibold")}>{nom(l)}</span>
                        {l.dernier && <span className="shrink-0 text-[11.5px] text-secondaire">{quand(l.dernier.date)}</span>}
                      </span>
                      <span className="flex items-center gap-2 text-[13px]">
                        <span className={cn("min-w-0 flex-1 truncate", l.nonLus > 0 ? "text-texte" : "text-secondaire")}>
                          {l.dernier && !l.dernier.evenement && (l.dernier.deMoi ? "Vous : " : l.groupe ? `${l.dernier.auteur} : ` : "")}{l.dernier?.texte}
                        </span>
                        {l.sourdine && <BellOff size={13} className="shrink-0 text-attenue" aria-label="En sourdine" />}
                        {l.nonLus > 0 && (
                          <span className={cn("shrink-0 rounded-full px-1.5 py-1 font-display text-[11px] font-bold leading-none", l.sourdine ? "bg-neutre-fond text-neutre-texte" : "bg-gaine text-marine")}>
                            {l.nonLus > 99 ? "99+" : l.nonLus}<span className="sr-only"> non lu{l.nonLus > 1 ? "s" : ""}</span>
                          </span>
                        )}
                      </span>
                    </span>
                  </button>
                </li>
              ))}
            </ul>
          </section>
        )}
        {autres.length > 0 && (
          <section aria-label="Autres utilisateurs">
            <h2 className={titre}>{lignes?.length ? "Autres utilisateurs" : "Utilisateurs"}</h2>
            <ul>
              {autres.map((p) => (
                <li key={p.id}>
                  <button type="button" aria-current={p.id === avec ? "true" : undefined} onClick={() => onPersonne(p.id)} className={rangee(p.id === avec)}>
                    <Rond nom={p.nom} />
                    <span className="min-w-0 flex-1">
                      <span title={p.nom} className="line-clamp-2 font-semibold leading-snug [overflow-wrap:anywhere]">{p.nom}</span>
                      <span className="block truncate text-[13px] text-secondaire">{p.fonction}</span>
                    </span>
                  </button>
                </li>
              ))}
            </ul>
          </section>
        )}
        {lignes && personnes && conversations.length + autres.length === 0 && <p className="px-6 py-12 text-center text-[13px] text-secondaire">{q ? "Aucune personne ni groupe à ce nom." : "Aucun autre utilisateur actif."}</p>}
      </div>
    </>
  );
}
