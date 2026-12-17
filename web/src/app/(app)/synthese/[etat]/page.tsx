"use client";

import { Suspense, use, useCallback, useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { ArrowDown, ArrowLeft, ArrowUp, FileSpreadsheet, Printer } from "lucide-react";
import { AttenteLignes } from "@/components/ui/attente";
import { Field, Input, Select } from "@/components/ui/input";
import { BadgeEntite } from "@/components/badge-entite";
import { api, ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { useThemesEntite } from "@/lib/themes-entite";
import { cn } from "@/lib/utils";
import {
  CLES_FILTRES, cheminEtat, formatIndicateur, formatValeur, lireCatalogue, NUMERIQUES, trier,
  type DefinitionEtat, type Etat, type Filtres, type References, type Section,
} from "@/lib/synthese";

const TH = "px-3 py-2 font-semibold";

export default function EtatPage({ params }: { params: Promise<{ etat: string }> }) {
  const { etat } = use(params);
  return <Suspense fallback={<AttenteLignes />}><EtatSynthese code={etat} /></Suspense>;
}

/** Un état de synthèse : filtres (gardés dans l'adresse), indicateurs, tableaux triables avec totaux, impression PDF et export Excel. */
function EtatSynthese({ code }: { code: string }) {
  const { user } = useAuth();
  const router = useRouter();
  const pathname = usePathname();
  const adresse = useSearchParams();
  const [def, setDef] = useState<DefinitionEtat | null | undefined>(undefined);
  const [refs, setRefs] = useState<References | null>(null);
  const [donnees, setDonnees] = useState<Etat | null>(null);
  const [erreur, setErreur] = useState("");
  const [chargement, setChargement] = useState(false);
  const [tri, setTri] = useState<Record<number, { cle: string | null; desc: boolean }>>({});

  const filtres = useMemo(() => {
    const f: Filtres = {};
    for (const k of CLES_FILTRES) { const v = adresse.get(k); if (v) f[k] = v; }
    return f;
  }, [adresse]);

  useEffect(() => {
    lireCatalogue().then((c) => setDef(c.themes.flatMap((t) => t.etats).find((e) => e.code === code) ?? null))
      .catch((e) => setErreur(e instanceof ApiError ? e.message : "Le catalogue des états n'a pas pu être chargé."));
    api<References>("/synthese/references").then(setRefs).catch(() => setRefs(null));
  }, [code]);

  const manque = def?.requis && !filtres[def.requis as keyof Filtres];

  useEffect(() => {
    if (!def || manque) { setDonnees(null); return; }
    let annule = false;
    setChargement(true); setErreur("");
    api<Etat>(cheminEtat(code, filtres)).then((e) => { if (!annule) setDonnees(e); })
      .catch((e) => { if (!annule) { setDonnees(null); setErreur(e instanceof ApiError ? e.message : "L'état n'a pas pu être calculé."); } })
      .finally(() => { if (!annule) setChargement(false); });
    return () => { annule = true; };
  }, [code, def, filtres, manque]);

  const changer = useCallback((cle: keyof Filtres, valeur: string) => {
    const q = new URLSearchParams(adresse.toString());
    if (valeur) q.set(cle, valeur); else q.delete(cle);
    router.replace(`${pathname}${q.toString() ? `?${q}` : ""}`, { scroll: false });
  }, [adresse, pathname, router]);

  if (def === null) return <p className="rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">État inconnu. <Link className="text-marine underline" href="/synthese">Retour à la synthèse</Link></p>;
  if (def === undefined) return erreur ? <Erreur message={erreur} /> : <AttenteLignes />;

  const triPremier = tri[0] ?? { cle: null, desc: false };
  const pdf = `/api${cheminEtat(code, filtres, "/pdf", triPremier)}`;
  const excel = `/api${cheminEtat(code, filtres, "/excel", triPremier)}`;
  const a = (f: string) => def.filtres.includes(f);

  return (
    <div className="mx-auto max-w-[1400px]">
      <Link href="/synthese" className="inline-flex items-center gap-1 text-[13px] text-secondaire hover:text-marine"><ArrowLeft size={14} />Synthèse</Link>
      <div className="mt-2 flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h1 className="font-display text-2xl font-bold">{donnees?.titre ?? def.titre}</h1>
          <p className="mt-1 max-w-3xl text-[13px] text-secondaire">{def.description}</p>
        </div>
        {donnees && (
          <div className="flex gap-2">
            <a href={pdf} target="_blank" rel="noreferrer" className="inline-flex h-10 items-center gap-2 rounded-lg bg-marine px-4 text-sm font-semibold text-white hover:bg-marine-fonce"><Printer size={16} />Imprimer</a>
            <a href={excel} className="inline-flex h-10 items-center gap-2 rounded-lg border border-bordure-forte bg-white px-4 text-sm font-semibold hover:bg-fond"><FileSpreadsheet size={16} />Excel</a>
          </div>
        )}
      </div>

      <div className="mt-4 grid grid-cols-1 gap-3 rounded-xl border border-bordure bg-white p-3 sm:grid-cols-2 lg:grid-cols-4">
        {a("periode") && (<>
          <Field label="Du"><Input type="date" value={filtres.du ?? ""} max={filtres.au} onChange={(e) => changer("du", e.target.value)} /></Field>
          <Field label="Au"><Input type="date" value={filtres.au ?? ""} min={filtres.du} onChange={(e) => changer("au", e.target.value)} /></Field>
        </>)}
        {a("entite") && !user?.entite && (
          <Field label="Société">
            <Select value={filtres.entite ?? ""} onChange={(e) => changer("entite", e.target.value)}>
              <option value="">Les deux sociétés</option><option value="APT">AFRICA PT</option><option value="BBR">BECOMAR</option>
            </Select>
          </Field>
        )}
        {a("client") && <Choix label={def.requis === "client" ? "Client (obligatoire)" : "Client"} valeur={filtres.client} onChange={(v) => changer("client", v)}
          options={(refs?.clients ?? []).map((c) => ({ id: c.id, libelle: c.nom }))} />}
        {a("projet") && <Choix label={def.requis === "projet" ? "Projet (obligatoire)" : "Projet"} valeur={filtres.projet} onChange={(v) => changer("projet", v)}
          options={(refs?.projets ?? []).filter((p) => !filtres.client || p.clientId === filtres.client).map((p) => ({ id: p.id, libelle: `${p.code} · ${p.libelle}` }))} />}
        {a("activite") && (
          <Field label="Activité">
            <Select value={filtres.activite ?? ""} onChange={(e) => changer("activite", e.target.value)}>
              <option value="">Toutes les activités</option>
              {(refs?.activites ?? []).map((x) => <option key={x.code} value={x.code}>{x.libelle}</option>)}
            </Select>
          </Field>
        )}
        {a("commercial") && (
          <Field label="Commercial">
            <Select value={filtres.commercial ?? ""} onChange={(e) => changer("commercial", e.target.value)}>
              <option value="">Tous les commerciaux</option>
              {(refs?.commerciaux ?? []).map((x) => <option key={x.id} value={x.id}>{x.nom}</option>)}
            </Select>
          </Field>
        )}
        {def.choix && (
          <Field label={def.choix.libelle}>
            <Select value={filtres.choix ?? def.choix.defaut ?? ""} onChange={(e) => changer("choix", e.target.value)}>
              {!def.choix.defaut && <option value="">Tous</option>}
              {def.choix.options.map((o) => <option key={o.code} value={o.code}>{o.libelle}</option>)}
            </Select>
          </Field>
        )}
      </div>
      {donnees && donnees.filtres.length > 0 && <p className="mt-2 text-[12px] text-attenue">{donnees.filtres.join(" · ")}</p>}

      <Erreur message={erreur} />
      {manque && <p className="mt-5 rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">Choisissez un {def.requis} pour afficher sa fiche de synthèse.</p>}
      {chargement && !donnees && <AttenteLignes className="mt-5" />}

      {donnees && (
        <div className={cn("mt-5 flex flex-col gap-6", chargement && "opacity-60")}>
          {donnees.indicateurs.length > 0 && (
            <div className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-6">
              {donnees.indicateurs.map((i) => (
                <div key={i.libelle} className="rounded-xl border border-bordure bg-white px-4 py-3">
                  <div className="text-[12px] text-secondaire">{i.libelle}</div>
                  <div className={cn("font-display text-lg font-bold", i.alerte && "text-rouge-texte")}>{formatIndicateur(i)}</div>
                </div>
              ))}
            </div>
          )}
          {donnees.sections.map((s, n) => (
            <Tableau key={`${n}-${s.titre}`} section={s} tri={tri[n] ?? { cle: null, desc: false }}
              onTri={(cle) => setTri((t) => ({ ...t, [n]: { cle, desc: t[n]?.cle === cle ? !t[n]!.desc : false } }))} />
          ))}
        </div>
      )}
    </div>
  );
}

function Erreur({ message }: { message: string }) {
  return message ? <div role="alert" className="mt-4 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{message}</div> : null;
}

/** Choix dans une longue liste (clients, projets) : saisie avec suggestions, valable sur ordinateur et téléphone. */
function Choix({ label, valeur, options, onChange }: { label: string; valeur?: string; options: { id: string; libelle: string }[]; onChange: (id: string) => void }) {
  const courant = options.find((o) => o.id === valeur)?.libelle ?? "";
  const [texte, setTexte] = useState(courant);
  useEffect(() => setTexte(courant), [courant]);
  const id = `liste-${label.replace(/\W/g, "")}`;
  return (
    <Field label={label}>
      <Input list={id} value={texte} placeholder="Tous" onChange={(e) => {
        const t = e.target.value;
        setTexte(t);
        const o = options.find((x) => x.libelle === t);
        if (o) onChange(o.id); else if (!t) onChange("");
      }} />
      <datalist id={id}>{options.map((o) => <option key={o.id} value={o.libelle} />)}</datalist>
    </Field>
  );
}

/** Tableau d'une section : en-têtes triables, liseré de la société, totaux en pied ; en cartes sur téléphone (classe tableau-cartes). */
function Tableau({ section, tri, onTri }: { section: Section; tri: { cle: string | null; desc: boolean }; onTri: (cle: string) => void }) {
  const { lisere } = useThemesEntite();
  const router = useRouter();
  const lignes = useMemo(() => trier(section.lignes, tri.cle, tri.desc), [section.lignes, tri]);
  const aTotal = section.colonnes.some((c) => c.total) && lignes.length > 0;
  return (
    <section>
      {section.titre && <h2 className="mb-2 font-display text-[15px] font-bold text-marine">{section.titre} <span className="font-sans text-[12px] font-normal text-attenue">({lignes.length})</span></h2>}
      {lignes.length === 0 ? (
        <p className="rounded-xl border border-bordure bg-white px-4 py-6 text-center text-[13px] text-secondaire">{section.vide}</p>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-bordure bg-white">
          <table className="tableau-cartes w-full min-w-[760px] text-left text-[13px]">
            <thead className="border-b border-bordure bg-fond text-[11px] text-secondaire">
              <tr>
                {section.colonnes.map((c) => {
                  const actif = tri.cle === c.cle;
                  return (
                    <th key={c.cle} data-label={c.titre} className={cn(TH, NUMERIQUES.includes(c.type) && "text-right")}
                      aria-sort={actif ? (tri.desc ? "descending" : "ascending") : "none"}>
                      <button type="button" onClick={() => onTri(c.cle)} className={cn("inline-flex cursor-pointer items-center gap-1 hover:text-texte", actif && "text-marine")}>
                        {c.titre}{actif && (tri.desc ? <ArrowDown size={12} /> : <ArrowUp size={12} />)}
                      </button>
                    </th>
                  );
                })}
              </tr>
            </thead>
            <tbody>
              {lignes.map((l, i) => (
                <tr key={i} style={l.entite ? lisere(l.entite) : undefined}
                  className={cn("border-b border-bordure last:border-0", l.lien && "cursor-pointer hover:bg-fond")}
                  onClick={l.lien ? () => router.push(l.lien!) : undefined}>
                  {section.colonnes.map((c, j) => {
                    const v = l.valeurs[c.cle];
                    return (
                      <td key={c.cle} className={cn("px-3 py-2", NUMERIQUES.includes(c.type) && "text-right tabular-nums", j === 0 && "font-semibold")}>
                        {c.type === "entite" ? <BadgeEntite entite={typeof v === "string" ? v : null} />
                          : j === 0 && l.lien ? <Link href={l.lien} onClick={(e) => e.stopPropagation()} className="hover:text-marine hover:underline">{formatValeur(v, c.type)}</Link>
                          : formatValeur(v, c.type)}
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
            {aTotal && (
              <tfoot className="border-t border-bordure-forte bg-fond font-semibold">
                <tr>
                  {section.colonnes.map((c, j) => (
                    <td key={c.cle} className={cn("px-3 py-2", NUMERIQUES.includes(c.type) && "text-right tabular-nums")}>
                      {c.total ? formatValeur(section.totaux[c.cle] ?? 0, c.type) : j === 0 ? `Total (${lignes.length})` : ""}
                    </td>
                  ))}
                </tr>
              </tfoot>
            )}
          </table>
        </div>
      )}
    </section>
  );
}
