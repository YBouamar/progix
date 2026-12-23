"use client";

import { useEffect, useRef, useState } from "react";
import { CHAMPS_COORDONNEES, CHAMPS_MORALE, CHAMPS_PHYSIQUE, PARTENAIRES, type Champ } from "@/lib/informations";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/input";

type Etat = "chargement" | "sans_lien" | "refuse" | "indisponible" | "saisie" | "envoye";
type Nature = "morale" | "physique";
type Valeurs = Record<string, string>;

const REMPLISSAGE: Record<string, string> = {
  raisonSociale: "organization", prenom: "given-name", nomFamille: "family-name", adresse: "street-address", ville: "address-level2", telephone: "tel", email: "email", dateNaissance: "bday",
};
const CHAMPS_PARTENAIRE: Champ[] = [{ cle: "nom", label: "Nom", large: true, max: 200 }, ...CHAMPS_COORDONNEES.filter((c) => c.cle !== "ville")];

/** Appel des deux seuls points d'accès publics : sans cookie, le jeton toujours dans le corps. */
const appeler = (geste: "ouvrir" | "envoyer", corps: unknown) => fetch(`/api/public/informations/${geste}`, {
  method: "POST", credentials: "omit", cache: "no-store", referrerPolicy: "no-referrer", headers: { "Content-Type": "application/json" }, body: JSON.stringify(corps),
});

export function Formulaire() {
  const [etat, setEtat] = useState<Etat>("chargement");
  const [message, setMessage] = useState("");
  const [expireLe, setExpireLe] = useState("");
  const [nature, setNature] = useState<Nature>("morale");
  const [v, setV] = useState<Valeurs>({});
  const [erreurs, setErreurs] = useState<Record<string, string[]>>({});
  const [envoi, setEnvoi] = useState(false);
  // Le jeton reste en mémoire de la page : ni stockage du navigateur, ni barre d'adresse.
  const jeton = useRef("");
  const coupure = useRef(false);

  useEffect(() => {
    const lire = async () => {
      // Une ponctuation collée au lien par la messagerie est ignorée.
      const lu = /^[\w-]{43}/.exec(window.location.hash.slice(1))?.[0] ?? window.location.hash.slice(1);
      if (lu) {
        jeton.current = lu;
        window.history.replaceState(null, "", window.location.pathname);
      }
      if (!jeton.current) { setEtat("sans_lien"); return; }
      setEtat("chargement");
      try {
        const r = await appeler("ouvrir", { jeton: jeton.current });
        const d = await r.json().catch(() => ({}));
        if (r.ok) { setExpireLe(d.expireLe); setEtat("saisie"); }
        else { setMessage(d.message ?? ""); setEtat(r.status === 404 ? "refuse" : "indisponible"); }
      } catch { setMessage(""); setEtat("indisponible"); }
    };
    void lire();
    // Un autre lien collé dans le même onglet ne recharge pas la page.
    const change = () => { if (window.location.hash.length > 1) void lire(); };
    window.addEventListener("hashchange", change);
    return () => window.removeEventListener("hashchange", change);
  }, []);

  // Premier champ en erreur amené à l'écran.
  useEffect(() => {
    if (Object.keys(erreurs).length > 0) document.querySelector<HTMLElement>("[aria-invalid=true]")?.focus();
  }, [erreurs]);

  async function envoyer(e: React.FormEvent) {
    e.preventDefault();
    setEnvoi(true); setErreurs({}); setMessage("");
    const prendre = (champs: Champ[], prefixe = "") => Object.fromEntries(champs.map((c) => [c.cle, (v[prefixe + c.cle] ?? "").trim()]).filter(([, x]) => x));
    const informations = {
      nature, ...prendre([...(nature === "morale" ? CHAMPS_MORALE : CHAMPS_PHYSIQUE), ...CHAMPS_COORDONNEES]),
      ...Object.fromEntries(PARTENAIRES.map((p) => [p.cle, prendre(CHAMPS_PARTENAIRE, `${p.cle}.`)]).filter(([, x]) => Object.keys(x).length > 0)),
    };
    try {
      const r = await appeler("envoyer", { jeton: jeton.current, informations });
      const d = await r.json().catch(() => ({}));
      if (r.ok) { jeton.current = ""; setV({}); setEtat("envoye"); window.scrollTo(0, 0); }
      else if (r.status === 404) {
        setMessage(coupure.current ? "Ce lien a déjà servi ou n'est plus valable. Si la connexion a été coupée pendant l'envoi, vos informations ont pu être transmises : vérifiez auprès de la personne qui vous a envoyé le lien." : d.message ?? "");
        setEtat("refuse"); window.scrollTo(0, 0);
      }
      else if (d.errors) { setErreurs(d.errors); setMessage("Corrigez les champs signalés, puis renvoyez."); }
      else setMessage(d.message ?? "L'envoi n'a pas abouti. Réessayez dans quelques minutes.");
    } catch { coupure.current = true; setMessage("Connexion impossible. Vérifiez votre réseau, puis renvoyez : votre saisie est toujours là."); }
    finally { setEnvoi(false); }
  }

  const champ = (c: Champ, prefixe = "") => {
    const cle = prefixe + c.cle, erreur = erreurs[cle]?.[0];
    const maj = (x: string) => setV((y) => ({ ...y, [cle]: x }));
    return (
      <Field key={cle} label={c.label} required={c.requis} error={erreur} className={c.large ? "sm:col-span-2" : undefined}>
        {c.choix ? <Select value={v[cle] ?? ""} onChange={(e) => maj(e.target.value)} className="h-11"><option value="">Choisir</option>{c.choix.map((x) => <option key={x}>{x}</option>)}</Select>
          : <Input type={c.type} inputMode={c.inputMode} maxLength={c.max} value={v[cle] ?? ""} aria-invalid={!!erreur} className="h-11"
              autoComplete={prefixe ? "off" : REMPLISSAGE[c.cle] ?? "off"} onChange={(e) => maj(e.target.value)} />}
      </Field>
    );
  };

  return (
    <main className="min-h-screen bg-fond px-4 py-6 sm:py-10">
      <div className="mx-auto w-full max-w-2xl">
        {/* Balise simple : le composant Image pose un style en ligne, que la politique de sécurité de cette page refuse. */}
        {/* eslint-disable-next-line @next/next/no-img-element */}
        <img src="/marque/logo-horizontal.png" alt="PROGIX" width={160} height={48} className="h-auto w-36" />
        {etat === "chargement" && <p role="status" className="mt-6 text-secondaire">Vérification du lien...</p>}
        {(etat === "sans_lien" || etat === "refuse" || etat === "indisponible") && (
          <div role="alert" className="mt-6 rounded-xl border border-bordure bg-white p-6">
            <h1 className="font-display text-xl font-bold">{etat === "sans_lien" ? "Ouvrez le lien reçu" : etat === "refuse" ? "Lien non valable" : "Page momentanément indisponible"}</h1>
            <p className="mt-2 text-secondaire">
              {etat === "sans_lien" ? "Cette page s'ouvre avec le lien complet qui vous a été envoyé. Ouvrez-le de nouveau depuis votre message."
                : message || (etat === "refuse" ? "Demandez un nouveau lien à la personne qui vous l'a envoyé." : "Vérifiez votre réseau, puis ouvrez de nouveau le lien reçu.")}
            </p>
          </div>
        )}
        {etat === "envoye" && (
          <div role="status" className="mt-6 rounded-xl border border-bordure bg-white p-6">
            <h1 className="font-display text-xl font-bold">Vos informations ont été transmises</h1>
            <p className="mt-2 text-secondaire">Merci. Vous pouvez fermer cette page. Pour une correction, adressez-vous à la personne qui vous a envoyé le lien.</p>
          </div>
        )}
        {etat === "saisie" && (
          <form onSubmit={envoyer} noValidate className="mt-6 space-y-4">
            <div>
              <h1 className="font-display text-2xl font-bold">Vos informations</h1>
              <p className="mt-1 text-secondaire">
                Seuls les champs marqués d&apos;une étoile sont obligatoires. Ce lien est valable jusqu&apos;au {new Date(expireLe).toLocaleDateString("fr-FR", { timeZone: "Africa/Casablanca" })} et ne sert qu&apos;une fois.
              </p>
            </div>
            <Section titre="Vous êtes">
              <div role="radiogroup" aria-label="Vous êtes" className="flex rounded-lg border border-bordure-forte p-0.5 sm:col-span-2">
                {([["morale", "Une société"], ["physique", "Un particulier"]] as const).map(([n, label]) => (
                  <button key={n} type="button" role="radio" aria-checked={nature === n} onClick={() => setNature(n)}
                    className={cn("h-11 flex-1 cursor-pointer rounded-md px-3 text-sm font-semibold", nature === n ? "bg-marine text-white" : "text-secondaire")}>{label}</button>
                ))}
              </div>
              {(nature === "morale" ? CHAMPS_MORALE : CHAMPS_PHYSIQUE).map((c) => champ(c))}
            </Section>
            <Section titre="Vos coordonnées">{CHAMPS_COORDONNEES.map((c) => champ(c))}</Section>
            <div>
              <h2 className="font-display text-lg font-bold">Les partenaires de votre projet</h2>
              <p className="text-secondaire">Facultatif : remplissez ceux que vous connaissez.</p>
            </div>
            {PARTENAIRES.map((p) => <Section key={p.cle} titre={p.label}>{CHAMPS_PARTENAIRE.map((c) => champ(c, `${p.cle}.`))}</Section>)}
            <p className="text-[13px] text-secondaire">
              Ces informations servent à l&apos;entreprise qui vous a envoyé ce lien pour préparer votre dossier : devis, contrat, factures et suivi du chantier. Pour les corriger ou les faire supprimer, adressez-vous à elle.
            </p>
            {message && <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{message}</div>}
            <Button type="submit" disabled={envoi} className="h-12 w-full sm:w-auto sm:px-8">{envoi ? "Envoi en cours..." : "Envoyer mes informations"}</Button>
          </form>
        )}
      </div>
    </main>
  );
}

function Section({ titre, children }: { titre: string; children: React.ReactNode }) {
  return (
    <section aria-label={titre} className="rounded-xl border border-bordure bg-white p-4 sm:p-5">
      <h2 className="mb-3 font-display text-[16px] font-bold">{titre}</h2>
      <div className="grid gap-4 sm:grid-cols-2">{children}</div>
    </section>
  );
}
