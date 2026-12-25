// Service worker de PROGIX : consultation hors ligne des écrans déjà ouverts.
// Lecture seule : aucune saisie n'est mise en file d'attente, une action sans réseau échoue clairement.
const VERSION = "progix-v2";
const STATIQUE = VERSION + "-statique";
const DONNEES = VERSION + "-donnees";
// Sur un poste de développement, les fichiers JavaScript gardent le même nom d'une version à l'autre : en garder une copie rejouerait d'anciens écrans.
const LOCAL = ["localhost", "127.0.0.1"].includes(self.location.hostname);

self.addEventListener("install", () => self.skipWaiting());

self.addEventListener("activate", (e) => {
  e.waitUntil(
    caches.keys().then((cles) => Promise.all(cles.filter((c) => LOCAL || !c.startsWith(VERSION)).map((c) => caches.delete(c)))).then(() => self.clients.claim())
      // Une page ouverte sur d'anciens écrans se recharge avec les nouveaux, sans attendre : la page attend elle-même la fin de l'activation.
      .then(() => (LOCAL ? self.clients.matchAll({ type: "window" }).then((f) => { f.forEach((x) => x.navigate(x.url).catch(() => undefined)); }) : undefined))
  );
});

// À la déconnexion, les données consultées quittent l'appareil.
self.addEventListener("message", (e) => {
  if (e.data === "vider") e.waitUntil(caches.delete(DONNEES));
});

// Clic sur une notification d'étape : PROGIX revient au premier plan, sur le projet concerné.
self.addEventListener("notificationclick", (e) => {
  e.notification.close();
  const lien = (e.notification.data && e.notification.data.lien) || "/";
  e.waitUntil(self.clients.matchAll({ type: "window", includeUncontrolled: true }).then((fenetres) => {
    const ouverte = fenetres.find((f) => "focus" in f);
    return ouverte ? ouverte.focus().then((f) => ("navigate" in f ? f.navigate(lien) : undefined)) : self.clients.openWindow(lien);
  }));
});

async function reseauPuisCache(requete, nom) {
  const cache = await caches.open(nom);
  try {
    const reponse = await fetch(requete);
    if (reponse.ok) cache.put(requete, reponse.clone());
    return reponse;
  } catch (erreur) {
    const connue = await cache.match(requete);
    if (connue) return connue;
    throw erreur;
  }
}

self.addEventListener("fetch", (e) => {
  const requete = e.request;
  if (LOCAL || requete.method !== "GET") return;
  const url = new URL(requete.url);
  if (url.origin !== self.location.origin) return;

  // Page publique de saisie des informations client et ses appels : jamais interceptés ni gardés.
  if (url.pathname === "/informations" || url.pathname.startsWith("/informations/") || url.pathname.startsWith("/api/public/")) return;

  // Fichiers versionnés de l'application : le cache suffit.
  if (url.pathname.startsWith("/_next/static/") || url.pathname.startsWith("/icone-")) {
    e.respondWith(
      caches.open(STATIQUE).then(async (cache) => (await cache.match(requete)) || fetch(requete).then((r) => { if (r.ok) cache.put(requete, r.clone()); return r; }))
    );
    return;
  }

  // Documents PDF, exports et fichiers : jamais gardés.
  if (/\/(pdf|export|telecharger|contenu|modele|dossier)(\/|\.|$)/.test(url.pathname) || url.pathname.startsWith("/api/fichiers") || url.pathname.startsWith("/api/verification")) return;

  // Les avis de notification ne se gardent pas : hors ligne, il n'y en a simplement pas de nouveaux.
  if (url.pathname.startsWith("/api/notifications")) return;

  // Mes tâches (2026-12-24) : visibles de leurs seules personnes, elles ne restent jamais sur l'appareil, ni l'adresse d'une tâche ouverte.
  if (url.pathname.startsWith("/api/taches") || (url.pathname === "/taches" && url.searchParams.has("tache"))) return;

  // Messagerie (2026-12-24) : lue des seuls participants, rien n'en reste sur l'appareil, ni l'adresse d'une conversation ouverte.
  if (url.pathname.startsWith("/api/conversations") || (url.pathname === "/messagerie" && (url.searchParams.has("c") || url.searchParams.has("avec")))) return;

  // Flux des modifications en direct et version déployée : toujours le réseau, jamais le cache.
  if (url.pathname.startsWith("/api/evenements") || url.pathname === "/version") return;

  if (url.pathname.startsWith("/api/")) { e.respondWith(reseauPuisCache(requete, DONNEES)); return; }

  // Pages : le réseau d'abord, sinon la dernière version vue, sinon l'accueil en cache.
  if (requete.mode === "navigate") {
    e.respondWith(reseauPuisCache(requete, STATIQUE).catch(async () => (await caches.match("/")) || Response.error()));
    return;
  }
  if (requete.headers.get("RSC") || url.searchParams.has("_rsc")) e.respondWith(reseauPuisCache(requete, STATIQUE));
});
