"use client";

import { useEffect, useMemo, useState } from "react";
import { Copy, Plus, ShieldCheck, Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peut, useAuth } from "@/lib/auth";
import { pagesArrivee } from "@/lib/nav";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";
import { Modal } from "@/components/ui/modal";

type Fonctionnalite = { code: string; label: string; action: boolean; maximum: number };
type Groupe = { label: string; fonctionnalites: Fonctionnalite[] };
type Fonction = {
  code: string; label: string; accesComplet: boolean; qualites: string[]; seulementAffectations: boolean; pageArrivee: string | null;
  utilisateurs: number; niveaux: Record<string, number>;
};
type Vue = { groupes: Groupe[]; qualites: { code: string; label: string }[]; fonctions: Fonction[] };
type Brouillon = Omit<Fonction, "code" | "utilisateurs">;

const pluriel = (n: number, mot: string) => `${n} ${mot}${n > 1 ? "s" : ""}`;
const NIVEAUX = ["Aucun", "Consultation", "Ajout et modification", "Ajout, modification et suppression"];

const versBrouillon = (f: Fonction): Brouillon => ({
  label: f.label, accesComplet: f.accesComplet, qualites: [...f.qualites], seulementAffectations: f.seulementAffectations,
  pageArrivee: f.pageArrivee, niveaux: { ...f.niveaux },
});
const meme = (a: Brouillon, b: Brouillon) => JSON.stringify({ ...a, qualites: [...a.qualites].sort() }) === JSON.stringify({ ...b, qualites: [...b.qualites].sort() })
  && Object.keys({ ...a.niveaux, ...b.niveaux }).every((k) => (a.niveaux[k] ?? 0) === (b.niveaux[k] ?? 0));

/**
 * Fonctions et droits : chaque fonction est une liste de droits sur les fonctionnalités détaillées
 * (aucun, consultation, ajout et modification, suppression ; ou une simple autorisation pour une action),
 * avec ses qualités, son périmètre et sa page d'arrivée.
 */
export function FonctionsParam() {
  const { user } = useAuth();
  const voit = peut(user, "fonctions");
  const modifie = peut(user, "fonctions", 2);
  const supprime = peut(user, "fonctions", 3);
  const [vue, setVue] = useState<Vue | null>(null);
  const [code, setCode] = useState("");
  const [b, setB] = useState<Brouillon | null>(null);
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const [creation, setCreation] = useState<{ label: string; copieDe: string } | null>(null);
  const [suppression, setSuppression] = useState(false);
  const pages = useMemo(() => pagesArrivee(), []);

  const recevoir = (v: Vue, c: string) => {
    setVue(v);
    const f = v.fonctions.find((x) => x.code === c) ?? v.fonctions[0];
    if (f) { setCode(f.code); setB(versBrouillon(f)); }
  };
  useEffect(() => {
    if (voit) api<Vue>("/fonctions").then((v) => recevoir(v, "")).catch(() => setMessage({ ok: false, texte: "Chargement des fonctions impossible." }));
  }, [voit]);

  if (!voit) return null;
  const f = vue?.fonctions.find((x) => x.code === code);
  const change = !!f && !!b && !meme(b, versBrouillon(f));
  // Une fonction à accès complet ne se règle que par une personne qui l'a aussi.
  const verrou = !modifie || (!!f?.accesComplet && !user?.accesComplet);

  async function agir(action: () => Promise<{ code: string | null; vue: Vue }>, texte: string) {
    setEnvoi(true); setMessage(null);
    try { const r = await action(); recevoir(r.vue, r.code ?? ""); setMessage({ ok: true, texte }); setCreation(null); }
    catch (e) { setMessage({ ok: false, texte: e instanceof ApiError ? e.message : "Enregistrement impossible." }); }
    finally { setEnvoi(false); setSuppression(false); }
  }
  const enregistrer = () => b && agir(() => api(`/fonctions/${code}`, { method: "PUT", body: JSON.stringify(b) }), "Fonction enregistrée. Les personnes qui la portent ont leurs nouveaux droits à leur prochaine page.");
  const creer = () => creation && agir(() => api("/fonctions", { method: "POST", body: JSON.stringify(creation) }), "Fonction créée.");
  const supprimer = () => agir(() => api(`/fonctions/${code}`, { method: "DELETE" }), "Fonction supprimée.");
  const maj = (patch: Partial<Brouillon>) => b && setB({ ...b, ...patch });
  const niveau = (c: string, n: number) => b && setB({ ...b, niveaux: { ...b.niveaux, [c]: n } });
  const choisir = (x: Fonction) => {
    if (change && !window.confirm("Vos modifications ne sont pas enregistrées. Les abandonner ?")) return;
    setCode(x.code); setB(versBrouillon(x)); setMessage(null);
  };

  return (
    <div className="rounded-xl border border-bordure bg-white p-6">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 className="text-[15px] font-bold">Fonctions et droits</h2>
          <p className="mt-1 max-w-3xl text-[13px] text-secondaire">
            Une fonction donne à ceux qui la portent un niveau sur chaque fonctionnalité : aucun, consultation, ajout et modification,
            ou aussi la suppression. Les actions (valider, annuler, affecter, réaliser une étape) se cochent.
          </p>
        </div>
        {modifie && (
          <div className="flex flex-wrap gap-2">
            {f && <Button variant="outline" disabled={envoi} onClick={() => setCreation({ label: `${f.label} (copie)`, copieDe: f.code })}><Copy size={15} />Dupliquer</Button>}
            <Button disabled={envoi} onClick={() => setCreation({ label: "", copieDe: "" })}><Plus size={16} />Nouvelle fonction</Button>
          </div>
        )}
      </div>

      {message && <div role={message.ok ? "status" : "alert"} className={cn("mt-4 rounded-lg px-4 py-3 text-[13px]", message.ok ? "bg-vert-fond text-vert-texte" : "bg-rouge-fond text-rouge-texte")}>{message.texte}</div>}

      {vue && f && b && (
        <div className="mt-5 grid gap-6 lg:grid-cols-[240px_minmax(0,1fr)]">
          <nav aria-label="Fonctions" className="flex gap-1 overflow-x-auto lg:max-h-[760px] lg:flex-col lg:overflow-y-auto">
            {vue.fonctions.map((x) => (
              <button key={x.code} type="button" aria-current={x.code === code ? "true" : undefined} onClick={() => choisir(x)}
                className={cn("flex shrink-0 cursor-pointer items-center justify-between gap-3 rounded-lg border px-3 py-2 text-left",
                  x.code === code ? "border-marine bg-marine/5" : "border-transparent hover:bg-fond")}>
                <span className="min-w-0">
                  <span className="block truncate font-semibold">{x.label}</span>
                  <span className="block truncate text-[12px] text-secondaire">
                    {x.accesComplet ? "Accès complet" : pluriel(Object.values(x.niveaux).filter((n) => n > 0).length, "droit")}
                    {", "}{pluriel(x.utilisateurs, "utilisateur")}
                  </span>
                </span>
              </button>
            ))}
          </nav>

          <div className="min-w-0 space-y-5">
            <div className="flex flex-wrap items-end gap-4">
              <Field label="Nom de la fonction"><Input className="w-72" value={b.label} maxLength={100} disabled={verrou} onChange={(e) => maj({ label: e.target.value })} /></Field>
              <Field label="Page d'arrivée">
                <Select className="w-64" value={b.pageArrivee ?? ""} disabled={verrou} onChange={(e) => maj({ pageArrivee: e.target.value || null })}>
                  <option value="">Tableau de bord (accueil)</option>
                  {pages.filter((p) => p.href !== "/").map((p) => <option key={p.href} value={p.href}>{p.label}</option>)}
                </Select>
              </Field>
              <div className="pb-2 text-[13px] text-secondaire">{f.utilisateurs} utilisateur{f.utilisateurs > 1 ? "s" : ""}</div>
            </div>

            <label className={cn("flex items-start gap-3 rounded-lg border px-4 py-3", b.accesComplet ? "border-marine bg-marine/5" : "border-bordure")}>
              <input type="checkbox" className="mt-1 h-4 w-4 accent-marine" checked={b.accesComplet} disabled={verrou || !user?.accesComplet}
                onChange={(e) => maj({ accesComplet: e.target.checked })} />
              <span>
                <span className="flex items-center gap-2 font-semibold"><ShieldCheck size={15} aria-hidden />Accès complet</span>
                <span className="block text-[13px] text-secondaire">
                  Tous les droits, à leur niveau le plus haut, y compris ceux ajoutés plus tard. Au moins une personne active le garde toujours.
                  {!user?.accesComplet && " Seule une personne à accès complet peut le donner ou le retirer."}
                </span>
              </span>
            </label>

            <div className="grid gap-4 md:grid-cols-2">
              <fieldset className="rounded-lg border border-bordure px-4 py-3">
                <legend className="px-1 text-[13px] font-bold">Qualités</legend>
                <p className="text-[12px] text-secondaire">Listes de personnes où apparaissent ceux qui portent la fonction.</p>
                <div className="mt-2 space-y-1.5">
                  {vue.qualites.map((q) => (
                    <label key={q.code} className="flex items-center gap-2 text-[13px]">
                      <input type="checkbox" className="h-4 w-4 accent-marine" disabled={verrou} checked={b.qualites.includes(q.code)}
                        onChange={(e) => maj({ qualites: e.target.checked ? [...b.qualites, q.code] : b.qualites.filter((x) => x !== q.code) })} />
                      {q.label}
                    </label>
                  ))}
                </div>
              </fieldset>
              <fieldset className="rounded-lg border border-bordure px-4 py-3">
                <legend className="px-1 text-[13px] font-bold">Périmètre</legend>
                <label className="mt-1 flex items-start gap-2 text-[13px]">
                  <input type="checkbox" className="mt-0.5 h-4 w-4 accent-marine" disabled={verrou} checked={b.seulementAffectations}
                    onChange={(e) => maj({ seulementAffectations: e.target.checked })} />
                  <span>
                    <span className="font-semibold">Seulement ses affectations</span>
                    <span className="block text-secondaire">La personne ne voit que les projets, dalles et devis qui lui sont affectés (ou les chantiers de sa région).</span>
                  </span>
                </label>
              </fieldset>
            </div>

            <div className={cn("space-y-4", b.accesComplet && "opacity-50")}>
              {b.accesComplet && <p className="text-[13px] text-secondaire">Avec l&apos;accès complet, les réglages ci-dessous ne comptent pas.</p>}
              {vue.groupes.map((g) => (
                <section key={g.label} className="overflow-hidden rounded-lg border border-bordure">
                  <h3 className="bg-fond px-4 py-2.5 text-[13px] font-bold">{g.label}</h3>
                  <ul className="divide-y divide-bordure">
                    {g.fonctionnalites.map((x) => {
                      const n = b.niveaux[x.code] ?? 0;
                      return (
                        <li key={x.code} className="flex flex-wrap items-center justify-between gap-x-6 gap-y-2 px-4 py-2.5">
                          <span className="min-w-[200px] flex-1 text-[13px]">{x.label}</span>
                          {x.action ? (
                            <label className="flex items-center gap-2 text-[13px]">
                              <input type="checkbox" aria-label={`${x.label} : autorisé`} className="h-4 w-4 accent-marine" disabled={verrou || b.accesComplet} checked={n > 0}
                                onChange={(e) => niveau(x.code, e.target.checked ? 1 : 0)} />
                              Autorisé
                            </label>
                          ) : (
                            <div role="radiogroup" aria-label={x.label} className="flex shrink-0 flex-wrap overflow-hidden rounded-lg border border-bordure-forte">
                              {NIVEAUX.slice(0, x.maximum + 1).map((label, i) => (
                                <button key={label} type="button" role="radio" aria-checked={n === i} disabled={verrou || b.accesComplet} onClick={() => niveau(x.code, i)}
                                  className={cn("cursor-pointer border-l border-bordure-forte px-2.5 py-1.5 text-[12px] font-semibold first:border-l-0 disabled:cursor-default",
                                    n === i ? (i === 0 ? "bg-neutre-fond text-texte" : "bg-marine text-white") : "bg-white text-secondaire hover:bg-fond")}>
                                  {label}
                                </button>
                              ))}
                            </div>
                          )}
                        </li>
                      );
                    })}
                  </ul>
                </section>
              ))}
            </div>

            {!verrou && (
              <div className="sticky bottom-0 flex flex-wrap items-center justify-between gap-3 border-t border-bordure bg-white py-3">
                {supprime ? (
                  <Button variant="outline" disabled={envoi || f.utilisateurs > 0} title={f.utilisateurs > 0 ? "Des utilisateurs portent cette fonction" : undefined}
                    onClick={() => setSuppression(true)}><Trash2 size={15} />Supprimer la fonction</Button>
                ) : <span />}
                <div className="flex gap-2">
                  <Button variant="outline" disabled={envoi || !change} onClick={() => setB(versBrouillon(f))}>Annuler les modifications</Button>
                  <Button disabled={envoi || !change || b.label.trim().length < 2} onClick={enregistrer}>Enregistrer</Button>
                </div>
              </div>
            )}
            {verrou && modifie && <p className="text-[13px] text-secondaire">Cette fonction a l&apos;accès complet : seule une personne à accès complet peut la modifier.</p>}
          </div>
        </div>
      )}

      <Modal open={!!creation} onOpenChange={(o) => { if (!o) setCreation(null); }} title={creation?.copieDe ? "Dupliquer la fonction" : "Nouvelle fonction"}
        description="Créez la fonction, puis réglez ses droits avant de la donner à des utilisateurs."
        footer={<><Button variant="outline" onClick={() => setCreation(null)}>Annuler</Button><Button disabled={envoi || (creation?.label.trim().length ?? 0) < 2} onClick={creer}>Créer</Button></>}>
        {creation && (
          <div className="space-y-3">
            <Field label="Nom"><Input autoFocus value={creation.label} maxLength={100} onChange={(e) => setCreation({ ...creation, label: e.target.value })} /></Field>
            <Field label="Partir des droits de">
              <Select value={creation.copieDe} onChange={(e) => setCreation({ ...creation, copieDe: e.target.value })}>
                <option value="">Aucune fonction (tout à régler)</option>
                {vue?.fonctions.map((x) => <option key={x.code} value={x.code}>{x.label}</option>)}
              </Select>
            </Field>
          </div>
        )}
      </Modal>

      <Modal open={suppression} onOpenChange={setSuppression} title="Supprimer la fonction"
        description={`La fonction « ${f?.label ?? ""} » sera supprimée définitivement. Personne ne la porte.`}
        footer={<><Button variant="outline" onClick={() => setSuppression(false)}>Annuler</Button><Button variant="danger" disabled={envoi} onClick={supprimer}>Supprimer</Button></>}>
        <p className="text-[13px] text-secondaire">Cette action ne s&apos;annule pas.</p>
      </Modal>
    </div>
  );
}
