import { NextResponse, type NextRequest } from "next/server";

/**
 * En-têtes de la page publique de saisie des informations client (décidé le 2026-12-23), et d'elle seule. Chaque réponse porte un nonce neuf :
 * seuls les scripts de PROGIX s'exécutent. Le serveur frontal remplace Referrer-Policy et X-Frame-Options pour tout le site : la page les redouble
 * par une balise meta et par « frame-ancestors », que les navigateurs font passer avant.
 */
export function middleware(requete: NextRequest) {
  const nonce = btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(16))));
  const dev = process.env.NODE_ENV === "development";
  const csp = [
    "default-src 'none'",
    `script-src 'self' 'nonce-${nonce}' 'strict-dynamic'${dev ? " 'unsafe-eval'" : ""}`,
    `style-src 'self'${dev ? " 'unsafe-inline'" : ` 'nonce-${nonce}'`}`,
    "img-src 'self'", "font-src 'self'", "connect-src 'self'", "manifest-src 'self'",
    "worker-src 'none'", "object-src 'none'", "base-uri 'none'", "form-action 'none'", "frame-ancestors 'none'",
  ].join("; ");
  const entetes = new Headers(requete.headers);
  entetes.set("Content-Security-Policy", csp); // Next.js y lit le nonce à poser sur ses scripts.
  const reponse = NextResponse.next({ request: { headers: entetes } });
  reponse.headers.set("Content-Security-Policy", csp);
  reponse.headers.set("Referrer-Policy", "no-referrer");
  reponse.headers.set("X-Content-Type-Options", "nosniff");
  reponse.headers.set("X-Frame-Options", "DENY");
  reponse.headers.set("X-Robots-Tag", "noindex, nofollow");
  reponse.headers.set("Cache-Control", "no-store");
  reponse.headers.set("Cross-Origin-Opener-Policy", "same-origin");
  return reponse;
}

export const config = { matcher: "/informations" };
