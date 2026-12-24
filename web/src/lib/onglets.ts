/**
 * Onglets qui tiennent sur la ligne ; les autres passent dans le menu « Plus ». L'ordre ne change jamais.
 * `garder` : onglets à montrer en priorité, du plus important au moins important (celui qui est ouvert, puis Documents).
 */
export function ongletsVisibles(onglets: { code: string; largeur: number }[], disponible: number, largeurPlus: number, garder: string[]): string[] {
  const total = onglets.reduce((s, o) => s + o.largeur, 0);
  if (total <= disponible) return onglets.map((o) => o.code);
  let reste = disponible - largeurPlus;
  const pris = new Set<string>();
  for (const code of garder) {
    const o = onglets.find((x) => x.code === code);
    // Le premier (l'onglet ouvert) reste sur la ligne quoi qu'il arrive.
    if (o && !pris.has(code) && (pris.size === 0 || o.largeur <= reste)) { pris.add(code); reste -= o.largeur; }
  }
  for (const o of onglets) {
    if (pris.has(o.code)) continue;
    if (o.largeur > reste) break;
    pris.add(o.code); reste -= o.largeur;
  }
  return onglets.filter((o) => pris.has(o.code)).map((o) => o.code);
}
