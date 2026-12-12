"use client";

import { useEffect, useState } from "react";
import { ArrowDown, ArrowUp, ChevronDown, Plus, Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/input";

type Etape = { id: string | null; libelle: string; nature: string; fonctions: string[]; documentExige: string | null; actif: boolean };
type Activite = { code: string | null; libelle: string; actif: boolean; postTension: boolean; projets: number; etapes: Etape[]; articleIds: string[]; prestation: boolean };
type ArticleProduit = { id: string; code: string; designation: string; unite: string; actif: boolean };
type Vue = { modifiable: boolean; activites: Activite[]; fonctions: { code: string; label: string }[]; natures: { code: string; label: string }[]; articles: ArticleProduit[] };

const echanger = <T,>(l: T[], i: number, sens: -1 | 1) => { const c = [...l]; [c[i], c[i + sens]] = [c[i + sens], c[i]]; return c; };
const NATURE_COURTE: Record<string, string> = { simple: "Simple", fabrication: "Fabrication", livraison: "Livraison", pose: "Pose" };

/**
 * Activités des projets et leurs étapes (lot 4 BECOMAR). La post-tension garde son suivi en 11 étapes : elle figure dans la liste sans étapes réglables.
 * Pour les autres : nom, ordre, nature, fonctions qui réalisent chaque étape, document exigé.
 */
export function ActivitesParam() {
  const [vue, setVue] = useState<Vue | null>(null);
  const [liste, setListe] = useState<Activite[]>([]);
  const [ouverte, setOuverte] = useState<number | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);
  const charger = (r: Vue) => { setVue(r); setListe(r.activites); };
  useEffect(() => { api<Vue>("/parametres/activites").then(charger).catch(() => undefined); }, []);
  if (!vue) return null;
  const ecrit = vue.modifiable;
  const maj = (l: Activite[]) => { setListe(l); setMessage(null); };
  const majActivite = (i: number, a: Partial<Activite>) => maj(liste.map((x, j) => (j === i ? { ...x, ...a } : x)));
  const majEtape = (i: number, k: number, e: Partial<Etape>) => majActivite(i, { etapes: liste[i].etapes.map((x, j) => (j === k ? { ...x, ...e } : x)) });
  const nomFonction = (code: string) => vue.fonctions.find((f) => f.code === code)?.label ?? code;

  async function enregistrer() {
    try {
      charger(await api<Vue>("/parametres/activites", { method: "PUT", body: JSON.stringify({ activites: liste.map(({ code, libelle, actif, etapes, articleIds, prestation }) => ({ code, libelle, actif, etapes, articleIds, prestation })) }) }));
      setMessage({ ok: true, texte: "Activités enregistrées." });
    } catch (e) { setMessage({ ok: false, texte: e instanceof ApiError ? e.message : "Enregistrement impossible." }); }
  }

  return (
    <div className="rounded-xl border border-bordure bg-white p-6">
      <h2 className="text-[15px] font-bold">Activités et étapes</h2>
      <p className="mt-1 max-w-3xl text-[13px] text-secondaire">
        L&apos;activité se choisit à la création du projet. La post-tension garde son suivi en 11 étapes. Les autres activités avancent zone par zone dans leurs propres étapes, dans l&apos;ordre ci-dessous.
        Le chef de projet et le directeur peuvent réaliser toutes les étapes. Une activité portée par un projet ne se supprime pas : décochez « Proposée ».
      </p>
      <div className="mt-4 space-y-2">
        {liste.map((a, i) => (
          <div key={a.code ?? `n${i}`} className="rounded-lg border border-bordure">
            <div className="flex flex-wrap items-center gap-2 px-3 py-2">
              <button type="button" aria-expanded={ouverte === i} aria-label={`Étapes de ${a.libelle || "la nouvelle activité"}`} disabled={a.postTension}
                onClick={() => setOuverte(ouverte === i ? null : i)} className="cursor-pointer rounded p-1 text-secondaire hover:bg-fond disabled:cursor-default disabled:opacity-30">
                <ChevronDown size={16} className={cn("transition-transform", ouverte === i && "rotate-180")} />
              </button>
              <Input className="h-9 min-w-48 flex-1" disabled={!ecrit || a.postTension} aria-label={`Nom de l'activité ${i + 1}`} value={a.libelle}
                onChange={(e) => majActivite(i, { libelle: e.target.value })} />
              <span className="text-[12px] text-attenue">
                {a.postTension ? "Suivi en 11 étapes, fixe" : `${a.etapes.filter((e) => e.actif).length} étape${a.etapes.filter((e) => e.actif).length > 1 ? "s" : ""}`}
                {a.projets > 0 && ` · ${a.projets} projet${a.projets > 1 ? "s" : ""}`}
              </span>
              {!a.postTension && (
                <label className="flex cursor-pointer items-center gap-2 text-[13px] text-secondaire">
                  <input type="checkbox" className="h-4 w-4 accent-marine" disabled={!ecrit} checked={a.actif} onChange={(e) => majActivite(i, { actif: e.target.checked })} />Proposée
                </label>
              )}
              {ecrit && (
                <span className="flex">
                  <Button variant="ghost" size="icon" aria-label={`Monter ${a.libelle}`} disabled={i === 0} onClick={() => maj(echanger(liste, i, -1))}><ArrowUp size={15} /></Button>
                  <Button variant="ghost" size="icon" aria-label={`Descendre ${a.libelle}`} disabled={i === liste.length - 1} onClick={() => maj(echanger(liste, i, 1))}><ArrowDown size={15} /></Button>
                  <Button variant="ghost" size="icon" aria-label={`Supprimer ${a.libelle}`} disabled={a.postTension || a.projets > 0}
                    title={a.projets > 0 ? "Portée par des projets : décochez « Proposée »" : undefined} onClick={() => maj(liste.filter((_, j) => j !== i))}><Trash2 size={15} /></Button>
                </span>
              )}
            </div>
            {ouverte === i && !a.postTension && (
              <div className="border-t border-bordure bg-fond/60 px-3 py-3">
                <label className="mb-3 flex cursor-pointer items-start gap-2 text-[13px]">
                  <input type="checkbox" className="mt-0.5 h-4 w-4 accent-marine" disabled={!ecrit} checked={a.prestation} onChange={(x) => majActivite(i, { prestation: x.target.checked })} />
                  <span><span className="font-semibold">Prestation de service</span> <span className="text-secondaire">(renforcement, réparation, inspection) : l&apos;étape de livraison donne un bon d&apos;intervention. L&apos;ingénieur en charge du projet pilote l&apos;opération et réalise toutes les étapes ; le bon d&apos;intervention est émis par le responsable administratif, l&apos;ingénieur en charge, le chef de projet ou le directeur.</span></span>
                </label>
                <div className="mb-3">
                  <div className="text-[13px] font-semibold">Articles produits</div>
                  <p className="text-[12px] text-secondaire">Seuls les lots de ces articles, conformes aux essais, se rattachent aux zones à l&apos;étape de fabrication.</p>
                  {vue.articles.length === 0 ? <p className="mt-1 text-[13px] text-attenue">Aucun article produit au catalogue.</p> : (
                    <div className="mt-1.5 flex flex-wrap gap-x-4 gap-y-1">
                      {vue.articles.filter((x) => x.actif || a.articleIds.includes(x.id)).map((x) => (
                        <label key={x.id} className="flex cursor-pointer items-center gap-2 text-[13px]">
                          <input type="checkbox" className="h-4 w-4 accent-marine" disabled={!ecrit} checked={a.articleIds.includes(x.id)}
                            onChange={(c) => majActivite(i, { articleIds: c.target.checked ? [...a.articleIds, x.id] : a.articleIds.filter((y) => y !== x.id) })} />
                          {x.designation} <span className="text-attenue">({x.unite})</span>
                        </label>
                      ))}
                    </div>
                  )}
                </div>
                <div className="space-y-2">
                  {a.etapes.map((e, k) => (
                    <div key={e.id ?? `e${k}`} className={cn("grid items-start gap-2 rounded-lg border border-bordure bg-white p-2.5 lg:grid-cols-[2rem_minmax(13rem,1.5fr)_8.5rem_minmax(11rem,1.2fr)_minmax(11rem,1.2fr)_auto]", !e.actif && "opacity-60")}>
                      <span className="pt-2 text-center font-display text-[13px] font-bold text-marine">{k + 1}</span>
                      <Input className="h-9" disabled={!ecrit} aria-label={`Nom de l'étape ${k + 1}`} value={e.libelle} onChange={(x) => majEtape(i, k, { libelle: x.target.value })} />
                      <Select className="h-9" disabled={!ecrit} aria-label={`Nature de l'étape ${k + 1}`} value={e.nature} onChange={(x) => majEtape(i, k, { nature: x.target.value })}
                        title={vue.natures.find((n) => n.code === e.nature)?.label}>
                        {vue.natures.map((n) => <option key={n.code} value={n.code}>{NATURE_COURTE[n.code] ?? n.code}</option>)}
                      </Select>
                      {a.prestation ? (
                        <span className="flex h-9 items-center px-1 text-[12px] text-secondaire" title="Projet de service : l'ingénieur en charge pilote l'opération.">
                          {e.nature === "livraison" ? "Responsable administratif, ingénieur en charge" : "Ingénieur en charge du projet"}
                        </span>
                      ) : (
                      <details className="group relative">
                        <summary className="flex h-9 cursor-pointer list-none items-center justify-between gap-2 rounded-lg border border-bordure-forte bg-white px-3 text-[13px]">
                          <span className="truncate">{e.fonctions.length ? e.fonctions.map(nomFonction).join(", ") : "Chef de projet seulement"}</span>
                          <ChevronDown size={14} className="shrink-0 text-attenue" />
                        </summary>
                        <div className="absolute z-10 mt-1 max-h-64 w-72 overflow-y-auto rounded-lg border border-bordure bg-white p-2 shadow-lg">
                          {vue.fonctions.map((f) => (
                            <label key={f.code} className="flex cursor-pointer items-center gap-2 rounded px-2 py-1.5 text-[13px] hover:bg-fond">
                              <input type="checkbox" className="h-4 w-4 accent-marine" disabled={!ecrit} checked={e.fonctions.includes(f.code)}
                                onChange={(x) => majEtape(i, k, { fonctions: x.target.checked ? [...e.fonctions, f.code] : e.fonctions.filter((c) => c !== f.code) })} />
                              {f.label}
                            </label>
                          ))}
                        </div>
                      </details>
                      )}
                      <Input className="h-9" disabled={!ecrit} placeholder="Document exigé (facultatif)" aria-label={`Document exigé de l'étape ${k + 1}`} value={e.documentExige ?? ""}
                        onChange={(x) => majEtape(i, k, { documentExige: x.target.value })} />
                      <span className="flex items-center gap-1">
                        <label className="mr-1 flex cursor-pointer items-center gap-1.5 text-[12px] text-secondaire">
                          <input type="checkbox" className="h-4 w-4 accent-marine" disabled={!ecrit} checked={e.actif} onChange={(x) => majEtape(i, k, { actif: x.target.checked })} />Active
                        </label>
                        {ecrit && (
                          <>
                            <Button variant="ghost" size="icon" aria-label={`Monter l'étape ${e.libelle}`} disabled={k === 0} onClick={() => majActivite(i, { etapes: echanger(a.etapes, k, -1) })}><ArrowUp size={14} /></Button>
                            <Button variant="ghost" size="icon" aria-label={`Descendre l'étape ${e.libelle}`} disabled={k === a.etapes.length - 1} onClick={() => majActivite(i, { etapes: echanger(a.etapes, k, 1) })}><ArrowDown size={14} /></Button>
                            <Button variant="ghost" size="icon" aria-label={`Supprimer l'étape ${e.libelle}`} onClick={() => majActivite(i, { etapes: a.etapes.filter((_, j) => j !== k) })}><Trash2 size={14} /></Button>
                          </>
                        )}
                      </span>
                    </div>
                  ))}
                </div>
                {ecrit && (
                  <Button variant="outline" size="sm" className="mt-2"
                    onClick={() => majActivite(i, { etapes: [...a.etapes, { id: null, libelle: "", nature: "simple", fonctions: [], documentExige: null, actif: true }] })}>
                    <Plus size={14} />Ajouter une étape
                  </Button>
                )}
              </div>
            )}
          </div>
        ))}
      </div>
      {ecrit ? (
        <div className="mt-4 flex flex-wrap items-center gap-3">
          <Button variant="outline" onClick={() => { maj([...liste, { code: null, libelle: "", actif: true, postTension: false, projets: 0, etapes: [], articleIds: [], prestation: false }]); setOuverte(liste.length); }}>
            <Plus size={15} />Ajouter une activité
          </Button>
          <Button onClick={enregistrer}>Enregistrer</Button>
          {message && <span role={message.ok ? "status" : "alert"} className={cn("text-[13px]", message.ok ? "text-vert-texte" : "text-rouge-texte")}>{message.texte}</span>}
        </div>
      ) : (
        <div className="mt-4 flex flex-wrap gap-2">
          <p className="text-[13px] text-secondaire">Consultation seule : les activités sont réglées par le chef de projet et le directeur.</p>
          {liste.filter((a) => !a.actif).map((a) => <Badge key={a.code}>{a.libelle} : désactivée</Badge>)}
        </div>
      )}
    </div>
  );
}
