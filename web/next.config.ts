import type { NextConfig } from "next";

// L'API est appelée sous /api/* depuis le navigateur : même origine, donc le cookie de session suit.
const apiUrl = process.env.API_URL ?? "http://localhost:8080";

// Version de la construction : change à chaque build, comparée par les navigateurs pour recharger après un déploiement.
// Calculée une seule fois : les compilations serveur et navigateur relisent ce fichier dans des processus enfants,
// qui héritent de la variable d'environnement et intègrent donc la même valeur.
process.env.PROGIX_VERSION ??= Date.now().toString(36);
const version = process.env.PROGIX_VERSION;

const nextConfig: NextConfig = {
  output: "standalone",
  env: { NEXT_PUBLIC_VERSION: version },
  async rewrites() {
    return [{ source: "/api/:path*", destination: `${apiUrl}/api/:path*` }];
  },
};

export default nextConfig;
