"use client";

import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { ChevronDown } from "lucide-react";
import { ongletsVisibles } from "@/lib/onglets";
import { cn } from "@/lib/utils";
import { Sheet } from "@/components/ui/sheet";

const ONGLET = "whitespace-nowrap border-b-2 px-4 py-2.5 text-[14px] font-semibold transition-colors lg:px-2 lg:text-[13px] 2xl:px-4 2xl:text-[14px]";

/**
 * Onglets de la fiche projet (présentation choisie par Yassine le 2026-12-24) : aucun n'est jamais caché sans que cela se voie.
 * Ordinateur et tablette : ceux qui tiennent sur la ligne, les autres dans « Plus » ; l'onglet ouvert et Documents restent sur la ligne.
 * Téléphone : un bouton porte l'onglet ouvert et ouvre la liste complète.
 */
export function OngletsProjet({ onglets, ouvert, onOuvrir, alerte, description }: {
  onglets: { code: string; label: string }[]; ouvert: string; onOuvrir: (code: string) => void;
  /** Repère orange d'un onglet, avec son explication. */
  alerte?: { code: string; texte: string } | null; description: string;
}) {
  const ligne = useRef<HTMLDivElement>(null);
  const mesure = useRef<HTMLDivElement>(null);
  const plus = useRef<HTMLDivElement>(null);
  const boutonPlus = useRef<HTMLButtonElement>(null);
  const [visibles, setVisibles] = useState<string[] | null>(null);
  const [menu, setMenu] = useState(false);
  const [liste, setListe] = useState(false);
  const cle = onglets.map((o) => `${o.code}:${o.label}`).join("|") + (alerte?.code ?? "");

  useLayoutEffect(() => {
    const l = ligne.current, m = mesure.current;
    if (!l || !m) return;
    const calculer = () => {
      const cases = [...m.children] as HTMLElement[];
      const largeurs = cases.slice(0, -1).map((c) => ({ code: c.dataset.code!, largeur: Math.ceil(c.getBoundingClientRect().width) }));
      const v = ongletsVisibles(largeurs, l.clientWidth, Math.ceil(cases[cases.length - 1].getBoundingClientRect().width), [ouvert, "documents"]);
      setVisibles((avant) => (avant && avant.join() === v.join() ? avant : v));
    };
    calculer();
    // La ligne change avec la fenêtre et le menu latéral ; les libellés, avec le chargement de la police.
    const o = new ResizeObserver(calculer);
    o.observe(l); o.observe(m);
    return () => o.disconnect();
  }, [cle, ouvert]);

  useEffect(() => {
    if (!menu) return;
    const dehors = (e: Event) => { if (!plus.current?.contains(e.target as Node)) setMenu(false); };
    const echap = (e: KeyboardEvent) => { if (e.key === "Escape") { setMenu(false); boutonPlus.current?.focus(); } };
    document.addEventListener("pointerdown", dehors);
    document.addEventListener("focusin", dehors);
    document.addEventListener("keydown", echap);
    return () => { document.removeEventListener("pointerdown", dehors); document.removeEventListener("focusin", dehors); document.removeEventListener("keydown", echap); };
  }, [menu]);

  const surLigne = onglets.filter((o) => !visibles || visibles.includes(o.code));
  const caches = onglets.filter((o) => visibles && !visibles.includes(o.code));
  const point = (code: string) => alerte?.code === code && (
    <span role="img" className="ml-2 inline-block h-2 w-2 shrink-0 rounded-full bg-orange-texte align-middle" aria-label={alerte.texte} title={alerte.texte} />
  );
  const alerteCachee = !!alerte && caches.some((o) => o.code === alerte.code);
  const choisir = (code: string) => { setMenu(false); setListe(false); onOuvrir(code); };

  return (
    <div className="sticky top-14 z-[5] -mx-4 mt-5 border-b border-bordure bg-fond px-4 max-md:py-2 md:top-16 lg:-mx-8 lg:px-8">
      <button type="button" onClick={() => setListe(true)} aria-haspopup="dialog"
        className="flex min-h-12 w-full cursor-pointer items-center justify-between gap-3 rounded-xl border border-bordure-forte bg-white px-4 text-left font-display text-[16px] font-bold md:hidden">
        <span className="min-w-0 truncate">{onglets.find((o) => o.code === ouvert)?.label}</span>
        <span className="flex shrink-0 items-center gap-2 text-[13px] font-semibold text-secondaire">
          {alerte && point(alerte.code)}{onglets.length} onglets<ChevronDown size={18} aria-hidden />
        </span>
      </button>
      <Sheet open={liste} onOpenChange={setListe} title="Onglets du projet" description={description}>
        <div className="grid grid-cols-2 gap-2">
          {onglets.map((o) => (
            <button key={o.code} type="button" onClick={() => choisir(o.code)} aria-current={ouvert === o.code ? "page" : undefined}
              className={cn("flex min-h-[52px] cursor-pointer items-center rounded-xl px-3 text-left text-[14px] leading-snug",
                ouvert === o.code ? "bg-marine/5 font-semibold text-marine ring-2 ring-marine" : "bg-fond text-texte")}>
              {o.label}{point(o.code)}
            </button>
          ))}
        </div>
      </Sheet>

      <div ref={ligne} className="relative flex max-md:hidden">
        <div role="tablist" aria-label="Onglets du projet" className="flex min-w-0">
          {surLigne.map((o) => (
            <button key={o.code} role="tab" type="button" aria-selected={ouvert === o.code} onClick={() => choisir(o.code)}
              className={cn(ONGLET, "-mb-px cursor-pointer", ouvert === o.code ? "border-marine text-marine" : "border-transparent text-secondaire hover:text-marine")}>
              {o.label}{point(o.code)}
            </button>
          ))}
        </div>
        {caches.length > 0 && (
          <div ref={plus} className="relative ml-auto">
            <button ref={boutonPlus} type="button" aria-expanded={menu} aria-label={`Plus d'onglets : ${caches.length}${alerteCachee ? `. ${alerte!.texte}` : ""}`} onClick={() => setMenu(!menu)}
              className={cn(ONGLET, "-mb-px flex cursor-pointer items-center gap-1 border-transparent hover:text-marine", menu ? "text-marine" : "text-secondaire")}>
              Plus ({caches.length}){alerteCachee && point(alerte!.code)}<ChevronDown size={15} aria-hidden className={cn("transition-transform", menu && "rotate-180")} />
            </button>
            {menu && (
              <div className="absolute right-0 top-full z-10 mt-1 max-h-[70vh] min-w-[230px] overflow-y-auto rounded-xl border border-bordure bg-white p-1.5 shadow-lg">
                {caches.map((o) => (
                  <button key={o.code} type="button" onClick={() => choisir(o.code)}
                    className="flex min-h-10 w-full cursor-pointer items-center rounded-lg px-3 py-2 text-left text-[14px] font-semibold text-texte hover:bg-fond hover:text-marine">
                    {o.label}{point(o.code)}
                  </button>
                ))}
              </div>
            )}
          </div>
        )}
        {/* Copie invisible : largeur réelle de chaque onglet, puis du bouton « Plus ». */}
        <div className="pointer-events-none invisible absolute left-0 top-0 h-0 overflow-hidden" aria-hidden>
          <div ref={mesure} className="flex w-max">
            {onglets.map((o) => <span key={o.code} data-code={o.code} className={ONGLET}>{o.label}{point(o.code)}</span>)}
            <span className={cn(ONGLET, "flex items-center gap-1")}>Plus ({onglets.length}){alerte && <span className="ml-2 h-2 w-2" />}<ChevronDown size={15} /></span>
          </div>
        </div>
      </div>
    </div>
  );
}
