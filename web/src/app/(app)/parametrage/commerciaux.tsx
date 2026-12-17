"use client";

import { useEffect, useState } from "react";
import { Plus, Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { peutEcrire, useAuth } from "@/lib/auth";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";

export type Commercial = { id: string; nom: string; actif: boolean; usages: number; detail: string };

/**
 * Équipe commerciale : les agents proposés comme commercial sur les projets, devis, affaires et demandes de devis (utilisateurs de fonction « technico-commercial »).
 * On peut ajouter, renommer, retirer de la liste (désactiver) et supprimer un commercial. Un commercial qui porte des pièces ne se supprime pas :
 * le bouton propose de le retirer de la liste, et ces pièces gardent son nom.
 */
export function CommerciauxParam({ integre, onChange }: { integre?: boolean; onChange?: () => void } = {}) {
  const { user } = useAuth();
  const [liste, setListe] = useState<Commercial[] | null>(null);
  const [noms, setNoms] = useState<Record<string, string>>({});
  const [prenom, setPrenom] = useState("");
  const [nom, setNom] = useState("");
  const [email, setEmail] = useState("");
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);
  const [envoi, setEnvoi] = useState(false);

  const recevoir = (r: { commerciaux: Commercial[] }) => { setListe(r.commerciaux); setNoms(Object.fromEntries(r.commerciaux.map((c) => [c.id, c.nom]))); };
  useEffect(() => { api<{ commerciaux: Commercial[] }>("/commerciaux").then(recevoir).catch(() => setMessage({ ok: false, texte: "Chargement impossible." })); }, []);

  const modifiable = peutEcrire(user, "commerciaux");
  if (!liste || (!modifiable && !integre)) return null;

  async function agir(f: () => Promise<{ commerciaux: Commercial[] }>, texte: string) {
    setEnvoi(true); setMessage(null);
    try { recevoir(await f()); setMessage({ ok: true, texte }); onChange?.(); return true; }
    catch (e) { setMessage({ ok: false, texte: e instanceof ApiError ? (e.errors ? Object.values(e.errors)[0]?.[0] ?? e.message : e.message) : "Enregistrement impossible." }); return false; }
    finally { setEnvoi(false); }
  }
  const maj = (c: Commercial, corps: { nom: string; actif: boolean }, texte: string) =>
    agir(() => api(`/commerciaux/${c.id}`, { method: "PUT", body: JSON.stringify(corps) }), texte);
  // Un commercial utilisé ne se supprime pas : on le retire de la liste, avec le message qui l'explique.
  const supprimer = (c: Commercial) => c.usages > 0
    ? (c.actif ? maj(c, { nom: c.nom, actif: false }, `${c.nom} porte ${c.detail} : il ne peut pas être supprimé, il est retiré de la liste (désactivé) et ces pièces gardent son nom.`)
      : setMessage({ ok: false, texte: `${c.nom} porte ${c.detail} : il ne peut pas être supprimé. Il est déjà retiré de la liste.` }))
    : agir(() => api(`/commerciaux/${c.id}`, { method: "DELETE" }), `${c.nom} supprimé.`);

  return (
    <div className={cn(!integre && "rounded-xl border border-bordure bg-white p-6")}>
      <h2 className="text-[15px] font-bold">Équipe commerciale</h2>
      <p className="mt-1 text-[13px] text-secondaire">
        Les agents proposés comme commercial sur les projets, les devis et les demandes de devis. Un commercial retiré n&apos;est plus proposé mais reste affiché sur les pièces qu&apos;il porte déjà.
        Un commercial qui a des projets, devis, affaires, clients ou demandes de devis ne se supprime pas : retirez-le de la liste.
      </p>
      <ul className="mt-4 divide-y divide-bordure rounded-lg border border-bordure">
        {liste.map((c) => (
          <li key={c.id} className="flex flex-wrap items-center gap-3 px-3 py-2.5">
            <Input className="h-9 min-w-[200px] flex-1" disabled={!modifiable} aria-label={`Nom de ${c.nom}`} value={noms[c.id] ?? ""} onChange={(e) => setNoms({ ...noms, [c.id]: e.target.value })} />
            <span className={cn("text-[12px] font-semibold", c.actif ? "text-vert-texte" : "text-attenue")}>{c.actif ? "Proposé" : "Retiré"}</span>
            <span className="w-28 shrink-0 text-right text-[12px] text-attenue" title={c.detail}>{c.usages > 0 ? c.detail : ""}</span>
            {modifiable && (
              <>
                <Button size="sm" variant="outline" disabled={envoi || (noms[c.id] ?? "").trim() === c.nom} onClick={() => maj(c, { nom: noms[c.id], actif: c.actif }, "Nom enregistré.")}>Renommer</Button>
                <Button size="sm" variant="outline" disabled={envoi} onClick={() => maj(c, { nom: c.nom, actif: !c.actif }, c.actif ? "Commercial retiré de la liste." : "Commercial de nouveau proposé.")}>{c.actif ? "Retirer" : "Remettre"}</Button>
                <Button size="icon" variant="ghost" disabled={envoi} aria-label={`Supprimer ${c.nom}`}
                  title={c.usages > 0 ? "Utilisé : il sera retiré de la liste au lieu d'être supprimé" : "Supprimer"} onClick={() => supprimer(c)}><Trash2 size={15} /></Button>
              </>
            )}
          </li>
        ))}
        {liste.length === 0 && <li className="px-3 py-4 text-center text-[13px] text-attenue">Aucun commercial pour l&apos;instant.</li>}
      </ul>

      {modifiable && (
        <>
          <h3 className="mt-5 text-[14px] font-bold">Ajouter un commercial</h3>
          <div className="mt-2 grid gap-3 sm:grid-cols-3">
            <Field label="Prénom"><Input value={prenom} onChange={(e) => setPrenom(e.target.value)} /></Field>
            <Field label="Nom"><Input value={nom} onChange={(e) => setNom(e.target.value)} /></Field>
            <Field label="Adresse email"><Input type="email" value={email} onChange={(e) => setEmail(e.target.value)} /></Field>
          </div>
          <p className="mt-2 text-[12px] text-attenue">Le compte est créé sans mot de passe connu : le commercial ne peut pas se connecter tant qu&apos;un responsable des accès ne lui en donne un (Paramétrage, Accès).</p>
          <div className="mt-3 flex flex-wrap items-center gap-3">
            <Button disabled={envoi || !prenom.trim() || !nom.trim() || !email.trim()}
              onClick={async () => { if (await agir(() => api("/commerciaux", { method: "POST", body: JSON.stringify({ prenom, nom, email }) }), "Commercial ajouté.")) { setPrenom(""); setNom(""); setEmail(""); } }}>
              <Plus size={15} />Ajouter
            </Button>
          </div>
        </>
      )}
      {message && <p role={message.ok ? "status" : "alert"} className={cn("mt-3 text-[13px]", message.ok ? "text-vert-texte" : "text-rouge-texte")}>{message.texte}</p>}
    </div>
  );
}
