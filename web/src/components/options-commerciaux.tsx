export type CommercialPropose = { id: string; nom: string; agent: boolean; fonction: string };

/** Choix du commercial : les agents commerciaux, puis les ingénieurs, chefs de projet et directeurs, avec leur fonction. */
export function OptionsCommerciaux({ liste }: { liste: CommercialPropose[] }) {
  const agents = liste.filter((c) => c.agent);
  const autres = liste.filter((c) => !c.agent);
  return (
    <>
      {agents.length > 0 && <optgroup label="Agents commerciaux">{agents.map((c) => <option key={c.id} value={c.id}>{c.nom}</option>)}</optgroup>}
      {autres.length > 0 && <optgroup label="Ingénieurs et direction">{autres.map((c) => <option key={c.id} value={c.id}>{c.nom} ({c.fonction.toLowerCase()})</option>)}</optgroup>}
    </>
  );
}
