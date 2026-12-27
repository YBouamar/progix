import type { Metadata, Viewport } from "next";
import localFont from "next/font/local";
import "./globals.css";
import { AuthProvider } from "@/lib/auth";
import { ThemesEntiteProvider } from "@/lib/themes-entite";
import { HorsLigne } from "@/components/hors-ligne";

export const metadata: Metadata = {
  title: "PROGIX",
  description: "Du devis à la réception finale, dalle par dalle.",
  manifest: "/manifest.webmanifest",
  appleWebApp: { capable: true, title: "PROGIX", statusBarStyle: "default" },
};

// Polices IBM Plex (licence SIL OFL) gardées dans le dépôt : la construction ne dépend plus de Google Fonts, aucun appel externe à l'usage.
const policeTexte = localFont({
  src: [
    { path: "./polices/ibm-plex-sans-latin-400-normal.woff2", weight: "400", style: "normal" },
    { path: "./polices/ibm-plex-sans-latin-500-normal.woff2", weight: "500", style: "normal" },
    { path: "./polices/ibm-plex-sans-latin-600-normal.woff2", weight: "600", style: "normal" },
    { path: "./polices/ibm-plex-sans-latin-700-normal.woff2", weight: "700", style: "normal" },
  ],
  variable: "--police-texte", display: "swap",
});
const policeTitre = localFont({
  src: [
    { path: "./polices/ibm-plex-sans-condensed-latin-500-normal.woff2", weight: "500", style: "normal" },
    { path: "./polices/ibm-plex-sans-condensed-latin-600-normal.woff2", weight: "600", style: "normal" },
    { path: "./polices/ibm-plex-sans-condensed-latin-700-normal.woff2", weight: "700", style: "normal" },
  ],
  variable: "--police-titre", display: "swap",
});

export const viewport: Viewport = { themeColor: "#1b2a6b" };

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="fr" className={`${policeTexte.variable} ${policeTitre.variable}`}>
      <body className="antialiased">
        <AuthProvider><ThemesEntiteProvider>{children}</ThemesEntiteProvider></AuthProvider>
        <HorsLigne />
      </body>
    </html>
  );
}
