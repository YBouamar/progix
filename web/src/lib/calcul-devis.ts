/**
 * Calcul en direct du devis, au centime près celui du serveur (`Devis/Domain/Calcul.cs`). Les nombres saisis sont repris en décimal exact :
 * en virgule flottante, un prix ou un demi-centime tomberait parfois du mauvais côté.
 */
type Exact = { n: bigint; e: number };

const ZERO = BigInt(0), UN = BigInt(1), DEUX = BigInt(2), CENT = BigInt(100);
const dix = (e: number) => BigInt("1" + "0".repeat(e));

/** Valeur décimale d'un nombre tel qu'il s'écrit, donc tel qu'il part au serveur : n / 10^e. */
function exact(v: number): Exact {
  const m = /^(-?)(\d+)(?:\.(\d+))?(?:e([+-]\d+))?$/.exec(String(v));
  if (!m) return { n: ZERO, e: 0 };
  const decimales = m[3] ?? "", e = decimales.length - Number(m[4] ?? 0);
  const n = BigInt(m[1] + m[2] + decimales);
  return e >= 0 ? { n, e } : { n: n * dix(-e), e: 0 };
}
const fois = (a: Exact, b: Exact): Exact => ({ n: a.n * b.n, e: a.e + b.e });
const plus = (a: Exact, b: Exact): Exact => { const e = Math.max(a.e, b.e); return { n: a.n * dix(e - a.e) + b.n * dix(e - b.e), e }; };

/** Centimes entiers d'un montant, demi-centime vers le centime pair (Math.Round de .NET). */
function centimes(v: Exact): bigint {
  const num = (v.n < ZERO ? -v.n : v.n) * CENT, den = dix(v.e);
  const q = num / den, r2 = (num % den) * DEUX;
  const c = r2 > den || (r2 === den && q % DEUX === UN) ? q + UN : q;
  return v.n < ZERO ? -c : c;
}
const enNombre = (c: bigint) => Number(c) / 100;
const deCentimes = (c: bigint): Exact => ({ n: c, e: 2 });

/** Arrondi à deux décimales, comme sur le serveur. */
export const arrondir = (v: number) => enNombre(centimes(exact(v)));

/** Montant au centime d'un prix par une quantité, comme la ligne du devis et celle de la facture. */
export const montantDe = (prix: number, quantite: number) => enNombre(centimes(fois(exact(prix), exact(quantite))));

/** Part en pourcentage d'un montant, au centime. */
export const partDe = (montant: number, pct: number) => { const p = fois(exact(montant), exact(pct)); return enNombre(centimes({ n: p.n, e: p.e + 2 })); };

export type SystemeCalcul = { torons: number; ancrages: number; gaine: number };

/** Prix au m² = ENT((Σ ancrages × 100 × n + Σ gaines × 3 × n) / surface + ratio actif × 12 × 1,05 + forfait) + 1. */
export function prixAuM2(systemes: SystemeCalcul[], surface: number, ratioActif: number, forfait: number) {
  if (surface <= 0) return 0;
  const somme = systemes.reduce<Exact>((s, x) => plus(s, plus(fois(exact(x.ancrages), exact(100 * x.torons)), fois(exact(x.gaine), exact(3 * x.torons)))), { n: ZERO, e: 0 });
  const s = exact(surface), reste = plus(fois(exact(ratioActif), { n: BigInt(126), e: 1 }), exact(forfait));
  // (somme / surface) + reste, réduit à une seule fraction avant de prendre la partie entière.
  const num = somme.n * dix(s.e) * dix(reste.e) + reste.n * s.n * dix(somme.e), den = s.n * dix(somme.e) * dix(reste.e);
  return Number(num / den) + 1;
}

export type LigneCalcul = { surface: number; ratioActif: number; systemes: SystemeCalcul[]; remise: number };

/** Devis complet : prix, remise et prix net de chaque dalle ; le total hors taxe est la somme des montants nets. */
export function chiffrer(lignes: LigneCalcul[], forfaitPour: (surfaceTotale: number) => number, exonereTva: boolean) {
  const surfaces = lignes.map((l) => centimes(exact(l.surface)));
  const surfaceTotale = enNombre(surfaces.reduce((a, s) => a + s, ZERO));
  const forfait = forfaitPour(surfaceTotale);
  let brutTotal = ZERO, netTotal = ZERO;
  const rows = lignes.map((l, i) => {
    const surface = enNombre(surfaces[i]);
    const prix = prixAuM2(l.systemes, surface, l.ratioActif, forfait);
    const remise = centimes(exact(l.remise)), prixCentimes = BigInt(prix) * CENT;
    const net = prixCentimes > remise ? prixCentimes - remise : ZERO;
    const brut = centimes(fois(exact(prix), deCentimes(surfaces[i]))), montant = centimes(fois(deCentimes(net), deCentimes(surfaces[i])));
    brutTotal += brut; netTotal += montant;
    return {
      surface, prix, remise: enNombre(remise), prixNet: enNombre(net), montantBrut: enNombre(brut), montantNet: enNombre(montant),
      /** Remise au-dessus du prix de la dalle : l'enregistrement est refusé. */
      depasse: prix > 0 && remise > prixCentimes,
    };
  });
  const tva = exonereTva ? ZERO : centimes(fois(deCentimes(netTotal), exact(0.2)));
  return {
    rows, surfaceTotale, forfait, totalHT: enNombre(brutTotal), remiseTotale: enNombre(brutTotal - netTotal), netHT: enNombre(netTotal),
    tva: enNombre(tva), ttc: enNombre(netTotal + tva),
  };
}

/** Tarif de la gaine d'une poutre, en DH/m : 3 × n, sauf 2,80 pour un toron. */
const tarifGainePoutre = (torons: number): Exact => (torons === 1 ? { n: BigInt(280), e: 2 } : exact(3 * torons));

/** Prix d'une poutre = (Σ ancrages × 100 × n + Σ gaine × tarif(n) + 1,05 × 12 × poids) × coefficient, au centime (`Devis/Domain/Poutres.cs`). */
export function prixPoutre(systemes: SystemeCalcul[], poids: number, coefficient: number) {
  const somme = systemes.reduce<Exact>((s, x) => plus(s, plus(fois(exact(x.ancrages), exact(100 * x.torons)), fois(exact(arrondir(x.gaine)), tarifGainePoutre(x.torons)))),
    fois(exact(arrondir(poids)), { n: BigInt(126), e: 1 }));
  return enNombre(centimes(fois(somme, exact(coefficient))));
}

/** Devis de poutres : une dalle vaut la somme de ses poutres, la remise est en DH sur la dalle. Même forme que `chiffrer`. */
export function chiffrerPoutres(lignes: { poutres: { systemes: SystemeCalcul[]; poids: number }[]; remise: number }[], coefficient: number, exonereTva: boolean) {
  let brutTotal = ZERO, netTotal = ZERO;
  const rows = lignes.map((l) => {
    const brut = l.poutres.reduce((a, p) => a + centimes(exact(prixPoutre(p.systemes, p.poids, coefficient))), ZERO);
    const remise = centimes(exact(l.remise));
    const net = brut > remise ? brut - remise : ZERO;
    brutTotal += brut; netTotal += net;
    return {
      surface: 0, prix: enNombre(brut), remise: enNombre(remise), prixNet: enNombre(net), montantBrut: enNombre(brut), montantNet: enNombre(net),
      depasse: brut > ZERO && remise > brut,
    };
  });
  const tva = exonereTva ? ZERO : centimes(fois(deCentimes(netTotal), exact(0.2)));
  return {
    rows, surfaceTotale: 0, forfait: 0, totalHT: enNombre(brutTotal), remiseTotale: enNombre(brutTotal - netTotal), netHT: enNombre(netTotal),
    tva: enNombre(tva), ttc: enNombre(netTotal + tva),
  };
}
