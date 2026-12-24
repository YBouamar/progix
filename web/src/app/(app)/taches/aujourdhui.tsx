"use client";

import { useRef, useState } from "react";
import { ChevronDown, Plus } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Cartes } from "./lignes";
import { nouvelleCle, type JourTaches, type Tache } from "./types";

/** Saisie rapide : un titre, Entrée, et la tâche est pour aujourd'hui, à soi. */
function SaisieRapide({ jour, onCree }: { jour: string; onCree: () => void }) {
  const [titre, setTitre] = useState("");
  const [erreur, setErreur] = useState("");
  const enCours = useRef(false);
  const cle = useRef("");

  async function creer(e: React.FormEvent) {
    e.preventDefault();
    if (enCours.current || !titre.trim()) return;
    enCours.current = true;
    cle.current ||= nouvelleCle();
    setErreur("");
    try {
      await api("/taches", { method: "POST", body: JSON.stringify({ titre, echeance: jour, cle: cle.current }) });
      cle.current = "";
      setTitre("");
      onCree();
    } catch (x) { setErreur(x instanceof ApiError ? x.errors?.titre?.[0] ?? x.message : "Enregistrement impossible."); }
    finally { enCours.current = false; }
  }

  return (
    <form onSubmit={creer} className="mb-6">
      <div className="flex gap-2">
        <Input value={titre} maxLength={200} onChange={(e) => setTitre(e.target.value)} aria-label="Ajouter une tâche pour aujourd'hui" placeholder="À faire aujourd'hui" className="h-11" enterKeyHint="done" />
        <Button type="submit" variant="outline" className="h-11" disabled={!titre.trim()}><Plus size={16} aria-hidden />Ajouter</Button>
      </div>
      {erreur && <p role="alert" className="mt-2 text-[13px] text-rouge-texte">{erreur}</p>}
    </form>
  );
}

export function Aujourdhui({ donnees, onOuvrir, onRealiser, onCree }: { donnees: JourTaches; onOuvrir: (id: string) => void; onRealiser: (t: Tache) => void; onCree: () => void }) {
  const [deplie, setDeplie] = useState(false);
  const { retard, aujourdhui, enCours, terminees, jour } = donnees;
  const groupes = [{ titre: "En retard", items: retard }, { titre: "Aujourd'hui", items: aujourdhui }, { titre: "En cours, sans échéance", items: enCours }].filter((g) => g.items.length > 0);
  return (
    <div className="max-w-3xl">
      <SaisieRapide jour={jour} onCree={onCree} />
      {groupes.map((g) => (
        <section key={g.titre} aria-label={g.titre} className="mb-6">
          <h2 className={cn("mb-2 text-[15px] font-bold", g.titre === "En retard" && "text-rouge-texte")}>{g.titre} <span className="font-display text-attenue">{g.items.length}</span></h2>
          <Cartes items={g.items} aujourdhui={jour} onOuvrir={onOuvrir} onRealiser={onRealiser} />
        </section>
      ))}
      {groupes.length === 0 && (
        <div className="mb-6 rounded-xl border border-bordure bg-white px-6 py-12 text-center">
          <div className="font-display font-bold">Rien à faire aujourd&apos;hui</div>
          <div className="text-secondaire">Vos tâches du jour, en retard ou en cours s&apos;afficheront ici.</div>
        </div>
      )}
      {terminees.length > 0 && (
        <section aria-label="Terminées aujourd'hui">
          <button type="button" aria-expanded={deplie} onClick={() => setDeplie(!deplie)} className="mb-2 flex min-h-9 cursor-pointer items-center gap-2 text-[15px] font-bold">
            <ChevronDown size={16} aria-hidden className={cn("transition-transform", !deplie && "-rotate-90")} />Terminées aujourd&apos;hui <span className="font-display text-attenue">{terminees.length}</span>
          </button>
          {deplie && <Cartes items={terminees} aujourdhui={jour} onOuvrir={onOuvrir} onRealiser={onRealiser} />}
        </section>
      )}
    </div>
  );
}
