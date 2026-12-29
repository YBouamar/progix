"use client";

import { useEffect, useState } from "react";
import { Plus, Trash2 } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/input";

type Commercial = { id: string; nom: string; actif: boolean; usages: number; detail: string };
type Vue = { modifiable: boolean; commerciaux: Commercial[] };

/**
 * Commerciaux proposés sur la fiche du projet : les utilisateurs de fonction « agent commercial ».
 * Créer, renommer, retirer (désactiver) ou supprimer. La suppression est logique : le compte est désactivé et sort des listes, les projets et devis gardent son nom.
 */
export function CommerciauxParam({ integre, onChange }: { integre?: boolean; onChange?: () => void } = {}) {
  const [vue, setVue] = useState<Vue | null>(null);
  const [noms, setNoms] = useState<Record<string, string>>({});
  const [prenom, setPrenom] = useState("");
  const [nom, setNom] = useState("");
  const [email, setEmail] = useState("");
  const [message, setMessage] = useState<{ ok: boolean; texte: string } | null>(null);
  const [envoi, setEnvoi] = useState(false);

  const recevoir = (r: Vue) => { setVue(r); setNoms(Object.fromEntries(r.commerciaux.map((c) => [c.id, c.nom]))); };
  useEffect(() => { api<Vue>("/commerciaux").then(recevoir).catch(() => undefined); }, []);
  // Dans le Paramétrage, le bloc disparaît pour qui ne peut pas écrire ; depuis la fiche du projet, le bouton d'accès l'a déjà filtré.
  if (!vue || (!integre && !vue.modifiable)) return null;

  async function agir(f: () => Promise<Vue>, texte: string) {
    setEnvoi(true); setMessage(null);
    try { recevoir(await f()); setMessage({ ok: true, texte }); onChange?.(); return true; }
    catch (e) { setMessage({ ok: false, texte: e instanceof ApiError ? (e.errors ? Object.values(e.errors)[0]?.[0] ?? e.message : e.message) : "Enregistrement impossible." }); return false; }
    finally { setEnvoi(false); }
  }
  const maj = (c: Commercial, corps: { nom: string; actif: boolean }, texte: string) =>
    agir(() => api<Vue>(`/commerciaux/${c.id}`, { method: "PUT", body: JSON.stringify(corps) }), texte);
  const supprimer = (c: Commercial) => {
    const pieces = c.usages > 0 ? ` Les pièces qui le portent (${c.detail}) gardent son nom et leur lien.` : "";
    if (!window.confirm(`Supprimer ${c.nom} ?\n\nSon compte sera désactivé : il ne pourra plus se connecter et ne sera plus proposé dans les listes.${pieces} L'historique est conservé.`)) return;
    agir(() => api<Vue>(`/commerciaux/${c.id}`, { method: "DELETE" }), "Commercial supprimé : compte désactivé, historique conservé.");
  };

  return (
    <div className={cn(!integre && "rounded-xl border border-bordure bg-white p-6")}>
      {!integre && <h2 className="text-[15px] font-bold">Projets : équipe commerciale</h2>}
      {!integre && (
        <p className="mt-1 text-[13px] text-secondaire">
          Les agents commerciaux proposés sur la fiche du projet et dans le Planning. Les ingénieurs, chefs de projet et directeurs actifs y sont aussi proposés, sans figurer ici. « Retirer » le masque des listes en gardant le compte actif ; « Supprimer » désactive son compte et garde l&apos;historique : les projets et devis gardent son nom.
        </p>
      )}
      <ul className={cn("divide-y divide-bordure rounded-lg border border-bordure", !integre && "mt-4")}>
        {vue.commerciaux.map((c) => (
          <li key={c.id} className="flex flex-wrap items-center gap-3 px-3 py-2.5">
            <Input className="h-9 min-w-[200px] flex-1" aria-label={`Nom de ${c.nom}`} value={noms[c.id] ?? ""} onChange={(e) => setNoms({ ...noms, [c.id]: e.target.value })} />
            <span className="w-24 shrink-0 text-right text-[12px] text-attenue" title={c.detail}>{c.usages > 0 ? c.detail : ""}</span>
            <span className={cn("text-[12px] font-semibold", c.actif ? "text-vert-texte" : "text-attenue")}>{c.actif ? "Proposé" : "Retiré"}</span>
            <Button size="sm" variant="outline" disabled={envoi || (noms[c.id] ?? "").trim() === c.nom} onClick={() => maj(c, { nom: noms[c.id], actif: c.actif }, "Nom enregistré.")}>Renommer</Button>
            <Button size="sm" variant="outline" disabled={envoi} onClick={() => maj(c, { nom: c.nom, actif: !c.actif }, c.actif ? "Commercial retiré de la liste." : "Commercial de nouveau proposé.")}>{c.actif ? "Retirer" : "Remettre"}</Button>
            <Button size="icon" variant="ghost" disabled={envoi} aria-label={`Supprimer ${c.nom}`} title="Supprimer : compte désactivé, historique conservé" onClick={() => supprimer(c)}><Trash2 size={15} /></Button>
          </li>
        ))}
        {vue.commerciaux.length === 0 && <li className="px-3 py-4 text-center text-[13px] text-attenue">Aucun commercial pour l&apos;instant.</li>}
      </ul>

      <h3 className="mt-5 text-[14px] font-bold">Ajouter un commercial</h3>
      <div className="mt-2 grid gap-3 sm:grid-cols-3">
        <Field label="Prénom"><Input value={prenom} onChange={(e) => setPrenom(e.target.value)} /></Field>
        <Field label="Nom"><Input value={nom} onChange={(e) => setNom(e.target.value)} /></Field>
        <Field label="Adresse email"><Input type="email" value={email} onChange={(e) => setEmail(e.target.value)} /></Field>
      </div>
      <p className="mt-2 text-[12px] text-attenue">Le compte est créé sans mot de passe connu : le commercial ne peut pas se connecter tant qu&apos;un responsable des accès ne lui en donne pas un (Paramétrage, Accès).</p>
      <div className="mt-3 flex flex-wrap items-center gap-3">
        <Button disabled={envoi || !prenom.trim() || !nom.trim() || !email.trim()}
          onClick={async () => { if (await agir(() => api<Vue>("/commerciaux", { method: "POST", body: JSON.stringify({ prenom, nom, email }) }), "Commercial ajouté.")) { setPrenom(""); setNom(""); setEmail(""); } }}>
          <Plus size={15} />Ajouter
        </Button>
        {message && <span role={message.ok ? "status" : "alert"} className={cn("text-[13px]", message.ok ? "text-vert-texte" : "text-rouge-texte")}>{message.texte}</span>}
      </div>
    </div>
  );
}
