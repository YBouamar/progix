"use client";

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { ChevronRight, FileSpreadsheet, Printer, Search } from "lucide-react";
import { AttenteLignes } from "@/components/ui/attente";
import { Input } from "@/components/ui/input";
import { ApiError } from "@/lib/api";
import { lireCatalogue, type Catalogue } from "@/lib/synthese";

/** Texte sans accents ni casse, pour la recherche. */
const simple = (s: string) => s.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();

/**
 * Synthèse (décidée le 2026-12-17) : tous les états de consultation et d'impression, rangés par thème, avec une recherche.
 * Réservée au directeur, au chef de projet et au responsable administratif (contrôle par l'API).
 */
export default function SynthesePage() {
  const [catalogue, setCatalogue] = useState<Catalogue | null>(null);
  const [erreur, setErreur] = useState("");
  const [texte, setTexte] = useState("");

  useEffect(() => {
    lireCatalogue().then(setCatalogue).catch((e) => setErreur(e instanceof ApiError ? e.message : "Les états n'ont pas pu être chargés."));
  }, []);

  const themes = useMemo(() => {
    if (!catalogue) return [];
    const mots = simple(texte).split(/\s+/).filter(Boolean);
    return catalogue.themes.map((t) => ({
      ...t,
      etats: t.etats.filter((e) => mots.every((m) => simple(`${t.titre} ${e.titre} ${e.description}`).includes(m))),
    })).filter((t) => t.etats.length > 0);
  }, [catalogue, texte]);

  return (
    <div className="mx-auto max-w-6xl">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="font-display text-2xl font-bold">Synthèse</h1>
          <p className="mt-1 max-w-3xl text-[13px] text-secondaire">
            États de consultation et d&apos;impression : chaque état se filtre, se trie, s&apos;imprime en PDF dans la charte des documents et s&apos;exporte en Excel.
          </p>
        </div>
        <label className="relative w-full sm:w-80">
          <span className="sr-only">Rechercher un état</span>
          <Search size={16} aria-hidden className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-attenue" />
          <Input value={texte} onChange={(e) => setTexte(e.target.value)} placeholder="Rechercher un état (impayés, carnet, devis...)" className="pl-9" />
        </label>
      </div>

      {erreur && <div role="alert" className="mt-5 rounded-lg bg-rouge-fond px-4 py-3 text-[13px] text-rouge-texte">{erreur}</div>}
      {!catalogue && !erreur && <AttenteLignes className="mt-6" />}
      {catalogue && themes.length === 0 && (
        <p className="mt-6 rounded-xl border border-bordure bg-white px-4 py-8 text-center text-[13px] text-secondaire">Aucun état ne correspond à « {texte} ».</p>
      )}

      <div className="mt-6 flex flex-col gap-8">
        {themes.map((t) => (
          <section key={t.titre} aria-labelledby={`theme-${t.titre}`}>
            <h2 id={`theme-${t.titre}`} className="mb-3 font-display text-[15px] font-bold text-marine">{t.titre}</h2>
            <ul className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
              {t.etats.map((e) => (
                <li key={e.code}>
                  <Link href={`/synthese/${e.code}`}
                    className="group flex h-full flex-col rounded-xl border border-bordure bg-white px-4 py-3.5 transition-colors hover:border-marine focus-visible:outline-2 focus-visible:outline-marine">
                    <span className="flex items-start justify-between gap-2">
                      <span className="font-semibold text-texte group-hover:text-marine">{e.titre}</span>
                      <ChevronRight size={16} aria-hidden className="mt-0.5 shrink-0 text-attenue group-hover:text-marine" />
                    </span>
                    <span className="mt-1 text-[12.5px] leading-snug text-secondaire">{e.description}</span>
                    <span className="mt-auto flex items-center gap-3 pt-3 text-[11.5px] text-attenue">
                      <span className="inline-flex items-center gap-1"><Printer size={13} aria-hidden />PDF</span>
                      <span className="inline-flex items-center gap-1"><FileSpreadsheet size={13} aria-hidden />Excel</span>
                      {e.requis && <span>Choisir un {e.requis}</span>}
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          </section>
        ))}
      </div>
    </div>
  );
}
