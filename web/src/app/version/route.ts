// Version de l'application en service : comparée par les navigateurs ouverts pour se recharger après un déploiement.
export const dynamic = "force-dynamic";

export function GET() {
  return Response.json({ version: process.env.NEXT_PUBLIC_VERSION ?? "" }, { headers: { "Cache-Control": "no-store" } });
}
