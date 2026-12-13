"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { useParams } from "next/navigation";
import { ArrowLeft } from "lucide-react";
import { api, ApiError } from "@/lib/api";
import { AttenteFiche } from "@/components/ui/attente";
import { Badge } from "@/components/ui/badge";
import { SOCIETES, STATUTS_PROSPECT } from "../../commun/libelles";
import { texteErreur } from "../../parametres/utilitaires";
import type { OptionsProspect, Referentiels } from "../../prospects/types";
import { Affaires } from "./affaires";
import { Chronologie } from "./chronologie";
import { Conditions } from "./conditions";
import { Credit } from "./credit";
import { Actions, CompleterCoordonnees, type DetailFiche, EditionFiche, Identite, Qualification } from "./identite";

/** Fiche commerciale : identité et coordonnées, qualification, conditions par société, crédit (ouverture de compte, plafond), affaires, comptes rendus. */
export default function FichePage() {
  const { id } = useParams<{ id: string }>();
  const [vue, setVue] = useState<DetailFiche | null>(null);
  const [options, setOptions] = useState<OptionsProspect | null>(null);
  const [referentiels, setReferentiels] = useState<Referentiels | null>(null);
  const [erreur, setErreur] = useState("");
  const [edition, setEdition] = useState(false);
  const [coordonnees, setCoordonnees] = useState(false);

  const recharger = useCallback(async () => {
    try { setVue(await api<DetailFiche>(`/commercial/fiches/${id}`)); setErreur(""); }
    catch (e) { setErreur(e instanceof ApiError && e.status === 404 ? "Cette fiche n'existe pas ou n'est pas accessible." : texteErreur(e, "La fiche n'a pas pu être chargée.")); }
  }, [id]);
  useEffect(() => { recharger(); }, [recharger]);
  // Listes des formulaires : les options des prospects, sinon les référentiels (lecture ouverte à toute personne connectée).
  useEffect(() => {
    api<Referentiels>("/commercial/parametres/referentiels").then(setReferentiels).catch(() => undefined);
    api<OptionsProspect>("/commercial/prospects/options").then(setOptions).catch(() => setOptions(null));
  }, []);

  if (!vue) return erreur ? (
    <div className="max-w-3xl">
      <div role="alert" className="rounded-lg bg-rouge-fond px-4 py-3 text-rouge-texte">{erreur}</div>
      <Link href="/commercial/prospects" className="mt-4 inline-block text-[13px] font-semibold text-marine hover:underline">Retour aux prospects</Link>
    </div>
  ) : <AttenteFiche />;

  const { fiche: f } = vue;
  const prospect = f.statut === "prospect";
  const s = STATUTS_PROSPECT[f.statutProspect] ?? { label: f.statutProspect, ton: "neutre" as const };
  // Sans le droit des prospects, les listes viennent des référentiels de l'équipe commerciale.
  const listes: OptionsProspect | null = options ?? (referentiels ? {
    entiteParDefaut: "", commerciaux: [], droits: { peutCreer: false, peutImporter: false, peutExporter: false, peutAffecter: false, peutArchiver: false, voitCoordonnees: false },
    sources: referentiels.listes.source ?? [], segments: referentiels.listes.segment ?? [], produits: referentiels.listes.produit ?? [],
  } : null);
  const titulaires = vue.conditions.filter((c) => c.commercialNom).map((c) => `${c.commercialNom} (${SOCIETES[c.entite] ?? c.entite})`).join(", ");

  return (
    <div className="max-w-5xl">
      <Link href={prospect ? "/commercial/prospects" : "/commercial/clients"} className="inline-flex items-center gap-1.5 text-[13px] font-semibold text-secondaire hover:text-texte">
        <ArrowLeft className="h-4 w-4" aria-hidden />{prospect ? "Prospects" : "Portefeuille clients"}
      </Link>
      <div className="mt-3 flex flex-wrap items-center gap-3">
        <h1 className="font-display text-2xl font-bold">{f.raisonSociale}</h1>
        {prospect ? <Badge ton={s.ton}>{s.label}</Badge> : <Badge ton="vert">Client</Badge>}
        {f.archive && <Badge ton="neutre">Archivé</Badge>}
      </div>
      <p className="mt-1 text-[13px] text-secondaire">
        {titulaires ? `Suivi par ${titulaires}` : "Aucun commercial titulaire : à affecter"}
        {f.devenuClientLe && ` · client depuis le ${new Date(f.devenuClientLe).toLocaleDateString("fr-FR")}`}
      </p>

      {vue.alertes.length > 0 && (
        <div role="alert" className="mt-4 rounded-lg border border-orange-texte/40 bg-orange-fond px-4 py-3 text-[13px] text-orange-texte">
          {vue.alertes.map((a) => <p key={a}>{a}</p>)}
        </div>
      )}

      <div className="mt-5 flex flex-col gap-5">
        <Qualification vue={vue} recharger={recharger} />
        <Identite vue={vue} options={listes} onModifier={() => setEdition(true)} onCompleter={() => setCoordonnees(true)} />
        <Conditions vue={vue} referentiels={referentiels} recharger={recharger} />
        <Credit ficheId={f.id} recharger={recharger} />
        <Affaires vue={vue} />
        <Chronologie vue={vue} recharger={recharger} />
        <Actions vue={vue} recharger={recharger} />
      </div>

      <EditionFiche vue={vue} options={listes} ouvert={edition} onFermer={() => setEdition(false)} recharger={recharger} />
      <CompleterCoordonnees ficheId={f.id} ouvert={coordonnees} onFermer={() => setCoordonnees(false)} recharger={recharger} />
    </div>
  );
}
