#!/usr/bin/env python3
"""Remplit PROGIX de données fictives en passant par l'API, pour que toutes les règles métier s'appliquent.

Usage : docker compose --profile demo run --rm demo
   ou : python3 scripts/donnees-demo.py [http://localhost:8080]
Variables d'environnement : API_URL (adresse de l'API), DEMO_PASSWORD (mot de passe des comptes de démonstration),
DEMO_PSQL (facultatif, connexion psql à la base : sert à antidater l'échéance d'une réclamation pour montrer un cas hors délai,
aucune route de l'API ne permet de fixer une échéance passée).
Toutes les sociétés, personnes et montants sont inventés.

Le script se relance sans risque : chaque partie vérifie d'abord si ses données sont déjà là (projets, articles,
lignes de production...) et ne les recrée pas. Parties, dans l'ordre :
comptes et fonctions, partenaires, régions, stock de post-tension, projets de post-tension et leurs pièces,
négoce par entité, ventes entre sociétés, production de l'usine, projets des autres activités (lot 4),
projets de service (lot 5), pré-exécution, compte limité à BECOMAR, activité commerciale (équipe, prospects, crédit, affaires,
réclamations, impayés, objectifs et CA), puis un récapitulatif par module.
"""
import json, os, struct, sys, zlib, urllib.request, urllib.error, http.cookiejar
from datetime import date, timedelta

API = (sys.argv[1] if len(sys.argv) > 1 else os.environ.get("API_URL", "http://localhost:8080")).rstrip("/")
MDP = os.environ.get("DEMO_PASSWORD", "Progix#2026")
AUJ = date.today()
def jour(n): return (AUJ - timedelta(days=n)).isoformat()


class Erreur(Exception):
    pass


class Session:
    """Une session par compte : le cookie de connexion est gardé."""
    def __init__(self, login):
        self.login = login
        self.o = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        self.id = (self.post("/auth/login", {"login": login, "password": MDP}) or {}).get("id")

    def appel(self, methode, chemin, corps=None, brut=None, type_contenu="application/json"):
        data = brut if brut is not None else (json.dumps(corps).encode() if corps is not None else None)
        r = urllib.request.Request(API + "/api" + chemin, data=data, method=methode)
        if data is not None: r.add_header("Content-Type", type_contenu)
        try:
            with self.o.open(r, timeout=120) as rep:
                t = rep.read()
                return json.loads(t) if t and "json" in (rep.headers.get("Content-Type") or "") else None
        except urllib.error.HTTPError as e:
            t = e.read().decode("utf-8", "replace")
            try:
                j = json.loads(t); t = j.get("message") or json.dumps(j.get("errors") or j, ensure_ascii=False)
            except Exception: pass
            raise Erreur(f"{self.login} {methode} {chemin} -> {e.code} {t[:400]}") from None

    def get(self, c): return self.appel("GET", c)
    def post(self, c, corps=None): return self.appel("POST", c, corps if corps is not None else {})
    def put(self, c, corps): return self.appel("PUT", c, corps)

    def fichier(self, contexte, cible, nom, contenu, type_contenu, categorie=None):
        f = self.post("/fichiers/envois", {"contexte": contexte, "cibleId": cible, "nom": nom, "taille": len(contenu), "contentType": type_contenu, "categorie": categorie})
        m = self.appel("PUT", f"/fichiers/envois/{f['id']}/morceaux/1", brut=contenu, type_contenu="application/octet-stream")
        self.post(f"/fichiers/envois/{f['id']}/terminer", {"morceaux": [{"numero": 1, "eTag": m["eTag"]}]})


def png(r, v, b, cote=240):
    """Petite image unie, tenant lieu de photo de chantier."""
    def bloc(t, d): return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    ligne = b"\x00" + bytes([r, v, b]) * cote
    return b"\x89PNG\r\n\x1a\n" + bloc(b"IHDR", struct.pack(">IIBBBBB", cote, cote, 8, 2, 0, 0, 0)) + bloc(b"IDAT", zlib.compress(ligne * cote)) + bloc(b"IEND", b"")


def pdf(titre):
    """PDF d'une page portant un titre, tenant lieu de plan ou de rapport."""
    flux = f"BT /F1 16 Tf 60 780 Td ({titre}) Tj 0 -24 Td /F1 10 Tf (Document fictif de demonstration PROGIX) Tj ET".encode("latin-1", "replace")
    objets = [b"<< /Type /Catalog /Pages 2 0 R >>", b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
              b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
              b"<< /Length %d >>\nstream\n" % len(flux) + flux + b"\nendstream", b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"]
    s, pos = b"%PDF-1.4\n", []
    for i, o in enumerate(objets):
        pos.append(len(s)); s += b"%d 0 obj\n" % (i + 1) + o + b"\nendobj\n"
    x = len(s)
    s += b"xref\n0 %d\n0000000000 65535 f \n" % (len(objets) + 1) + b"".join(b"%010d 00000 n \n" % p for p in pos)
    return s + b"trailer\n<< /Size %d /Root 1 0 R >>\nstartxref\n%d\n%%%%EOF\n" % (len(objets) + 1, x)


def dire(*a): print(*a, flush=True)
def dh(v): return f"{v:,.0f}".replace(",", " ") + " DH"


# --------------------------------------------------------------------------- données

CLIENTS = [
    dict(nature="morale", raisonSociale="Atlas Promotion Immobilière SARL", ice="002145698000047", rc="412587", identifiantFiscal="40125874", patente="35214789",
         adresse="27, boulevard Zerktouni, 3e étage", ville="Casablanca", telephone="0522 48 15 60", email="contact@atlas-promotion.example",
         contacts=[dict(nom="Karim Bennani", fonction="Gérant", telephone="0661 20 45 78", email="k.bennani@atlas-promotion.example")]),
    dict(nature="morale", raisonSociale="Marina Développement SA", ice="001874523000061", rc="98452", identifiantFiscal="20547812", patente="50214536",
         adresse="Avenue Mohammed VI, immeuble Détroit", ville="Tanger", telephone="0539 32 10 44", email="projets@marina-dev.example",
         contacts=[dict(nom="Salma El Fassi", fonction="Directrice de projets", telephone="0662 71 03 19", email="s.elfassi@marina-dev.example"),
                   dict(nom="Hicham Tazi", fonction="Responsable achats", telephone="0663 55 80 12", email="h.tazi@marina-dev.example")]),
    dict(nature="morale", raisonSociale="Fondation Atlas Santé", ice="003025417000015", rc="74125", identifiantFiscal="60214785", patente="36152347",
         adresse="Route de l'Ourika, km 4", ville="Marrakech", telephone="0524 30 77 20", email="direction@atlas-sante.example", exonereTva=True,
         attestationNumero="EXO-2026-01847", attestationExpiration=(AUJ + timedelta(days=200)).isoformat(),
         contacts=[dict(nom="Dr Nadia Chraibi", fonction="Directrice générale", telephone="0661 90 14 36", email="n.chraibi@atlas-sante.example")]),
    dict(nature="morale", raisonSociale="Logis Trans Maroc SARL", ice="002698741000083", rc="365214", identifiantFiscal="45871236", patente="36304694",
         adresse="Zone industrielle, lot 114", ville="Tit Mellil", telephone="0522 33 62 90", email="travaux@logistrans.example",
         contacts=[dict(nom="Omar Lahlou", fonction="Directeur technique", telephone="0664 12 78 40", email="o.lahlou@logistrans.example")]),
    dict(nature="morale", raisonSociale="Agdal Hôtellerie SA", ice="001532648000029", rc="125478", identifiantFiscal="33012547", patente="36457041",
         adresse="12, avenue de France, Agdal", ville="Rabat", telephone="0537 68 20 15", email="siege@agdal-hotellerie.example",
         contacts=[dict(nom="Leila Amrani", fonction="Maître d'ouvrage délégué", telephone="0661 47 22 05", email="l.amrani@agdal-hotellerie.example")]),
    dict(nature="morale", raisonSociale="Souss Habitat SARL", ice="002987456000052", rc="45217", identifiantFiscal="70125489", patente="36609388",
         adresse="Boulevard Hassan II, résidence Tifaouine", ville="Agadir", telephone="0528 84 03 31", email="contact@souss-habitat.example",
         contacts=[dict(nom="Brahim Aït Lahcen", fonction="Gérant", telephone="0662 30 91 57", email="b.aitlahcen@souss-habitat.example")]),
    dict(nature="morale", raisonSociale="Riad Salam Immobilier SARL", ice="003154782000038", rc="62014", identifiantFiscal="15478963", patente="36761735",
         adresse="45, avenue Hassan II", ville="Fès", telephone="0535 62 41 08", email="contact@riadsalam-immo.example",
         contacts=[dict(nom="Youssef Kettani", fonction="Gérant", telephone="0663 08 64 21", email="y.kettani@riadsalam-immo.example")]),
    dict(nature="physique", civilite="M.", nomFamille="Berrada", prenom="Mehdi", cin="BK514782", nationalite="Marocaine",
         adresse="Lot 38, Golf City", ville="Bouskoura", telephone="0661 55 02 73", email="mehdi.berrada@courriel.example", contacts=[]),
    dict(nature="physique", civilite="Mme", nomFamille="Idrissi", prenom="Ghita", nationalite="Marocaine",
         adresse="Lotissement Les Dunes, villa 12", ville="Dar Bouazza", telephone="0662 14 88 30", email="ghita.idrissi@courriel.example", contacts=[]),
    dict(nature="morale", raisonSociale="Oasis Retail Invest SA", ice="001245789000074", rc="287451", identifiantFiscal="25634178", patente="36914082",
         adresse="Route d'El Jadida, km 7", ville="Casablanca", telephone="0522 90 17 42", email="developpement@oasis-retail.example",
         contacts=[dict(nom="Rachid Mansouri", fonction="Directeur du développement", telephone="0661 73 40 96", email="r.mansouri@oasis-retail.example")]),
    # Clients des activités de BECOMAR (lots 4 et 5) : indices 10 à 15.
    dict(nature="morale", raisonSociale="Berrechid Logistique SARL", ice="002741852000019", rc="18452", identifiantFiscal="51478523", patente="37012584",
         adresse="Zone industrielle Sahel, lot 52", ville="Berrechid", telephone="0522 53 41 20", email="contact@berrechid-logistique.example",
         contacts=[dict(nom="Hassan Ziani", fonction="Gérant", telephone="0661 84 52 17", email="h.ziani@berrechid-logistique.example")]),
    dict(nature="morale", raisonSociale="Orangers Bureaux SA", ice="001963258000046", rc="140258", identifiantFiscal="32014785", patente="37124796",
         adresse="Avenue Annakhil, Hay Riad", ville="Rabat", telephone="0537 71 26 40", email="projets@orangers-bureaux.example",
         contacts=[dict(nom="Nawal Bensouda", fonction="Directrice technique", telephone="0662 45 18 73", email="n.bensouda@orangers-bureaux.example")]),
    dict(nature="morale", raisonSociale="Coopérative Agricole Al Baraka", ice="003214587000027", rc="4521", identifiantFiscal="65478932", patente="37236908",
         adresse="Douar Ouled Ali, route de Had Soualem", ville="Had Soualem", telephone="0522 96 03 18", email="cooperative@albaraka.example",
         contacts=[dict(nom="Abdellah Rami", fonction="Président", telephone="0663 21 47 85", email=None)]),
    dict(nature="morale", raisonSociale="Syndic Résidence Al Andalous", ice="002589631000058", rc="87412", identifiantFiscal="14785236", patente="37349120",
         adresse="Boulevard Ghandi, résidence Al Andalous", ville="Casablanca", telephone="0522 39 84 06", email="syndic@al-andalous.example",
         contacts=[dict(nom="Jamal Eddine Fikri", fonction="Président du syndic", telephone="0661 39 27 64", email="j.fikri@al-andalous.example")]),
    dict(nature="morale", raisonSociale="Chaouia Eaux et Services SA", ice="001478529000063", rc="25874", identifiantFiscal="74125896", patente="37451332",
         adresse="Route de Casablanca, km 3", ville="Settat", telephone="0523 40 12 57", email="travaux@chaouia-eaux.example",
         contacts=[dict(nom="Latifa Moussaoui", fonction="Ingénieure patrimoine", telephone="0662 58 03 91", email="l.moussaoui@chaouia-eaux.example")]),
    dict(nature="morale", raisonSociale="Hôtel Palmeraie Ouarzazate SA", ice="002365478000031", rc="9632", identifiantFiscal="85214796", patente="37563544",
         adresse="Avenue Mohammed V, quartier Tabounte", ville="Ouarzazate", telephone="0524 88 51 30", email="direction@palmeraie-ouarzazate.example",
         contacts=[dict(nom="Ahmed Ouchen", fonction="Directeur d'exploitation", telephone="0661 72 64 08", email="a.ouchen@palmeraie-ouarzazate.example")]),
]

PARTENAIRES = [
    ("bet", "BET Structures Maghreb", "Casablanca", "Amine Ouazzani", "Ingénieur structure"),
    ("bet", "Ingénierie Rif Études", "Tanger", "Fatima Zahra Rahmouni", "Chef de projet"),
    ("bct", "Contrôle Technique Atlas", "Casablanca", "Mustapha Sebti", "Contrôleur technique"),
    ("bct", "Véritech Contrôle", "Rabat", "Imane Belkadi", "Ingénieure contrôle"),
    ("architecte", "Cabinet Alami Architectes", "Casablanca", "Driss Alami", "Architecte"),
    ("architecte", "Atelier Médina Architecture", "Marrakech", "Sofia Bennis", "Architecte"),
    ("laboratoire", "Laboratoire Essais et Matériaux du Centre", "Casablanca", "Khalid Zniber", "Responsable essais béton"),
    ("laboratoire", "Labo Nord Géotechnique", "Tanger", "Samira Haddou", "Responsable laboratoire"),
    ("entreprise_construction", "Grands Travaux du Sahel", "Casablanca", "Abdelilah Mouline", "Conducteur de travaux"),
    ("entreprise_construction", "Bâtisseurs de l'Atlas", "Marrakech", "Said Ouhmani", "Chef de chantier gros œuvre"),
    # Sous-traitants des projets de service (lot 5) : renforcement, puis inspection.
    ("sous_traitant", "Renfort Structures Maroc", "Casablanca", "Mehdi Lazrak", "Chef d'équipe renforcement"),
    ("sous_traitant", "Inspecta Ouvrages", "Rabat", "Siham Tahiri", "Ingénieure inspection"),
]

# Fonctions d'origine (Roles.All, hors directeur) : chacune doit avoir au moins un compte de démonstration.
# Le serveur les crée avec Seed__DemoUsers=true (identifiant chef.projet, technicien...) ; sinon le script crée un compte nommé.
FONCTIONS_ORIGINE = {
    "chef_projet": ("Nadia", "Kabbaj"), "responsable_administratif": ("Samira", "Tazi"), "administrateur": ("Tarik", "Lamrani"),
    "technico_commercial": ("Rim", "Sqalli"), "ingenieur_chef": ("Omar", "Chraibi"), "ingenieur": ("Yasmine", "Cherkaoui"),
    "dessinateur_chef": ("Karim", "Idrissi"), "dessinateur": ("Anas", "Filali"), "responsable_logistique": ("Fouad", "Sbai"),
    "responsable_chantier": ("Driss", "Naciri"), "chef_chantier": ("Hamza", "Boukhari"), "chef_region": ("Adil", "Benjelloun"),
    "gestionnaire_stock": ("Laila", "Amrani"), "responsable_achats": ("Youssef", "Berrada"), "responsable_ventes_directes": ("Imane", "Ghazali"),
    "responsable_production": ("Rachid", "Ouazzani"), "responsable_qualite": ("Sanae", "Belhaj"), "magasinier": ("Brahim", "Ait Ali"),
    "technicien": ("Ayoub", "Mrani"),
}

# Comptes nommés en plus des comptes par fonction : (prénom, nom, fonction, société ou None).
COMPTES = [("Yasmine", "Cherkaoui", "ingenieur", None), ("Anas", "Filali", "dessinateur", None), ("Hamza", "Boukhari", "chef_chantier", None),
           ("Rim", "Sqalli", "technico_commercial", None), ("Tarik", "Lamrani", "administrateur", None),
           ("Ayoub", "Mrani", "technicien", None), ("Soufiane", "Kabbaj", "technicien", None), ("Adil", "Benjelloun", "chef_region", None),
           ("Mounir", "Alaoui", "chef_chantier", None),
           # Compte limité à BECOMAR : il ne voit ni ne crée rien d'Africa PT.
           ("Admin", "Becomar", "administrateur", "BBR")]

# cibles : nombre d'étapes faites par dalle ; "4v" = commande usine saisie, en attente de ses validations.
PROJETS = [
    dict(cle="anfa", libelle="Résidence Les Jardins d'Anfa", entite="BBR", client=0, type="immeuble", ville="Casablanca", adresse="Angle boulevard d'Anfa et rue Ibn Sina", age=150,
         bet=0, bct=0, archi=0, labo=0, description="Immeuble R+5 sur deux sous-sols, planchers en post-tension.",
         dalles=[("A", "1", 0, 1240.0), ("A", "1", 1, 1180.5), ("A", "1", 2, 1180.5), ("A", "1", 3, 1180.5), ("A", "1", 4, 1096.0)], cibles=[11, 11, 11, 11, 11]),
    dict(cle="golf", libelle="Villa Bouskoura Golf", entite="APT", client=7, type="villa", ville="Bouskoura", adresse="Lot 38, Golf City", age=120,
         bet=0, bct=0, archi=0, labo=0, description="Villa R+1 avec porte-à-faux sur la terrasse.",
         dalles=[(None, None, 0, 412.0), (None, None, 1, 356.5)], cibles=[11, 11]),
    dict(cle="marina", libelle="Tour Marina Business Center", entite="APT", client=1, type="immeuble", ville="Tanger", adresse="Marina Bay, lot T4", age=100,
         bet=1, bct=1, archi=0, labo=1, description="Tour de bureaux R+12, plateaux libres de 16 m de portée.",
         dalles=[("T", "1", 0, 1560.0), ("T", "1", 1, 1420.0), ("T", "1", 2, 1420.0), ("T", "1", 3, 1420.0), ("T", "1", 4, 1420.0), ("T", "1", 5, 1420.0)], cibles=[11, 11, 9, 7, 4, 2]),
    dict(cle="clinique", libelle="Clinique Atlas Santé", entite="BBR", client=2, type="immeuble", ville="Marrakech", adresse="Route de l'Ourika, km 4", age=80,
         bet=0, bct=1, archi=1, labo=0, description="Clinique R+3, blocs opératoires au 1er étage.",
         dalles=[("B", "1", 0, 980.0), ("B", "1", 1, 940.0), ("B", "1", 2, 940.0), ("B", "1", 3, 880.0)], cibles=[10, 8, 5, 3]),
    dict(cle="logis", libelle="Plateforme logistique Tit Mellil", entite="APT", client=3, type="dallage", ville="Tit Mellil", adresse="Zone industrielle, lot 114", age=60,
         bet=0, bct=0, archi=None, labo=0, description="Dallage industriel sans joints, trois zones de stockage.",
         dalles=[("Z1", None, 0, 4200.0), ("Z2", None, 0, 3850.0), ("Z3", None, 0, 3600.0)], cibles=[6, "4v", 1]),
    dict(cle="agdal", libelle="Radier Hôtel Agdal", entite="BBR", client=4, type="radier", ville="Rabat", adresse="12, avenue de France, Agdal", age=40,
         bet=0, bct=1, archi=0, labo=0, description="Radier général précontraint sous hôtel R+7.",
         dalles=[("R", None, -2, 2150.0), ("R", None, -1, 1980.0)], cibles=[3, 0]),
    dict(cle="massira", libelle="Résidence Al Massira", entite="APT", client=5, type="immeuble", ville="Agadir", adresse="Boulevard Hassan II, lot 22", age=25,
         bet=0, bct=0, archi=1, labo=None, description="Résidence R+4, 32 logements.",
         dalles=[("A", "1", 0, 760.0), ("A", "1", 1, 720.0), ("A", "1", 2, 720.0), ("A", "1", 3, 720.0)], cibles=[1, 0, 0, 0]),
    dict(cle="riad", libelle="Immeuble Riad Salam", entite="BBR", client=6, type="immeuble", ville="Fès", adresse="45, avenue Hassan II", age=12, devis="envoye",
         bet=1, bct=None, archi=None, labo=None, description="Immeuble R+4 avec commerces au rez-de-chaussée.",
         dalles=[("A", "1", 0, 640.0), ("A", "1", 1, 610.0), ("A", "1", 2, 610.0)], cibles=[0, 0, 0]),
    dict(cle="oasis", libelle="Centre commercial Oasis", entite="APT", client=9, type="immeuble", ville="Casablanca", adresse="Route d'El Jadida, km 7", age=45, devis="version2",
         bet=0, bct=None, archi=0, labo=None, description="Galerie commerciale sur parking, trame de 12 m.",
         dalles=[("P", None, -1, 5200.0), ("G", None, 0, 4800.0)], cibles=[0, 0]),
    dict(cle="bouazza", libelle="Villa Dar Bouazza", entite="APT", client=8, type="villa", ville="Dar Bouazza", adresse="Lotissement Les Dunes, villa 12", age=5, devis="brouillon",
         bet=None, bct=None, archi=None, labo=None, description="Villa de plain-pied avec toiture-terrasse.",
         dalles=[(None, None, 0, 295.0)], cibles=[0]),
]


class Demo:
    def __init__(self):
        self.s = {}
        self.dir = self.de("directeur")
        self.charger_utilisateurs()
        self.part = {}
        self.categories = [c["libelle"] for c in self.dir.get("/parametres/categories-depense")["categories"] if c["actif"]]

    def de(self, login):
        if login not in self.s: self.s[login] = Session(login)
        return self.s[login]

    def charger_utilisateurs(self):
        liste = self.dir.get("/users")
        self.users = {u["login"]: u["id"] for u in liste}
        self.fonction_de = {u["login"]: u.get("fonction") or u.get("role") for u in liste if u.get("isActive", True)}

    def qui(self, fonction):
        """Identifiant d'un compte de la fonction : le compte de démonstration (chef.projet...) s'il existe, sinon le premier compte de la fonction."""
        defaut = fonction.replace("_", ".")
        if self.fonction_de.get(defaut) == fonction: return defaut
        return next((l for l, f in sorted(self.fonction_de.items()) if f == fonction), "directeur")

    def client(self, i):
        return self.clients[i]

    # ----- référentiels
    def creer_compte(self, prenom, nom, role, entite=None):
        login = (prenom + "." + nom).lower().replace(" ", "").replace("é", "e")
        if login in self.users: return login
        u = self.dir.post("/users", {"prenom": prenom, "nom": nom, "email": f"{login}@progix.example", "role": role, "password": MDP, "entite": entite})
        self.users[u["login"]] = u["id"]; self.fonction_de[u["login"]] = role
        return u["login"]

    def utilisateurs(self):
        avant = len(self.users)
        for prenom, nom, role, entite in COMPTES: self.creer_compte(prenom, nom, role, entite)
        # Toute fonction d'origine sans compte (serveur lancé sans Seed__DemoUsers) en reçoit un.
        for code, (prenom, nom) in FONCTIONS_ORIGINE.items():
            if code not in self.fonction_de.values(): self.creer_compte(prenom, nom, code)
        manquantes = [c for c in FONCTIONS_ORIGINE if c not in self.fonction_de.values()]
        dire(f"  {len(self.users)} comptes ({len(self.users) - avant} ajoutés), {len(FONCTIONS_ORIGINE) - len(manquantes) + 1} fonctions d'origine couvertes sur {len(FONCTIONS_ORIGINE) + 1}"
             + (f", manquent : {', '.join(manquantes)}" if manquantes else ""))

    def trouver_partenaire(self, nom):
        r = self.dir.get("/partenaires?pageSize=20&q=" + urllib.request.quote(nom))
        return next((p["id"] for p in r["items"] if nom.lower() in (p.get("nom") or "").lower()), None)

    def partenaires(self):
        nouveaux = 0
        self.clients = []
        for c in CLIENTS:
            pid = self.trouver_partenaire(c.get("raisonSociale") or c["nomFamille"])
            if pid is None:
                pid = self.dir.post("/partenaires", {"type": "client_final", "exonereTva": False, **c})["id"]; nouveaux += 1
            self.clients.append(pid)
        for i, (type_, nom, ville, contact, fonction) in enumerate(PARTENAIRES):
            pid = self.trouver_partenaire(nom)
            if pid is None:
                pid = self.dir.post("/partenaires", {"type": type_, "nature": "morale", "raisonSociale": nom, "ville": ville, "adresse": f"{10 + i * 7}, rue des Entrepreneurs",
                                                     "telephone": f"05{22 + i} 40 {10 + i} {20 + i}", "email": f"contact@partenaire{i + 1}.example", "exonereTva": False,
                                                     "contacts": [{"nom": contact, "fonction": fonction, "telephone": f"0661 {10 + i} {30 + i} {50 + i}", "email": None}]})["id"]
                nouveaux += 1
            self.part.setdefault(type_, []).append(pid)
        dire(f"  partenaires : {len(CLIENTS)} clients, {len(PARTENAIRES)} bureaux, laboratoires, entreprises et sous-traitants ({nouveaux} créés)")

    def regions(self):
        """Régions de chantier, leur chef de région et leurs chefs de chantier : le chef de région est proposé comme CR sur la fiche de tension."""
        cp = self.de(self.qui("chef_projet"))
        vue = cp.get("/chantier/regions")
        voulues = [("Grand Casablanca", self.qui("chef_region"), ["chef.chantier", "hamza.boukhari"]),
                   ("Nord et Oriental", "adil.benjelloun", ["mounir.alaoui"])]
        for nom, chef, membres in voulues:
            r = next((x for x in vue["regions"] if x["nom"] == nom), None)
            if r is None:
                vue = cp.post("/chantier/regions", {"nom": nom})
                r = next(x for x in vue["regions"] if x["nom"] == nom)
            if r.get("chefRegionId") is None and chef in self.users:
                vue = cp.put(f"/chantier/regions/{r['id']}", {"nom": nom, "actif": True, "chefRegionId": self.users[chef]})
            if not r.get("membres"):
                vue = cp.put(f"/chantier/regions/{r['id']}/membres", {"userIds": [self.users[m] for m in membres if m in self.users]})
        dire(f"  régions : {', '.join(x['nom'] + ' (' + (x.get('chefRegionNom') or 'sans chef') + ')' for x in vue['regions'])}")

    # Stock de post-tension de départ par article (quantité, coût unitaire en DH) : le toron entre par une commande d'achat.
    STOCK_PT = {"ANC-S4": (3000, 95), "ANC-S7": (600, 160), "ANC-": (300, 120), "GAI-S4": (40000, 6.5), "GAI-S7": (4000, 9), "GAI-": (1500, 7), "ACC-": (400, 25)}

    def stock_post_tension(self):
        """Stock unique tenu par le négoce : les commandes usine ne partent au chantier que si le stock de l'entité du projet les couvre.
        Base neuve : pas d'ancien stock de la logistique à reprendre, on saisit un inventaire de départ et une réception de toron par entité."""
        d = self.dir
        arts = [a for a in d.get("/negoce/articles") if a.get("categorie") == "Post-tension"]
        if not arts: dire("  aucun article de post-tension au catalogue"); return
        st = {e: {a["id"]: a["stock"] for a in d.get(f"/negoce/stock?entite={e}")["articles"]} for e in ("APT", "BBR")}
        fournisseurs = d.get("/negoce/fournisseurs")
        f = next((x["id"] for x in fournisseurs if x["nom"] == "Tréfileries de l'Atlas (démo)"), None) \
            or d.post("/negoce/fournisseurs", {"nom": "Tréfileries de l'Atlas (démo)", "contact": "Service commercial", "telephone": "0522 67 45 10", "ville": "Mohammedia"})["id"]
        toron = next(a for a in arts if a["code"] == "TOR-T15.7")
        faits = 0
        for entite, metres in (("APT", 200000), ("BBR", 160000)):
            for a in arts:
                if a["id"] == toron["id"] or st[entite].get(a["id"], 0) > 0: continue
                cle = next((k for k in self.STOCK_PT if a["code"].startswith(k)), None)
                if cle is None: continue
                q, cout = self.STOCK_PT[cle]
                d.post("/negoce/mouvements", {"articleId": a["id"], "entite": entite, "type": "entree", "quantite": q, "coutUnitaire": cout,
                                              "date": jour(160), "motif": "Inventaire de départ de la post-tension (démo)"})
                faits += 1
            if st[entite].get(toron["id"], 0) <= 0:
                # Toron : commande d'achat reçue en totalité, facturée et payée (le coût moyen se forme à la réception).
                tonnes = round(metres * (toron.get("kgParMetre") or 1.18) / 1000, 3)
                achat = d.post("/negoce/achats", {"entite": entite, "fournisseurId": f, "dateCommande": jour(162), "notes": "Bobines de toron T15,7 (démo)",
                                                   "lignes": [{"articleId": toron["id"], "quantite": tonnes, "prixUnitaire": 14500}]})
                a = d.get("/negoce/achats/" + achat["id"])
                d.post(f"/negoce/achats/{achat['id']}/receptions", {"date": jour(158), "lignes": [{"ligneId": a["lignes"][0]["id"], "quantite": tonnes}]})
                ttc = round(tonnes * 14500 * 1.2, 2)
                d.post(f"/negoce/achats/{achat['id']}/factures", {"numero": f"TA-2026-{len(entite) * 100 + int(tonnes)}", "date": jour(158), "montantTtc": ttc})
                d.post(f"/negoce/achats/{achat['id']}/paiements", {"date": jour(130), "montant": ttc, "mode": "virement", "reference": f"VIR-TOR-{entite}"})
                faits += 1
        # Seuils d'alerte par entité sur les articles les plus consommés.
        for code, seuils in (("TOR-T15.7", {"APT": 40, "BBR": 30}), ("GAI-S4", {"APT": 3000, "BBR": 2000}), ("ANC-S4", {"APT": 300, "BBR": 200})):
            a = next((x for x in arts if x["code"] == code), None)
            if a: self.regler_article(a["id"], [{"entite": e, "seuilAlerte": s} for e, s in seuils.items()])
        dire(f"  {len(arts)} articles de post-tension, {faits} entrées de stock (inventaire de départ et réception de toron par entité)")

    def regler_article(self, aid, entites):
        """Réglages par entité (prix de vente, seuil, coût moyen) d'un article existant : la fiche est renvoyée telle quelle."""
        a = self.dir.get(f"/negoce/articles/{aid}")["article"]
        return self.dir.put(f"/negoce/articles/{aid}", {"code": a["code"], "designation": a["designation"], "categorieId": a["categorieId"], "uniteId": a["uniteId"],
                                                        "origine": a["origine"], "kgParMetre": a.get("kgParMetre"), "entites": entites})

    def completer_stock(self, entite, message):
        """Filet de sécurité : si un envoi est refusé faute de stock, on réceptionne ce qui manque, puis on renvoie."""
        import re
        d = self.dir
        for a in [x for x in d.get("/negoce/articles") if x.get("categorie") == "Post-tension"]:
            m = re.search(re.escape(a["designation"]) + r" : il manque ([0-9  ,.]+)", message)
            if m:
                q = float(m.group(1).replace(" ", "").replace(" ", "").replace(",", ".")) * 1.5 + 1
                d.post("/negoce/mouvements", {"articleId": a["id"], "entite": entite, "type": "entree", "quantite": round(q, 3), "motif": "Réception complémentaire (démo)"})

    # ----- projets
    def projet(self, d):
        cp = self.de("chef.projet")
        # Le commercial se choisit sur le projet ; ses devis le reprennent.
        commercial = self.users[["technico.commercial", "rim.sqalli"][PROJETS.index(d) % 2]]
        p = cp.post("/projets", {"libelle": d["libelle"], "clientId": self.clients[d["client"]], "entite": d["entite"], "typeConstruction": d["type"],
                                 "description": d["description"], "adresse": d["adresse"], "ville": d["ville"], "dateCreation": jour(d["age"]), "commercialId": commercial})
        d["id"] = p["id"]; d["code"] = p["code"]
        d["dalleIds"] = [cp.post(f"/projets/{p['id']}/dalles", {"bloc": b, "immeuble": im, "niveau": n, "detail": None, "surface": s})["id"] for b, im, n, s in d["dalles"]]
        for role, cle in (("bet", "bet"), ("bct", "bct"), ("architecte", "archi"), ("laboratoire", "labo")):
            if d.get(cle) is not None: cp.put(f"/projets/{p['id']}/partenaires/{role}", {"partenaireId": self.part[role][d[cle]]})
        return p

    def equipe(self, d, i):
        cp = self.de("chef.projet")
        ing = ["ingenieur", "yasmine.cherkaoui", "ingenieur.chef"][i % 3]
        chef = ["chef.chantier", "hamza.boukhari"][i % 2]
        cp.post(f"/projets/{d['id']}/equipe", {"fonction": "ingenieur", "userId": self.users[ing]})
        cp.post(f"/projets/{d['id']}/equipe", {"fonction": "chef_chantier", "userId": self.users[chef]})
        d["chef"] = chef
        for j, did in enumerate(d["dalleIds"]):
            self.de("dessinateur.chef").put(f"/projets/{d['id']}/dalles/{did}/dessinateur", {"userId": self.users[["dessinateur", "anas.filali"][(i + j) % 2]]})
            if d["cibles"][j] == 0:
                self.de("dessinateur.chef").put(f"/execution/{did}/prevue", {"date": (AUJ + timedelta(days=4 * j - 3)).isoformat()})

    # ----- devis
    def devis(self, d, i):
        # L'administrateur consulte les devis sans les établir ; la signature revient au responsable administratif.
        adm = self.de(["responsable.administratif", "ingenieur.chef", "chef.projet"][i % 3])
        sig = self.de("responsable.administratif")
        dv = adm.post("/devis", {"projetId": d["id"]})
        age = max(d["age"] - 3, 0)
        corps = {"dateDevis": jour(age), "dureeValidite": age + 30, "ingenieurId": self.users[["ingenieur", "yasmine.cherkaoui", "ingenieur.chef"][i % 3]],
                 "remiseM2": [0, 3, 5, 0][i % 4], "remiseMotif": [None, "Volume du projet", "Client fidèle", None][i % 4],
                 "echeances": dv["echeances"], "modalitesContrat": dv["modalitesContrat"],
                 "lignes": [{"id": l["id"], "surface": l["surface"], "ratioActif": round(3.6 + 0.2 * (k % 4), 2), "ratioPassif": round(7.5 + 0.5 * (k % 3), 2),
                             "systemes": [{"torons": 4, "ancrages": 2 * (20 + 3 * k), "gaine": round(l["surface"] * 0.9, 1)},
                                          {"torons": 7, "ancrages": 2 * (8 + k), "gaine": round(l["surface"] * 0.35, 1)}]} for k, l in enumerate(dv["lignes"])]}
        etat = d.get("devis", "valide")
        dv = adm.put(f"/devis/{dv['id']}", corps)
        if etat == "brouillon": return dv
        # Un brouillon est relu par le chef de projet avant d'être marqué envoyé.
        self.de("chef.projet").post(f"/devis/{dv['id']}/relecture", {"valide": True})
        adm.post(f"/devis/{dv['id']}/envoyer")
        sig.post(f"/devis/{dv['id']}/signer", {"motDePasse": MDP})
        if etat == "version2":
            v2 = adm.post(f"/devis/{dv['id']}/nouvelle-version")
            corps["remiseM2"], corps["remiseMotif"], corps["dateDevis"], corps["lignes"] = 6, "Négociation après la première offre", jour(20), [
                {**l, "id": n["id"]} for l, n in zip(corps["lignes"], v2["lignes"])]
            adm.put(f"/devis/{v2['id']}", corps)
            self.de("chef.projet").post(f"/devis/{v2['id']}/relecture", {"valide": True})
            adm.post(f"/devis/{v2['id']}/envoyer"); sig.post(f"/devis/{v2['id']}/signer", {"motDePasse": MDP})
            return v2
        if etat == "valide":
            dv = self.de("chef.projet").post(f"/devis/{dv['id']}/valider")
            d["devisId"] = dv["id"]
        return dv

    def contrat(self, d):
        ra = self.de("responsable.administratif")
        c = ra.post(f"/projets/{d['id']}/contrats", {"devisId": d["devisId"], "dateContrat": jour(max(d["age"] - 7, 0)), "lieu": "Casablanca"})
        ra.post(f"/contrats/{c['id']}/signer", {"motDePasse": MDP})
        # Suivi du contrat : envoyé au client, puis validé par lui pour les projets déjà avancés.
        ra.post(f"/contrats/{c['id']}/statut", {"statut": "envoye"})
        if d["age"] > 60: ra.post(f"/contrats/{c['id']}/statut", {"statut": "valide_client"})

    # ----- suivi de chantier
    def controler(self, d, did, ref, base, avis):
        """Étape 2 : bordereau signé, envoi déclaré, puis réponse du bureau de contrôle avec son rapport. Sans bureau au projet, l'étape est forcée."""
        cp, pid = self.de("chef.projet"), d["id"]
        if d.get("bct") is None:
            cp.post(f"{base}/etapes/2/forcer", {"motif": "Projet sans bureau de contrôle"}); return
        # Un dossier envoyé est terminé, avec au moins un dessinateur affecté.
        cp.post(f"/execution/{did}/dessinateurs", {"userId": self.users["dessinateur"]})
        c = cp.post(f"/projets/{pid}/bordereau-bct", {"type": "bordereau_bct", "dateCourrier": jour(0), "lieu": "Casablanca", "objet": "Transmission des plans d'exécution de post-tension",
            "entreprise": None, "modification": False, "lignes": [{"dalleId": did, "numeroPlan": None, "designation": "Plan de câblage et de ferraillage passif", "nombre": 3}]})
        cp.post(f"/projets/{pid}/bordereau-bct/{c['id']}/signer")
        cp.post(f"/projets/{pid}/envois-bct", {"bordereauId": c["id"], "date": jour(0)})
        e = next(x for x in cp.get(f"/projets/{pid}/execution")["dalles"] if x["dalleId"] == did)["bct"]["attente"]["envoiId"]
        cp.fichier("rapport_bct", e, f"rapport-bct-{ref}.pdf", pdf(f"Rapport du bureau de controle {ref}"), "application/pdf")
        r = cp.get(f"/fichiers?contexte=rapport_bct&cibleId={e}")["fichiers"][0]["id"]
        self.de("ingenieur").post(f"/projets/{pid}/envois-bct/reponse", {"rapportId": r, "date": jour(0), "resultats": [{"envoiId": e, "valide": True, "motif": avis}]})

    def avancer(self, d, j, cible):
        """Mène une dalle jusqu'à l'étape voulue, chaque geste étant fait par le rôle qui en a la charge."""
        pid, did = d["id"], d["dalleIds"][j]
        base = f"/projets/{pid}/dalles/{did}"
        fin = 4 if cible == "4v" else cible
        chantier, ing, log = self.de(d["chef"]), self.de("ingenieur"), self.de("responsable.logistique")
        resp, ra, cp = self.de("responsable.chantier"), self.de("responsable.administratif"), self.de("chef.projet")
        ref = f"{d['code']}-{j + 1:02d}"

        def valider(n):
            cp.post(f"{base}/etapes/{n}/valider", {"type": "technique"})
            ra.post(f"{base}/etapes/{n}/valider", {"type": "administrative"})
            if n in (9, 10): resp.post(f"{base}/etapes/{n}/valider", {"type": "chantier"})

        def photo(n, qui):
            qui.fichier("photo_etape", did, f"photo-etape-{n}-{ref}.png", png(90 + 15 * n, 120 + 10 * j, 150), "image/png", str(n))

        for n in range(1, fin + 1):
            if n == 1:
                des = self.de(["dessinateur", "anas.filali"][j % 2])
                v = des.post(f"{base}/versions", {"commentaire": "Première émission"})
                vid = v["versions"][0]["id"]
                des.fichier("plan_execution", vid, f"plan-execution-{ref}-A.pdf", pdf(f"Plan d'execution {ref} indice A"), "application/pdf", "plan")
                des.fichier("plan_execution", vid, f"modele-calcul-{ref}.pdf", pdf(f"Modele de calcul {ref}"), "application/pdf", "modele")
                if j % 3 == 0:
                    # Une modification ne s'ouvre qu'une fois le dossier précédent terminé : affectation du dessinateur, puis clôture.
                    cp.post(f"/execution/{did}/dessinateurs", {"userId": des.id})
                    cp.post(f"/execution/dossiers/{vid}/terminer")
                    v = des.post(f"{base}/versions", {"commentaire": "Reprise après remarques du BET : réservations déplacées"})
                    vid = v["versions"][0]["id"]
                    des.fichier("plan_execution", vid, f"plan-execution-{ref}-B.pdf", pdf(f"Plan d'execution {ref} indice B"), "application/pdf", "plan")
                    des.fichier("plan_execution", vid, f"modele-calcul-{ref}-B.pdf", pdf(f"Modele de calcul {ref} indice B"), "application/pdf", "modele")
                des.post(f"{base}/etapes/1/realiser", {"remarque": None})
            elif n == 2:
                self.controler(d, did, ref, base, "Avis favorable, sans réserve." if j % 2 == 0 else "Avis favorable avec observation sur l'enrobage en rive.")
            elif n == 3:
                photo(3, chantier); chantier.post(f"{base}/etapes/3/realiser", {"remarque": None})
            elif n == 4:
                surface = d["dalles"][j][3]
                nb = max(12, int(surface / 28))
                acc = [a for a in log.get(f"{base}/commande")["proposes"]][:6]
                tendons, num = [], 100 * (j + 1)
                for sens, torons, nombre, longueur in (("X", 4, nb, 18.5 + 1.5 * (j % 3)), ("Y", 4, int(nb * 0.7), 24.0 + 2.0 * (j % 2)), ("Y", 7, 6, 31.5)):
                    for k in range(nombre):
                        num += 1
                        tendons.append({"numero": str(num), "torons": torons, "sens": sens, "longueur": round(longueur + 0.07 * (k % 9), 2), "ancrages": 2})
                log.put(f"{base}/commande", {"tendons": tendons, "surface": surface,
                    "accessoires": [{"libelle": a["libelle"], "quantite": 4 + 3 * k, "unite": a.get("unite")} for k, a in enumerate(acc)]})
                log.post(f"{base}/etapes/4/realiser", {"remarque": None})
                if cible == "4v": return
                valider(4)
                # Les commandes usine ont chacune leur identifiant : on prend la première de la dalle. Cycle : préparée, envoyée, reçue.
                cid = log.get(f"{base}/commandes")["commandes"][0]["id"]
                etats = ["preparee", "envoyee", "recue"] if fin >= 5 else ["preparee"]
                for e in etats:
                    try: log.post(f"/logistique/commandes/{cid}/etat", {"etat": e})
                    except Erreur as x:
                        # Envoi bloqué si le stock de l'entité ne couvre pas la commande : on complète, puis on renvoie.
                        if "insuffisant" not in str(x): raise
                        dire(f"      stock complété avant l'envoi de la commande {ref}")
                        self.completer_stock(d["entite"], str(x))
                        log.post(f"/logistique/commandes/{cid}/etat", {"etat": e})
            elif n == 5:
                photo(5, chantier); chantier.post(f"{base}/etapes/5/realiser", {"remarque": None})
            elif n == 6:
                points = resp.get(f"{base}/auto-controle")["points"]
                resp.put(f"{base}/auto-controle", {"points": [{"code": p["code"], "resultat": "nc" if (k, j) == (2, 1) else "na" if k == 6 else "c",
                    "observation": "Recouvrement repris sur deux nappes avant coulage." if (k, j) == (2, 1) else None} for k, p in enumerate(points)]})
                photo(6, chantier)
                chantier.post(f"{base}/etapes/6/realiser", {"remarque": None})
            elif n == 7:
                photo(7, chantier); chantier.post(f"{base}/etapes/7/realiser", {"remarque": "Coulage en une seule phase, béton pompé."})
            elif n == 8:
                if j == 1:
                    # Un premier rapport non conforme, gardé dans l'historique, puis un second conforme.
                    r = ing.post(f"{base}/rapports-ecrasement", {"valeur": 19.8, "conforme": False, "remarque": "Résistance insuffisante à 3 jours : nouvel essai demandé."})
                    ing.fichier("rapport_ecrasement", r["rapports"][0]["id"], f"rapport-ecrasement-{ref}-1.pdf", pdf(f"Rapport d'ecrasement {ref} : 19,8 MPa a 3 jours"), "application/pdf")
                r = ing.post(f"{base}/rapports-ecrasement", {"valeur": round(26.5 + 0.6 * j, 1), "conforme": True, "remarque": None})
                ing.fichier("rapport_ecrasement", r["rapports"][0]["id"], f"rapport-ecrasement-{ref}.pdf", pdf(f"Rapport d'ecrasement {ref}"), "application/pdf")
                ing.post(f"{base}/etapes/8/realiser", {"remarque": "Résistance atteinte à 4 jours : mise en tension autorisée."})
            elif n == 9:
                valider(9)
                fiche = chantier.get(f"{base}/tension")
                cables = fiche["cables"]
                # CR et CMP se choisissent dans les listes proposées (chefs de région, responsables des chantiers).
                cr = fiche.get("crPropose") or (fiche.get("chefsRegion") or [None])[0]
                cmp = (fiche.get("responsablesChantier") or [None])[0]
                mesures = []
                for k, c in enumerate(cables):
                    th = c["theorique"]; total = th * (0.98 + 0.01 * (k % 7))
                    un_cote = c["longueur"] is not None and c["longueur"] < 20 and k % 3 == 0
                    a = round(total if un_cote else total * 0.52, 0)
                    a25 = 30 + (k % 5)
                    m = {"cable": c["cable"], "longueur": c["longueur"], "theorique": th, "a25": a25, "a100": a25 + a, "b25": None, "b100": None}
                    if not un_cote: m["b25"] = 28 + (k % 4); m["b100"] = m["b25"] + round(total - a, 0)
                    mesures.append(m)
                chantier.put(f"{base}/tension", {"cables": mesures, "forceKn": 195, "cr": cr, "cmp": cmp})
                chantier.post(f"{base}/etapes/9/realiser", {"remarque": "Mise en tension réalisée sans incident, allongements conformes."})
            elif n == 10:
                valider(10)
                fi = chantier.get(f"{base}/injection")
                signature = "data:image/png;base64," + __import__("base64").b64encode(png(245, 245, 245, 60)).decode()
                chantier.put(f"{base}/injection", {"airAmbiant": 24.5, "malaxeur": "Malaxeur MX-200", "pompe": "Pompe PH-15",
                    "cimentType": fi.get("cimentType") or "CPJ 45", "cimentKg": fi.get("cimentKg") or 50, "cimentTemperature": 22, "eau": fi.get("eau") or "Eau potable",
                    "eauLitres": fi.get("eauLitres") or 19, "adjuvantType": fi.get("adjuvantType") or "Fluidifiant expansif", "adjuvantGrammes": fi.get("adjuvantGrammes") or 500,
                    "cables": [{"cable": c["cable"], "testAir": True, "fluidite": 13 + (k % 4), "temperature": 23 + (k % 3), "pression": 5 + 0.5 * (k % 3),
                                "depart": f"{9 + k // 12:02d}:{(k * 5) % 60:02d}", "fin": f"{9 + k // 12:02d}:{(k * 5) % 60 + 4:02d}"} for k, c in enumerate(fi["cables"])],
                    "clientNom": "Représentant du maître d'ouvrage", "clientSignature": signature})
                chantier.post(f"{base}/etapes/10/realiser", {"remarque": None, "motDePasse": MDP})
            elif n == 11:
                resp.post(f"{base}/etapes/11/realiser", {"remarque": "Réception sans réserve."})

    # ----- factures et règlements
    def regler(self, facture, montant, mode, age, session="responsable.administratif", echeance=None):
        """Paiement sur le projet, ventilé entre les dalles de la facture (ou toutes les dalles pour un acompte) au prorata de leur reste."""
        refs = {"cheque": "CHQ 7745" + str(age).zfill(3), "virement": "VIR 2026-" + str(4000 + age), "effet": "LCN 5521" + str(age).zfill(3), "especes": None}
        s = self.de(session)
        vue = s.get(f"/projets/{facture['projetId']}/paiements")
        dalles = None if facture.get("acompte") else {l["libelle"].split(" · ")[0] for l in s.get(f"/factures/{facture['id']}")["lignes"]}
        ouvertes = [x for x in vue["dalles"] if x["aCouvrir"] > 0 and (dalles is None or x["reference"] in dalles)]
        total = sum(x["aCouvrir"] for x in ouvertes)
        if total <= 0: return
        montant, parts, cumul = min(montant, total), [], 0
        for i, x in enumerate(ouvertes):
            part = round(montant - cumul, 2) if i == len(ouvertes) - 1 else round(montant * x["aCouvrir"] / total, 2)
            cumul += part
            parts.append({"dalleId": x["dalleId"], "montant": min(part, x["aCouvrir"])})
        s.post(f"/projets/{facture['projetId']}/paiements", {"datePaiement": jour(age), "mode": mode, "reference": refs[mode], "dalles": parts,
            "banque": None if mode == "especes" else ["Attijariwafa bank", "Banque Populaire", "BMCE Bank of Africa", "CIH Bank"][age % 4], "echeanceEffet": echeance, "motDePasse": MDP})

    def acompte(self, d, ttc, age, mode="virement"):
        """Plus de facture d'acompte : le paiement à la signature se saisit directement sur les dalles (voir regler)."""
        return {"projetId": d["id"], "totalTTC": ttc, "acompte": True}

    def livrer(self, d, indices, age):
        log = self.de("administrateur")
        b = log.post("/livraisons", {"projetId": d["id"], "dateLivraison": jour(age), "dalleIds": [d["dalleIds"][k] for k in indices]})
        log.post(f"/livraisons/{b['id']}/signer", {"motDePasse": MDP})
        return b

    def facturer(self, d, bons, age, delai=30, mode="virement", session="responsable.administratif"):
        a = self.de(session)
        f = a.post("/factures", {"projetId": d["id"], "type": "livraison", "bonIds": [b["id"] for b in bons], "dateFacture": jour(age), "echeance": jour(age - delai), "modeReglement": mode})
        a.post(f"/factures/{f['id']}/signer", {"motDePasse": MDP})
        return f

    def avoir(self, f, age, motif, ht=None):
        ra = self.de("responsable.administratif")
        a = ra.post(f"/factures/{f['id']}/avoirs", {"total": ht is None, "montantHT": ht, "dateAvoir": jour(age), "motif": motif})
        ra.post(f"/avoirs/{a['avoirs'][-1]['id']}/signer", {"motDePasse": MDP})
        return a

    def rembourser(self, d, age, montant, reference):
        """Rembourse le trop-perçu d'une dalle du projet (le remboursement se fait par dalle) : il naît ici de l'avoir sur une facture déjà réglée."""
        ra = self.de("responsable.administratif")
        excedent = [x for x in ra.get(f"/projets/{d['id']}/paiements")["dalles"] if x["tropPercu"] > 0]
        if not excedent: return
        x = excedent[0]
        ra.post(f"/projets/{d['id']}/remboursements", {"dalleId": x["dalleId"], "datePaiement": jour(age), "mode": "virement",
            "montant": min(montant, x["tropPercu"]), "reference": reference, "banque": "Attijariwafa bank", "motDePasse": MDP})

    def finances(self):
        """Factures, règlements et avoirs, joués dans l'ordre des dates pour que les numéros se suivent."""
        P = {d["cle"]: d for d in PROJETS}
        ev, m = [], {}
        def a(age, fn): ev.append((age, len(ev), fn))

        d = P["anfa"]; t = d["ttc"]
        a(142, lambda d=d, t=t: m.__setitem__("anfa0", self.acompte(d, round(t * 0.30, 2), 142)))
        a(138, lambda: self.regler(m["anfa0"], m["anfa0"]["totalTTC"], "virement", 138))
        a(110, lambda d=d: m.__setitem__("anfaB1", self.livrer(d, [0, 1], 110)))
        a(108, lambda d=d: m.__setitem__("anfa1", self.facturer(d, [m["anfaB1"]], 108)))
        a(95, lambda: self.regler(m["anfa1"], m["anfa1"]["totalTTC"], "cheque", 95, "administrateur"))
        a(80, lambda d=d: m.__setitem__("anfaB2", self.livrer(d, [2, 3], 80)))
        a(78, lambda d=d: m.__setitem__("anfa2", self.facturer(d, [m["anfaB2"]], 78, mode="cheque")))
        a(60, lambda: self.regler(m["anfa2"], m["anfa2"]["totalTTC"], "virement", 60))
        a(55, lambda: self.avoir(m["anfa2"], 55, "Geste commercial : reprise d'une réservation oubliée au 3e étage", 5000))
        a(50, lambda d=d: self.rembourser(d, 50, 6000, "VIR RMB 2026-031"))
        a(50, lambda d=d: m.__setitem__("anfaB3", self.livrer(d, [4], 50)))
        a(48, lambda d=d: m.__setitem__("anfa3", self.facturer(d, [m["anfaB3"]], 48)))
        a(30, lambda: self.regler(m["anfa3"], round(m["anfa3"]["totalTTC"] * 0.6, 2), "virement", 30))
        a(6, lambda: self.regler(m["anfa3"], round(m["anfa3"]["totalTTC"] * 0.4 - 1, 2), "effet", 6, echeance=(AUJ + timedelta(days=40)).isoformat()))

        d = P["golf"]
        a(114, lambda d=d: m.__setitem__("golf0", self.acompte(d, 40000, 114, "cheque")))
        a(112, lambda: self.regler(m["golf0"], 5000, "especes", 112, "administrateur"))
        a(111, lambda: self.regler(m["golf0"], 35000, "cheque", 111, "administrateur"))
        a(70, lambda d=d: m.__setitem__("golfB", self.livrer(d, [0, 1], 70)))
        a(68, lambda d=d: m.__setitem__("golf1", self.facturer(d, [m["golfB"]], 68, mode="cheque")))
        a(62, lambda: self.avoir(m["golf1"], 62, "Remise accordée après retard de livraison de la dalle haute", 3000))
        a(40, lambda: self.regler(m["golf1"], round(m["golf1"]["totalTTC"] - 3600, 2), "cheque", 40))

        d = P["marina"]; t = d["ttc"]
        a(92, lambda d=d, t=t: m.__setitem__("mar0", self.acompte(d, round(t * 0.30, 2), 92)))
        a(88, lambda: self.regler(m["mar0"], m["mar0"]["totalTTC"], "virement", 88))
        a(55, lambda d=d: m.__setitem__("marB1", self.livrer(d, [0, 1], 55)))
        a(53, lambda d=d: m.__setitem__("mar1", self.facturer(d, [m["marB1"]], 53, mode="effet")))
        a(45, lambda: self.regler(m["mar1"], round(m["mar1"]["totalTTC"] / 2, 2), "effet", 45, echeance=jour(10)))
        a(44, lambda: self.regler(m["mar1"], round(m["mar1"]["totalTTC"] / 2 - 1, 2), "effet", 44, echeance=(AUJ + timedelta(days=20)).isoformat()))
        a(25, lambda d=d: m.__setitem__("marB2", self.livrer(d, [2], 25)))
        a(23, lambda d=d: m.__setitem__("mar2", self.facturer(d, [m["marB2"]], 23, delai=15)))
        a(10, lambda d=d: m.__setitem__("marB3", self.livrer(d, [3], 10)))
        a(3, lambda d=d: m.__setitem__("mar3", self.facturer(d, [m["marB3"]], 3)))
        a(1, lambda: self.regler(m["mar3"], round(m["mar3"]["totalTTC"] * 0.5, 2), "virement", 1))

        d = P["clinique"]; t = d["ttc"]
        a(72, lambda d=d, t=t: m.__setitem__("cli0", self.acompte(d, round(t * 0.20, 2), 72)))
        a(70, lambda: self.regler(m["cli0"], m["cli0"]["totalTTC"], "virement", 70))
        a(30, lambda d=d: m.__setitem__("cliB1", self.livrer(d, [0, 1], 30)))
        a(28, lambda d=d: m.__setitem__("cli1", self.facturer(d, [m["cliB1"]], 28, delai=20, session="administrateur")))
        a(22, lambda d=d: m.__setitem__("cliB2", self.livrer(d, [2], 22)))
        a(21, lambda d=d: m.__setitem__("cli2", self.facturer(d, [m["cliB2"]], 21)))
        a(20, lambda: self.avoir(m["cli2"], 20, "Facture émise par erreur : la dalle du 2e étage n'était pas encore livrée en totalité"))

        d = P["logis"]; t = d["ttc"]
        a(52, lambda d=d, t=t: m.__setitem__("log0", self.acompte(d, round(t * 0.25, 2), 52, "cheque")))
        a(47, lambda: self.regler(m["log0"], round(m["log0"]["totalTTC"] * 0.5, 2), "cheque", 47))
        a(15, lambda d=d: m.__setitem__("logB", self.livrer(d, [0], 15)))
        a(2, lambda d=d: m.__setitem__("log1", self.facturer(d, [m["logB"]], 2, mode="cheque", session="administrateur")))
        a(0, lambda: self.regler(m["log1"], 60000, "cheque", 0, "administrateur"))

        d = P["agdal"]; t = d["ttc"]
        a(33, lambda d=d, t=t: m.__setitem__("agd0", self.acompte(d, round(t * 0.30, 2), 33)))

        d = P["massira"]
        a(18, lambda d=d: m.__setitem__("mas0", self.acompte(d, 250000, 18)))
        a(12, lambda: self.regler(m["mas0"], 250000, "virement", 12))

        for _, _, fn in sorted(ev, key=lambda x: (-x[0], x[1])): fn()
        dire(f"  {len(ev)} opérations : bons de livraison, factures, règlements, avoirs, remboursement")

    def depenses(self):
        n = 0
        for d in PROJETS:
            for j, cible in enumerate(d["cibles"]):
                if not isinstance(cible, int) or cible < 5: continue
                surface, did = d["dalles"][j][3], d["dalleIds"][j]
                age = max(d["age"] - 35 - 12 * j, 3)
                lignes = [(self.categories[0], surface * 31, "virement", "Torons et ancrages, facture fournisseur fictive", age + 6, "administrateur"),
                          (self.categories[1 % len(self.categories)], surface * 9.5, "virement", "Équipe de pose, quinzaine", age, "responsable.chantier"),
                          (self.categories[2 % len(self.categories)], 1800 + 350 * j, "especes", "Transport des bobines et du matériel de mise en tension", age + 2, d["chef"])]
                for cat, montant, mode, libelle, quand, qui in lignes:
                    self.de(qui).post(f"/projets/{d['id']}/depenses", {"dalleId": did, "categorie": cat, "dateDepense": jour(quand), "montant": round(montant, 2),
                                                                       "mode": mode, "reference": None if mode == "especes" else f"VIR F-{1000 + n}", "libelle": libelle})
                    n += 1
        ra = self.de("responsable.administratif")
        generales = [("Loyer du dépôt et des bureaux", 18500, "virement"), ("Salaires du personnel administratif", 64000, "virement"), ("Carburant et péages", 4300, "especes"),
                     ("Électricité et eau", 3150, "cheque"), ("Entretien des vérins et des pompes", 7800, "cheque")]
        for mois in range(5):
            for k, (libelle, montant, mode) in enumerate(generales):
                if k == 4 and mois % 2: continue
                entite = "APT" if (k + mois) % 2 == 0 else "BBR"
                x = ra.post("/depenses", {"entite": entite, "dateDepense": jour(mois * 30 + 2 + k), "libelle": libelle, "montant": montant + 120 * mois, "mode": mode,
                                          "reference": None if mode == "especes" else f"{'CHQ' if mode == 'cheque' else 'VIR'} G-{200 + n}"})
                n += 1
        ra.post(f"/depenses/{x['id']}/annuler", {"motif": "Saisie en double"})
        dire(f"  {n} dépenses, de dalle et générales")

    def courriers(self):
        ing, n = self.de("ingenieur"), 0
        for d in PROJETS:
            faits = [(j, c) for j, c in enumerate(d["cibles"]) if c]
            if not faits: continue
            lignes = [{"dalleId": d["dalleIds"][j], "numeroPlan": f"PT-{j + 1:02d}{'B' if j % 3 == 0 else 'A'}", "designation": "Plan de câblage et de ferraillage passif", "nombre": 3} for j, _ in faits]
            # Les bordereaux au bureau de contrôle sont établis avec l'étape 2 (voir controler).
            for type_, cle, age in (("bordereau_bet", "bet", 6),):
                if d.get(cle) is None: continue
                c = ing.post(f"/projets/{d['id']}/courriers", {"type": type_, "dateCourrier": jour(max(d["age"] - age, 0)), "lieu": "Casablanca",
                    "objet": "Transmission des plans d'exécution de post-tension", "entreprise": None, "modification": False, "lignes": lignes})
                ing.post(f"/courriers/{c['id']}/signer", {"motDePasse": MDP}); n += 1
        d = next(x for x in PROJETS if x["cle"] == "marina")
        c = ing.post(f"/projets/{d['id']}/courriers", {"type": "bordereau_bet", "dateCourrier": jour(30), "lieu": "Tanger", "objet": "Plans modifiés après remarques",
            "entreprise": None, "modification": True, "lignes": [{"dalleId": d["dalleIds"][0], "numeroPlan": "PT-01C", "designation": "Plan de câblage modifié", "nombre": 2}]})
        self.de("chef.projet").post(f"/courriers/{c['id']}/annuler", {"motif": "Mauvais indice de plan joint au bordereau"})
        # Conformité des dalles réalisées, puis attestations.
        cp = self.de("chef.projet")
        for d in PROJETS:
            finies = [j for j, c in enumerate(d["cibles"]) if c == 11]
            conformes = []
            for j in finies:
                ok = not (d["cle"] == "golf" and j == 1)
                cp.put(f"/projets/{d['id']}/dalles/{d['dalleIds'][j]}/conformite", {"conforme": ok, "remarque": None if ok else "Flèche à surveiller en rive : contrôle complémentaire demandé."})
                if ok: conformes.append(j)
            if conformes and d["cle"] != "marina":
                c = cp.post(f"/projets/{d['id']}/courriers", {"type": "attestation", "dateCourrier": jour(15), "lieu": "Casablanca", "objet": None, "entreprise": None,
                    "modification": False, "lignes": [{"dalleId": d["dalleIds"][j], "numeroPlan": None, "designation": None, "nombre": 1} for j in conformes]})
                cp.post(f"/courriers/{c['id']}/signer", {"motDePasse": MDP}); n += 1
        dire(f"  {n + 1} courriers : bordereaux et attestations de conformité")

    def divers(self):
        P = {d["cle"]: d for d in PROJETS}
        notes = [("anfa", "chef.projet", "Réception finale prononcée, levée des réserves faite avec le maître d'ouvrage."),
                 ("marina", "ingenieur", "Le BET demande une note de calcul complémentaire pour le plancher haut du 3e étage."),
                 ("marina", "chef.projet", "Grue indisponible deux jours la semaine prochaine : pose décalée."),
                 ("clinique", "responsable.administratif", "Attestation d'exonération de TVA reçue et vérifiée."),
                 ("logis", "responsable.logistique", "Commande usine de la zone 2 en attente de validation depuis lundi."),
                 ("agdal", "chef.projet", "Relance du client pour l'acompte, sans réponse à ce jour."),
                 ("riad", "chef.projet", "Le client compare avec une solution en dalle pleine, décision attendue sous quinzaine.")]
        for cle, qui, texte in notes: self.de(qui).post(f"/projets/{P[cle]['id']}/remarques", {"texte": texte})
        self.dir.post(f"/projets/{P['agdal']['id']}/bloquer", {"motif": "Acompte impayé malgré deux relances"})
        dire("  remarques de suivi, et un projet bloqué pour impayé")

    def referentiels(self):
        dire("Comptes et fonctions"); self.utilisateurs()
        dire("Référentiels"); self.partenaires(); self.regions(); self.stock_post_tension()

    def lancer(self):
        dire("Projets de post-tension")
        for d in PROJETS:
            self.projet(d)
            self.equipe(d, PROJETS.index(d))
            dv = self.devis(d, PROJETS.index(d))
            dv = self.dir.get(f"/devis/{dv['id']}")
            dire(f"  {d['code']}  {d['libelle']} : devis {dv['numero']} v{dv['version']}, {dv['etatLabel'].lower()}, {dh(dv['totalTTC'])} TTC")
            d["ttc"] = dv["totalTTC"]
            if "devisId" not in d: continue
            self.contrat(d)
            for j, cible in enumerate(d["cibles"]):
                if cible: self.avancer(d, j, cible)
            dire("      dalles : " + ", ".join(str(c) for c in d["cibles"]) + " étapes faites")


def negoce(demo):
    """Ventes directes, achats et stock : catalogue, un achat reçu et payé, un groupe de prix, une vente complète (devis signé, livraison, facture, encaissement)."""
    d = demo.dir
    if any(a["code"] == "POU-12" for a in d.get("/negoce/articles")):
        dire("  déjà présentes"); return
    cats = {c["libelle"]: c["id"] for c in d.get("/negoce/categories")}
    unites = {u["libelle"]: u["id"] for u in d.get("/negoce/unites")}
    def article(code, des, cat, prix, origine="achete", cout=0):
        return d.post("/negoce/articles", {"code": code, "designation": des, "categorieId": cats[cat], "uniteId": unites["Pièce"], "prixVente": prix, "origine": origine, "coutMoyen": cout, "seuilAlerte": 50})["id"]
    pou = article("POU-12", "Poutrelle précontrainte 12 cm", "Poutrelles", 95)
    hou = article("HOU-16", "Hourdis 16 cm", "Hourdis", 11, "produit", 7)
    agg = article("AGG-20", "Agglo creux 20 cm", "Agglos", 4.8)
    f1 = d.post("/negoce/fournisseurs", {"nom": "Aciers du Nord (démo)", "telephone": "0522000000"})["id"]
    f2 = d.post("/negoce/fournisseurs", {"nom": "Ciments Atlas (démo)", "telephone": "0522111111"})["id"]
    d.put("/negoce/prix-achat", {"articleId": pou, "fournisseurId": f1, "prixAchat": 62})
    d.put("/negoce/prix-achat", {"articleId": agg, "fournisseurId": f2, "prixAchat": 3.1})
    achat = d.post("/negoce/achats", {"entite": "APT", "fournisseurId": f1, "dateCommande": jour(20), "lignes": [{"articleId": pou, "quantite": 400}]})
    a = d.get("/negoce/achats/" + achat["id"])
    d.post(f"/negoce/achats/{achat['id']}/receptions", {"date": jour(15), "lignes": [{"ligneId": a["lignes"][0]["id"], "quantite": 400}]})
    d.post(f"/negoce/achats/{achat['id']}/factures", {"numero": "AN-2026-114", "date": jour(15), "montantTtc": round(400 * 62 * 1.2, 2)})
    d.post(f"/negoce/achats/{achat['id']}/paiements", {"date": jour(10), "montant": 15000, "mode": "virement", "reference": "VIR-0042"})
    achat2 = d.post("/negoce/achats", {"entite": "APT", "fournisseurId": f2, "dateCommande": jour(3), "lignes": [{"articleId": agg, "quantite": 2000}]})
    # Un stock par entité : la vente de démonstration se fait chez Africa PT ; BECOMAR a aussi son propre stock de hourdis.
    d.post("/negoce/mouvements", {"articleId": hou, "entite": "APT", "type": "production", "quantite": 800, "coutUnitaire": 7, "motif": "Production du lot démo"})
    d.post("/negoce/mouvements", {"articleId": hou, "entite": "BBR", "type": "production", "quantite": 400, "coutUnitaire": 6.5, "motif": "Production de l'usine de Berrechid (démo)"})
    d.post("/negoce/mouvements", {"articleId": agg, "entite": "APT", "type": "inventaire", "quantite": 300, "motif": "Inventaire de départ"})
    toron = next(x for x in d.get("/negoce/articles") if x["code"] == "TOR-T15.7")
    d.post("/negoce/mouvements", {"articleId": toron["id"], "entite": "APT", "type": "entree", "metres": 50000, "motif": "Réception de toron (démo)"})
    # Clients ordinaires : la fiche « société du groupe » (AFRICA PT) ne reçoit pas ces ventes.
    clients = [demo.client(0), demo.client(1)]
    clients = [{"id": c} for c in clients if c]
    if len(clients) < 2: dire("  pas assez de clients pour la vente démo"); return
    g = d.post("/negoce/groupes", {"nom": "Revendeurs (démo)", "description": "Remise de 8 % sur les poutrelles, hourdis à prix fixé", "regles": [
        {"categorieId": cats["Poutrelles"], "type": "pourcent", "valeur": 8}, {"articleId": hou, "type": "prix", "valeur": 9.5}]})["id"]
    d.post(f"/negoce/groupes/{g}/membres", {"clientId": clients[0]["id"]})
    dv = d.post("/negoce/devis", {"entite": "APT", "clientId": clients[0]["id"], "dateDocument": jour(8), "lignes": [{"articleId": pou, "quantite": 120}, {"articleId": hou, "quantite": 300}]})
    d.post(f"/negoce/devis/{dv['id']}/signer")
    cmd = d.post(f"/negoce/devis/{dv['id']}/commande")
    c = d.get("/negoce/commandes/" + cmd["id"])
    lp = next(l for l in c["lignes"] if l["articleId"] == pou)["id"]; lh = next(l for l in c["lignes"] if l["articleId"] == hou)["id"]
    bl = d.post("/negoce/livraisons", {"commandeId": cmd["id"], "dateDocument": jour(5), "lignes": [{"ligneId": lp, "quantite": 80}, {"ligneId": lh, "quantite": 300}]})
    d.post(f"/negoce/livraisons/{bl['id']}/signer")
    fa = d.post("/negoce/factures", {"commandeId": cmd["id"], "dateDocument": jour(4), "lignes": [{"ligneId": lp, "quantite": 80}, {"ligneId": lh, "quantite": 300}]})
    d.post(f"/negoce/factures/{fa['id']}/signer")
    d.post("/negoce/encaissements", {"factureId": fa["id"], "date": jour(2), "montant": 5000, "mode": "virement", "reference": "VIR-9001"})
    d.post("/negoce/devis", {"entite": "BBR", "clientId": clients[1]["id"], "dateDocument": jour(1), "lignes": [{"articleId": agg, "quantite": 500}]})
    dire(f"  catalogue de 3 articles, 2 fournisseurs, achats {achat['numero']} et {achat2['numero']}, groupe de prix, vente {dv['numero']} jusqu'à la facture {fa['numero']}")


def suite(demo):
    dire("Factures et règlements"); demo.finances()
    dire("Dépenses"); demo.depenses()
    dire("Courriers"); demo.courriers()
    dire("Suivi"); demo.divers()


# --------------------------------------------------------------------------- négoce par entité (lot 1 BECOMAR)

def articles_par_code(d):
    return {a["code"]: a for a in d.get("/negoce/articles")}


def article(demo, code, designation, categorie, unite, origine, prix, cout=None, seuils=None):
    """Article créé s'il manque, puis réglé par entité : prix de vente APT et BBR, seuil d'alerte, coût moyen d'un article produit."""
    d = demo.dir
    arts = articles_par_code(d)
    cats = {c["libelle"]: c["id"] for c in d.get("/negoce/categories")}
    unites = {u["libelle"]: u["id"] for u in d.get("/negoce/unites")}
    entites = [{"entite": e, "prixVente": prix[e], "seuilAlerte": (seuils or {}).get(e, 0), "coutMoyen": cout if origine == "produit" else None} for e in ("APT", "BBR")]
    if code in arts:
        aid = arts[code]["id"]
    else:
        aid = d.post("/negoce/articles", {"code": code, "designation": designation, "categorieId": cats[categorie], "uniteId": unites[unite], "prixVente": prix["APT"],
                                          "origine": origine, "coutMoyen": cout or 0, "seuilAlerte": 0, "entites": entites})["id"]
    demo.regler_article(aid, entites)
    return aid


def mouvement(d, aid, entite, type_, quantite, motif, cout=None, age=60):
    d.post("/negoce/mouvements", {"articleId": aid, "entite": entite, "type": type_, "quantite": quantite, "coutUnitaire": cout, "date": jour(age), "motif": motif})


def negoce_entites(demo):
    """Catalogue à prix et stock par entité, groupes de clients, ventes complètes dans les deux sociétés (avoir compris), achats reçus en partie et en totalité."""
    d = demo.dir
    if "BOR-T2" in articles_par_code(d):
        dire("  déjà présent"); return
    if not any(c["libelle"] == "Éléments sur plan" for c in d.get("/negoce/categories")):
        d.post("/negoce/categories", {"libelle": "Éléments sur plan", "ordre": 6})
    # Articles existants du négoce de départ : prix propres à chaque entité.
    pou = article(demo, "POU-12", "Poutrelle précontrainte 12 cm", "Poutrelles", "Pièce", "achete", {"APT": 95, "BBR": 89}, seuils={"APT": 50, "BBR": 50})
    hou = article(demo, "HOU-16", "Hourdis 16 cm", "Hourdis", "Pièce", "produit", {"APT": 12, "BBR": 9.5}, cout=7, seuils={"BBR": 300})
    agg = article(demo, "AGG-20", "Agglo creux 20 cm", "Agglos", "Pièce", "achete", {"APT": 5.2, "BBR": 4.8})
    # Produits de l'usine de Berrechid et achats courants.
    hou12 = article(demo, "HOU-12", "Hourdis 12 cm", "Hourdis", "Pièce", "produit", {"APT": 10.5, "BBR": 8.2}, cout=5.6, seuils={"BBR": 500})
    bor = article(demo, "BOR-T2", "Bordure de trottoir T2", "Divers", "Pièce", "produit", {"APT": 48, "BBR": 42}, cout=27, seuils={"BBR": 100})
    pav = article(demo, "PAV-8", "Pavé autobloquant 8 cm", "Divers", "Mètre carré", "produit", {"APT": 95, "BBR": 85}, cout=52)
    cim = article(demo, "CIM-CPJ45", "Ciment CPJ 45 (sac de 50 kg)", "Divers", "Sac", "achete", {"APT": 78, "BBR": 75}, seuils={"BBR": 500})
    gra = article(demo, "GRA-815", "Gravette 8/15", "Divers", "Tonne", "achete", {"APT": 160, "BBR": 150})
    fer = article(demo, "FER-HA10", "Rond à béton HA10", "Divers", "Tonne", "achete", {"APT": 9800, "BBR": 9600}, seuils={"APT": 3})
    # Éléments des projets sur plan (lot 4) : fabriqués par l'usine, vendus au m² ou au mètre.
    article(demo, "DAL-20", "Dalle alvéolée 20 cm", "Éléments sur plan", "Mètre carré", "produit", {"APT": 420, "BBR": 380}, cout=240)
    article(demo, "PRT-EPS", "Plancher réticulé, caissons EPS", "Éléments sur plan", "Mètre carré", "produit", {"APT": 360, "BBR": 330}, cout=205)
    article(demo, "CHB-PP", "Poutre préfabriquée de charpente", "Éléments sur plan", "Mètre", "produit", {"APT": 980, "BBR": 900}, cout=610)

    # Stock initial par entité : inventaire de départ pour les achats, entrée de production pour les produits.
    for aid, apt, bbr, cout in ((pou, 0, 150, 61), (agg, 0, 1200, 3.1), (cim, 300, 120, 62), (gra, 40, 90, 118), (fer, 1.5, 6, 8200)):
        for entite, q in (("APT", apt), ("BBR", bbr)):
            if q: mouvement(d, aid, entite, "entree", q, "Inventaire de départ (démo)", cout, 90)
    for aid, bbr, cout in ((hou12, 2500, 5.6), (bor, 600, 27), (pav, 450, 52)):
        mouvement(d, aid, "BBR", "production", bbr, "Stock de l'usine à la mise en service (démo)", cout, 90)
    mouvement(d, hou12, "APT", "production", 400, "Stock de départ Africa PT (démo)", 5.9, 90)
    mouvement(d, agg, "BBR", "sortie", 40, "Casse au chargement", None, 30)

    # Groupes de clients : remise globale, prix fixé sur un article, remise par catégorie.
    groupes = {g["nom"]: g["id"] for g in d.get("/negoce/groupes")}
    cats = {c["libelle"]: c["id"] for c in d.get("/negoce/categories")}
    def groupe(nom, description, regles, membres):
        gid = groupes.get(nom) or d.post("/negoce/groupes", {"nom": nom, "description": description, "regles": regles})["id"]
        for m in membres: d.post(f"/negoce/groupes/{gid}/membres", {"clientId": m})
    groupe("Promoteurs immobiliers (démo)", "Remise de 5 % sur tout le catalogue", [{"type": "pourcent", "valeur": 5}], [demo.client(5), demo.client(6)])
    groupe("Entreprises de travaux (démo)", "Hourdis 12 à prix fixé, 6 % sur les agglos", [{"articleId": hou12, "type": "prix", "valeur": 7.9}, {"categorieId": cats["Agglos"], "type": "pourcent", "valeur": 6}],
           [demo.client(3), demo.client(10)])

    # Vente BECOMAR complète : devis signé, commande, livraison totale, facture, encaissement total.
    v = d.post("/negoce/devis", {"entite": "BBR", "clientId": demo.client(5), "dateDocument": jour(26), "lignes": [
        {"articleId": hou12, "quantite": 1200}, {"articleId": bor, "quantite": 150}, {"articleId": cim, "quantite": 40}]})
    d.post(f"/negoce/devis/{v['id']}/signer")
    cmd = d.post(f"/negoce/devis/{v['id']}/commande"); c = d.get("/negoce/commandes/" + cmd["id"])
    tout = [{"ligneId": l["id"], "quantite": l["quantite"]} for l in c["lignes"]]
    bl = d.post("/negoce/livraisons", {"commandeId": cmd["id"], "dateDocument": jour(22), "lignes": tout}); d.post(f"/negoce/livraisons/{bl['id']}/signer")
    fa = d.post("/negoce/factures", {"commandeId": cmd["id"], "dateDocument": jour(21), "echeance": jour(-9), "lignes": tout}); d.post(f"/negoce/factures/{fa['id']}/signer")
    fd = d.get("/negoce/factures/" + fa["id"])
    d.post("/negoce/encaissements", {"factureId": fa["id"], "date": jour(12), "montant": fd.get("totalTtc") or fd.get("totalTTC"), "mode": "cheque", "reference": "CHQ 4410287"})

    # Vente Africa PT : livraison partielle, facture de la part livrée, avoir pour casse, encaissement partiel.
    v2 = d.post("/negoce/devis", {"entite": "APT", "clientId": demo.client(6), "dateDocument": jour(15), "lignes": [{"articleId": hou12, "quantite": 300}, {"articleId": cim, "quantite": 80}]})
    d.post(f"/negoce/devis/{v2['id']}/signer")
    cmd2 = d.post(f"/negoce/devis/{v2['id']}/commande"); c2 = d.get("/negoce/commandes/" + cmd2["id"])
    part = [{"ligneId": l["id"], "quantite": l["quantite"] if l["articleId"] == hou12 else 50} for l in c2["lignes"]]
    bl2 = d.post("/negoce/livraisons", {"commandeId": cmd2["id"], "dateDocument": jour(11), "lignes": part}); d.post(f"/negoce/livraisons/{bl2['id']}/signer")
    fa2 = d.post("/negoce/factures", {"commandeId": cmd2["id"], "dateDocument": jour(10), "echeance": jour(-20), "lignes": part}); d.post(f"/negoce/factures/{fa2['id']}/signer")
    f2 = d.get("/negoce/factures/" + fa2["id"])
    lh = next(l for l in f2["lignes"] if l["articleId"] == hou12)
    av = d.post("/negoce/avoirs", {"factureId": fa2["id"], "dateDocument": jour(7), "motif": "Hourdis cassés à la livraison, constatés avec le client", "lignes": [{"ligneId": lh["id"], "quantite": 25}]})
    d.post(f"/negoce/avoirs/{av['id']}/signer")
    d.post("/negoce/encaissements", {"factureId": fa2["id"], "date": jour(4), "montant": 2500, "mode": "especes", "reference": None})
    # Devis en attente du client, chez BECOMAR.
    d.post("/negoce/devis", {"entite": "BBR", "clientId": demo.client(10), "dateDocument": jour(2), "lignes": [{"articleId": pav, "quantite": 220}, {"articleId": bor, "quantite": 90}]})

    # Achats BECOMAR : une commande reçue en partie (facture et paiement de la part reçue), une reçue en totalité.
    fournisseurs = {f["nom"]: f["id"] for f in d.get("/negoce/fournisseurs")}
    def fournisseur(nom, ville):
        return fournisseurs.get(nom) or d.post("/negoce/fournisseurs", {"nom": nom, "contact": "Service commercial", "telephone": "0522 30 30 30", "ville": ville})["id"]
    fc = fournisseur("Cimenterie de l'Oriental (démo)", "Oujda"); fg = fournisseur("Carrières de la Chaouia (démo)", "Berrechid")
    d.put("/negoce/prix-achat", {"articleId": cim, "fournisseurId": fc, "prixAchat": 62})
    d.put("/negoce/prix-achat", {"articleId": gra, "fournisseurId": fg, "prixAchat": 118})
    a1 = d.post("/negoce/achats", {"entite": "BBR", "fournisseurId": fc, "dateCommande": jour(18), "lignes": [{"articleId": cim, "quantite": 500, "prixUnitaire": 62}]})
    l1 = d.get("/negoce/achats/" + a1["id"])["lignes"][0]["id"]
    d.post(f"/negoce/achats/{a1['id']}/receptions", {"date": jour(14), "lignes": [{"ligneId": l1, "quantite": 300}]})
    d.post(f"/negoce/achats/{a1['id']}/factures", {"numero": "CO-2026-0871", "date": jour(14), "montantTtc": round(300 * 62 * 1.2, 2)})
    d.post(f"/negoce/achats/{a1['id']}/paiements", {"date": jour(6), "montant": 10000, "mode": "cheque", "reference": "CHQ 5520114"})
    a2 = d.post("/negoce/achats", {"entite": "BBR", "fournisseurId": fg, "dateCommande": jour(12), "lignes": [{"articleId": gra, "quantite": 60, "prixUnitaire": 118}]})
    l2 = d.get("/negoce/achats/" + a2["id"])["lignes"][0]["id"]
    d.post(f"/negoce/achats/{a2['id']}/receptions", {"date": jour(9), "lignes": [{"ligneId": l2, "quantite": 60}]})
    d.post(f"/negoce/achats/{a2['id']}/factures", {"numero": "CC-2026-221", "date": jour(9), "montantTtc": round(60 * 118 * 1.2, 2)})
    d.post(f"/negoce/achats/{a2['id']}/paiements", {"date": jour(3), "montant": round(60 * 118 * 1.2, 2), "mode": "virement", "reference": "VIR-CC-221"})
    dire(f"  12 articles à prix par entité, stock initial APT et BBR, 2 groupes de clients, ventes {v['numero']} (BBR) et {v2['numero']} (APT, avoir {av['numero']}),"
         f" achats {a1['numero']} (reçu en partie) et {a2['numero']} (reçu, payé)")


# --------------------------------------------------------------------------- ventes entre sociétés (lot 2)

def cessions(demo):
    """BECOMAR vend à AFRICA PT : bon de livraison et facture de cession ; la commande d'achat d'Africa PT naît seule, Africa PT en paie une partie."""
    d = demo.dir
    apt = next((p for p in d.get("/partenaires?q=AFRICA&pageSize=20")["items"] if p.get("entiteGroupe") == "APT"), None)
    if apt is None: dire("  pas de fiche « société du groupe » AFRICA PT"); return
    if d.get(f"/negoce/livraisons?entite=BBR&clientId={apt['id']}"):
        dire("  déjà présentes"); return
    hou = articles_par_code(d)["HOU-16"]["id"]
    if next(a for a in d.get("/negoce/stock?entite=BBR")["articles"] if a["id"] == hou)["stock"] < 300:
        mouvement(d, hou, "BBR", "production", 1500, "Production de l'usine de Berrechid (démo)", 6.5, 40)
    cmd = d.post("/negoce/commandes", {"entite": "BBR", "clientId": apt["id"], "dateDocument": jour(9), "notes": "Hourdis pour le stock d'Africa PT (démo)",
                                       "lignes": [{"articleId": hou, "quantite": 300, "prixUnitaire": 9.5}]})
    lid = d.get("/negoce/commandes/" + cmd["id"])["lignes"][0]["id"]
    bl = d.post("/negoce/livraisons", {"commandeId": cmd["id"], "dateDocument": jour(8), "lignes": [{"ligneId": lid, "quantite": 200}]})
    d.post(f"/negoce/livraisons/{bl['id']}/signer")
    fa = d.post("/negoce/factures", {"commandeId": cmd["id"], "dateDocument": jour(7), "lignes": [{"ligneId": lid, "quantite": 200}]})
    d.post(f"/negoce/factures/{fa['id']}/signer")
    achat = d.get("/negoce/factures/" + fa["id"]).get("cession") or {}
    if achat.get("commandeAchatId"):
        d.post(f"/negoce/achats/{achat['commandeAchatId']}/paiements", {"date": jour(3), "montant": 1000, "mode": "virement", "reference": "VIR-GROUPE-01"})
    dire(f"  commande {cmd['numero']}, BL de cession {bl['numero']}, facture de cession {fa['numero']}, achat Africa PT {achat.get('commandeAchatNumero', '?')} payé en partie")


# --------------------------------------------------------------------------- production de l'usine (lot 3)

# (ligne, code article, jours d'ancienneté, quantité bonne, rebut)
DECLARATIONS = [("Ligne hourdis 1", "HOU-16", a, q, r) for a, q, r in ((30, 960, 40), (29, 1010, 25), (28, 940, 60), (24, 990, 30), (23, 1020, 18))] + [
    ("Ligne bordures et pavés", "BOR-T2", 26, 380, 12), ("Ligne bordures et pavés", "BOR-T2", 25, 400, 9), ("Ligne bordures et pavés", "PAV-8", 22, 310, 14),
    ("Banc de dalles alvéolées", "DAL-20", 28, 520, 8), ("Banc de dalles alvéolées", "DAL-20", 27, 540, 6), ("Banc de dalles alvéolées", "DAL-20", 26, 500, 11),
    ("Atelier caissons EPS", "PRT-EPS", 27, 600, 10), ("Atelier caissons EPS", "PRT-EPS", 24, 560, 7),
    ("Atelier charpente", "CHB-PP", 26, 130, 2), ("Atelier charpente", "CHB-PP", 25, 120, 3)]


def production(demo):
    """Lignes de production, déclarations sur plusieurs jours (quantité bonne et rebut), essais du laboratoire (dont un non conforme), une déclaration annulée."""
    rp, rq = demo.de(demo.qui("responsable_production")), demo.de(demo.qui("responsable_qualite"))
    lignes = {l["nom"]: l["id"] for l in rp.get("/negoce/production/lignes")}
    if "Banc de dalles alvéolées" in lignes:
        dire("  déjà présente"); return
    for nom in dict.fromkeys(x[0] for x in DECLARATIONS):
        if nom not in lignes: rp.post("/negoce/production/lignes", {"nom": nom})
    lignes = {l["nom"]: l["id"] for l in rp.get("/negoce/production/lignes")}
    arts = articles_par_code(rp)
    types = {t["nom"]: t for t in rq.get("/negoce/production/types-essais")}
    T = lambda debut: next(t for n, t in types.items() if n.startswith(debut))
    lots, nc = [], None
    for ligne, code, age, bonne, rebut in DECLARATIONS:
        x = rp.post("/negoce/production/declarations", {"date": jour(age), "ligneId": lignes[ligne], "articleId": arts[code]["id"], "quantiteBonne": bonne, "quantiteRebut": rebut,
                                                         "notes": None})
        lots.append((x["id"], code, age))
    # Essais : compression à 7 jours et aspect sur chaque lot ; compression à 28 jours sur les plus anciens ; un lot de bordures non conforme.
    for k, (lid, code, age) in enumerate(lots):
        P = lambda corps: rq.post(f"/negoce/production/declarations/{lid}/essais", corps)
        if code == "BOR-T2" and nc is None:
            P({"typeEssaiId": T("Compression sur éprouvette à 7")["id"], "date": jour(age - 7), "valeur": 21.4, "notes": "Résistance insuffisante : lot bloqué, contre-essai demandé."})
            nc = lid; continue
        P({"typeEssaiId": T("Compression sur éprouvette à 7")["id"], "date": jour(age - 7), "valeur": round(27.5 + (k % 5) * 1.1, 1)})
        P({"typeEssaiId": T("Aspect")["id"], "date": jour(age), "conforme": True, "notes": "Aucune fissure ni épaufrure."})
        if age - 28 >= 0: P({"typeEssaiId": T("Compression sur éprouvette à 28")["id"], "date": jour(age - 28), "valeur": round(37 + (k % 3) * 1.4, 1)})
        if code == "HOU-16" and k % 2 == 0: P({"typeEssaiId": T("Charge de rupture")["id"], "date": jour(max(age - 28, 0)), "valeur": 2.9})
    # Une déclaration saisie par erreur, puis annulée (aucun essai saisi dessus).
    err = rp.post("/negoce/production/declarations", {"date": jour(21), "ligneId": lignes["Ligne hourdis 1"], "articleId": arts["HOU-16"]["id"], "quantiteBonne": 9600, "quantiteRebut": 0})
    rp.post(f"/negoce/production/declarations/{err['id']}/annuler", {"motif": "Erreur de saisie : 960 hourdis et non 9 600"})
    r = rq.get("/negoce/production/rebut")
    dire(f"  {len(lignes)} lignes, {len(lots) + 1} déclarations (une annulée), essais sur chaque lot dont un non conforme, taux de rebut annuel {r.get('tauxAnnuel')} %")


# --------------------------------------------------------------------------- projets des autres activités (lot 4)

ACTIVITES = [
    dict(cle="alveolees", libelle="Plateforme logistique Sahel, dalles alvéolées", activite="dalles_alveolees", entite="BBR", client=10, ville="Berrechid",
         adresse="Zone industrielle Sahel, lot 52", article="DAL-20", type="dallage", description="Entrepôt R+1, planchers en dalles alvéolées de 20 cm.",
         zones=[("A", 0, 420.0, "Plancher haut RDC", 385), ("A", 1, 400.0, "Plancher haut R+1", 385), ("A", 2, 35.0, "Local technique en toiture", 0)],
         avancement="fabrication"),
    dict(cle="reticule", libelle="Immeuble de bureaux Les Orangers, plancher réticulé", activite="plancher_reticule", entite="APT", client=11, ville="Rabat",
         adresse="Avenue Annakhil, Hay Riad", article="PRT-EPS", type="immeuble", description="Bureaux R+2, planchers réticulés sur caissons EPS, portées de 9 m.",
         zones=[("B", 1, 520.0, "Plancher haut RDC", 345), ("B", 2, 480.0, "Plancher haut R+1", 345)], avancement="livre"),
    dict(cle="charpente", libelle="Hangar de stockage Al Baraka, charpente béton", activite="charpente_beton", entite="BBR", client=12, ville="Had Soualem",
         adresse="Douar Ouled Ali, route de Had Soualem", article="CHB-PP", type="immeuble", description="Hangar agricole de 1 200 m², portiques en poutres préfabriquées.",
         zones=[("H", 0, 125.0, "Portiques 1 à 6", 940), ("H", 0, 115.0, "Portiques 7 à 12", 940)], avancement="pose"),
]


def trouver_projet(demo, libelle):
    r = demo.dir.get("/projets?pageSize=5&q=" + urllib.request.quote(libelle))
    return next((p for p in r["items"] if p["libelle"] == libelle), None)


def suivi(demo, pid, qui=None):
    return (qui or demo.dir).get(f"/projets/{pid}/suivi-activite")


def faire_etapes(demo, pid, k, en_charge=None, arret=("fabrication", "livraison", "pose"), nombre=99):
    """Fait les étapes simples de la zone k, dans l'ordre, par une personne d'une fonction prévue (ou l'ingénieur en charge d'un service),
    en déposant le document exigé ; s'arrête à la première étape d'une nature d'arrêt ou après `nombre` étapes."""
    for _ in range(nombre):
        s = suivi(demo, pid)
        z = s["zones"][k]
        cur = next((e for e in z["etapes"] if e.get("courante")), None)
        if cur is None: return
        de = next(e for e in s["etapes"] if e["id"] == cur["etapeId"])
        if de["nature"] in arret: return
        login = en_charge or demo.qui(de["fonctions"][0])
        if de.get("documentExige") and not cur.get("documents"):
            nom = de["documentExige"].lower().replace(" ", "-").replace("'", "")
            demo.de(login).fichier("etape_zone", cur["etapeZoneId"], f"{nom}-{z['reference']}.pdf", pdf(f"{de['documentExige']} {z['reference']}"), "application/pdf")
        demo.de(login).post(f"/projets/{pid}/suivi-activite/{cur['etapeZoneId']}/faire", {"remarque": None})


def devis_prix_libre(demo, pid, lignes, remise=None):
    """Devis à prix libre (une ligne par zone) mené jusqu'à la validation : relu, envoyé, signé, validé.
    lignes : prix ou (unité, quantité, prix) ; remise : (type, valeur, motif)."""
    adm, cp, sig = demo.de(demo.qui("ingenieur_chef")), demo.de(demo.qui("chef_projet")), demo.de(demo.qui("responsable_administratif"))
    dv = adm.post("/devis", {"projetId": pid})
    corps = {"dateDevis": dv["dateDevis"], "dureeValidite": dv["dureeValidite"], "ingenieurId": dv.get("ingenieurId") or demo.users.get(demo.qui("ingenieur_chef")),
             "remiseM2": 0, "remiseMotif": None, "echeances": dv["echeances"], "modalitesContrat": dv["modalitesContrat"], "lignes": []}
    for l, x in zip(dv["lignes"], lignes):
        unite, quantite, prix = x if isinstance(x, tuple) else ("m2", None, x)
        corps["lignes"].append({"id": l["id"], "surface": l["surface"], "ratioActif": 0, "ratioPassif": 0, "systemes": [], "unite": unite, "quantite": quantite, "prixM2": prix})
    if remise:
        t, v, motif = remise
        corps.update({"remiseType": t, "remiseValeur": v, "remiseMotif": motif})
    adm.put(f"/devis/{dv['id']}", corps)
    cp.post(f"/devis/{dv['id']}/relecture", {"valide": True})
    adm.post(f"/devis/{dv['id']}/envoyer")
    sig.post(f"/devis/{dv['id']}/signer", {"motDePasse": MDP})
    cp.post(f"/devis/{dv['id']}/valider")
    return demo.dir.get(f"/devis/{dv['id']}")


def contrat_signe(demo, pid, devis_id, age):
    ra = demo.de(demo.qui("responsable_administratif"))
    c = ra.post(f"/projets/{pid}/contrats", {"devisId": devis_id, "dateContrat": jour(age), "lieu": "Casablanca"})
    ra.post(f"/contrats/{c['id']}/signer", {"motDePasse": MDP})
    ra.post(f"/contrats/{c['id']}/statut", {"statut": "envoye"})
    return c


def fabriquer(demo, pid, k, article_id, part=1.0):
    """Étape « fabrication » d'une zone : quantité prévue (la surface), puis lots conformes rattachés, en tout (part=1) ou en partie."""
    rp = demo.de(demo.qui("responsable_production"))
    s = suivi(demo, pid, rp)
    z = s["zones"][k]
    besoin = z["surface"]
    rp.put(f"/projets/{pid}/suivi-activite/zones/{z['dalleId']}/besoins", {"articleId": article_id, "quantite": besoin})
    reste = round(besoin * part, 2)
    for lot in rp.get(f"/projets/{pid}/suivi-activite/lots-disponibles"):
        if reste <= 0: break
        if lot.get("articleId") not in (None, article_id) or lot["disponible"] <= 0: continue
        q = min(reste, lot["disponible"])
        rp.post(f"/projets/{pid}/suivi-activite/zones/{z['dalleId']}/lots", {"lotId": lot["id"], "quantite": q})
        reste = round(reste - q, 2)


def activites(demo):
    """Un projet par activité sur plan : zones, devis à prix libre (une ligne à 0 DH), fabrication par lots, livraison avec cession, pose, contrat et facture."""
    d = demo.dir
    arts = articles_par_code(d)
    # Chaque activité est liée à l'article produit qui la fabrique.
    v = d.get("/parametres/activites")
    liens = {a["activite"]: arts[a["article"]]["id"] for a in ACTIVITES if a["article"] in arts}
    if any(not a.get("articleIds") and a["code"] in liens for a in v["activites"]):
        # Toute la fiche de chaque activité est renvoyée (case « Prestation de service » comprise) : seuls les articles changent.
        d.put("/parametres/activites", {"activites": [dict(a, articleIds=sorted(set((a.get("articleIds") or []) + ([liens[a["code"]]] if a["code"] in liens else []))))
                                                      for a in v["activites"]]})
    for a in ACTIVITES:
        if trouver_projet(demo, a["libelle"]):
            dire(f"  {a['libelle']} : déjà présent"); continue
        cp = demo.de(demo.qui("chef_projet"))
        p = cp.post("/projets", {"libelle": a["libelle"], "clientId": demo.client(a["client"]), "entite": a["entite"], "typeConstruction": a["type"], "activite": a["activite"],
                                 "description": a["description"], "adresse": a["adresse"], "ville": a["ville"], "dateCreation": jour(45), "commercialId": demo.users.get("rim.sqalli")})
        for bloc, niveau, surface, detail, _ in a["zones"]:
            cp.post(f"/projets/{p['id']}/dalles", {"bloc": bloc, "immeuble": None, "niveau": niveau, "detail": detail, "surface": surface})
        cp.post(f"/projets/{p['id']}/equipe", {"fonction": "ingenieur", "userId": demo.users[demo.qui("ingenieur_chef")]})
        cp.put(f"/projets/{p['id']}/partenaires/bct", {"partenaireId": demo.part["bct"][0]})
        dv = devis_prix_libre(demo, p["id"], [z[4] for z in a["zones"]])
        aid = arts[a["article"]]["id"]
        n = len(a["zones"])
        etat = []
        if a["avancement"] == "fabrication":
            # Zone 1 fabriquée (lots rattachés en totalité), zone 2 en cours de fabrication, zone 3 aux plans d'exécution.
            faire_etapes(demo, p["id"], 0); fabriquer(demo, p["id"], 0, aid)
            faire_etapes(demo, p["id"], 1); fabriquer(demo, p["id"], 1, aid, part=0.5)
            faire_etapes(demo, p["id"], 2, nombre=2)
        else:
            contrat_signe(demo, p["id"], dv["id"], 30)
            for k in range(n): faire_etapes(demo, p["id"], k); fabriquer(demo, p["id"], k, aid)
            # Livraison : sortie du stock BECOMAR ; projet Africa PT : cession automatique au prix de vente BECOMAR.
            ra = demo.de(demo.qui("responsable_administratif"))
            bl = ra.post("/livraisons", {"projetId": p["id"], "dateLivraison": jour(12), "dalleIds": [z["dalleId"] for z in suivi(demo, p["id"])["zones"]]})
            ra.post(f"/livraisons/{bl['id']}/signer", {"motDePasse": MDP})
            etat.append(f"BL {bl['numero']}")
            if a["avancement"] == "pose":
                chef = demo.qui("chef_chantier")
                d.post(f"/chantier/projets/{p['id']}/chefs", {"userId": demo.users[chef]})
                cc = demo.de(chef)
                for z in [x for x in cc.get("/chantier/zones") if p["id"] in (x.get("projetId"), x.get("id")) or x.get("projetCode") == p["code"]]:
                    cc.fichier("etape_zone", z["pose"]["etapeZoneId"], f"pv-fin-de-pose-{z['reference']}.pdf", pdf(f"Proces-verbal de fin de pose {z['reference']}"), "application/pdf")
                    cc.post(f"/chantier/zones/{z['dalleId']}/poser", {"remarque": "Pose conforme, réserves levées."})
                etat.append("posé")
            f = ra.post("/factures", {"projetId": p["id"], "type": "livraison", "bonIds": [bl["id"]], "dateFacture": jour(10), "echeance": jour(-20), "modeReglement": "virement"})
            ra.post(f"/factures/{f['id']}/signer", {"motDePasse": MDP})
            etat.append(f"facture {f['numero']}")
            if a["avancement"] == "pose":
                demo.regler({"projetId": p["id"], "id": f["id"], "totalTTC": f["totalTTC"]}, round(f["totalTTC"] * 0.5, 2), "virement", 4)
        s = suivi(demo, p["id"])
        dire(f"  {p['code']}  {a['libelle']} ({a['entite']}) : devis {dv['numero']} {dh(dv['totalTTC'])} TTC ; zones "
             + ", ".join(f"{z['reference']} {z.get('courante') or 'terminée'}" for z in s["zones"]) + (" ; " + ", ".join(etat) if etat else ""))


# --------------------------------------------------------------------------- projets de service (lot 5)

SERVICES = [
    dict(libelle="Renforcement du parking, Résidence Al Andalous", activite="renforcement", client=13, ville="Casablanca", adresse="Boulevard Ghandi, résidence Al Andalous",
         description="Renforcement par fibres de carbone des poutres et poteaux du parking en sous-sol.", partenaire=0,
         zones=[("P", -1, 120.0, "Poutres du sous-sol", ("m2", None, 1450)), ("P", -1, 80.0, "Poteaux du sous-sol", ("ml", 36, 1800)),
                ("P", -1, 200.0, "Installation et repli de chantier", ("forfait", 1, 18000))],
         remise=("pourcentage", 10, "Contrat cadre avec le syndic"), avancement="facture", dates=[-5, -3, -1]),
    dict(libelle="Réparation des fissures, réservoir de Settat", activite="reparation", client=14, ville="Settat", adresse="Route de Casablanca, km 3",
         description="Injection des fissures et reprise des bétons dégradés de la cuve.", partenaire=0,
         zones=[("R", 0, 60.0, "Parois intérieures de la cuve", ("m2", None, 950)), ("R", 0, 85.0, "Injection de résine", ("ml", 85, 420)),
                ("R", 1, 40.0, "Reprise de la coupole", ("u", 6, 3500))],
         remise=("montant", 2500, "Geste commercial sur la coupole"), avancement="en_cours", dates=[6, 9, 14]),
    dict(libelle="Inspection structurelle, Hôtel Palmeraie", activite="inspection", client=15, ville="Ouarzazate", adresse="Avenue Mohammed V, quartier Tabounte",
         description="Diagnostic visuel et sondages avant extension de deux niveaux.", partenaire=1,
         zones=[("I", 0, 2400.0, "Bâtiment principal", ("forfait", 1, 24000)), ("I", 0, 600.0, "Annexe et piscine", ("h", 16, 650))],
         remise=None, avancement="visite", dates=[-2, 3]),
]


def services(demo):
    """Un projet par service : ingénieur en charge, techniciens, sous-traitant, dates prévues, devis par unité avec remise, étapes, bon d'intervention signé et facturé."""
    d = demo.dir
    cp = demo.de(demo.qui("chef_projet"))
    ing = demo.qui("ingenieur")
    for sv in SERVICES:
        if trouver_projet(demo, sv["libelle"]):
            dire(f"  {sv['libelle']} : déjà présent"); continue
        p = cp.post("/projets", {"libelle": sv["libelle"], "clientId": demo.client(sv["client"]), "entite": "BBR", "typeConstruction": "immeuble", "activite": sv["activite"],
                                 "description": sv["description"], "adresse": sv["adresse"], "ville": sv["ville"], "dateCreation": jour(25), "commercialId": demo.users.get("technico.commercial")})
        for bloc, niveau, surface, detail, _ in sv["zones"]:
            cp.post(f"/projets/{p['id']}/dalles", {"bloc": bloc, "immeuble": None, "niveau": niveau, "detail": detail, "surface": surface})
        cp.post(f"/projets/{p['id']}/equipe", {"fonction": "ingenieur", "userId": demo.users[ing]})
        for t in [demo.qui("technicien"), "soufiane.kabbaj"][: 2 if sv["avancement"] != "visite" else 1]:
            if t in demo.users: cp.post(f"/projets/{p['id']}/equipe", {"fonction": "technicien", "userId": demo.users[t]})
        cp.put(f"/projets/{p['id']}/partenaires/sous_traitant", {"partenaireId": demo.part["sous_traitant"][sv["partenaire"]]})
        s = suivi(demo, p["id"])
        for z, ecart in zip(s["zones"], sv["dates"]):
            cp.put(f"/projets/{p['id']}/suivi-activite/zones/{z['dalleId']}/date", {"date": jour(-ecart)})
        dv = devis_prix_libre(demo, p["id"], [z[4] for z in sv["zones"]], sv["remise"])
        etat = []
        en_charge = ing
        if sv["avancement"] == "facture":
            for k in range(len(s["zones"])): faire_etapes(demo, p["id"], k, en_charge=en_charge)
            ra = demo.de(demo.qui("responsable_administratif"))
            bi = ra.post("/interventions/bons", {"projetId": p["id"], "dateLivraison": jour(1), "dalleIds": [z["dalleId"] for z in s["zones"]]})
            ra.post(f"/livraisons/{bi['id']}/signer", {"motDePasse": MDP})
            f = ra.post("/factures", {"projetId": p["id"], "type": "livraison", "bonIds": [bi["id"]], "dateFacture": jour(0), "echeance": jour(-30), "modeReglement": "virement"})
            ra.post(f"/factures/{f['id']}/signer", {"motDePasse": MDP})
            etat.append(f"BI {bi['numero']} signé, facture {f['numero']}")
        elif sv["avancement"] == "en_cours":
            faire_etapes(demo, p["id"], 0, en_charge=en_charge, nombre=2)
            faire_etapes(demo, p["id"], 1, en_charge=en_charge, nombre=1)
        else:
            faire_etapes(demo, p["id"], 0, en_charge=en_charge, nombre=1)
        s = suivi(demo, p["id"])
        dire(f"  {p['code']}  {sv['libelle']} : devis {dv['numero']} {dh(dv['totalTTC'])} TTC"
             + (f" (remise {sv['remise'][0]} {sv['remise'][1]})" if sv["remise"] else "") + " ; zones "
             + ", ".join(f"{z['reference']} {z.get('courante') or 'terminée'}" for z in s["zones"]) + (" ; " + ", ".join(etat) if etat else ""))


# --------------------------------------------------------------------------- pré-exécution et compte limité

def pre_execution(demo):
    """Pré-exécution d'un projet de post-tension au devis validé : chiffrage refait sur les plans d'étude, puis validé."""
    p = trouver_projet(demo, "Résidence Al Massira")
    if p is None: dire("  projet Résidence Al Massira absent"); return
    ic = demo.de(demo.qui("ingenieur_chef"))
    base = f"/pre-execution/projet/{p['id']}"
    if ic.get(base).get("existe"): dire("  déjà présente"); return
    pe = ic.post(base)
    lignes = [{"id": l["dalleId"], "surface": l["surface"], "ratioActif": round(3.9 + 0.15 * k, 2), "ratioPassif": round(8 + 0.4 * k, 2),
               "systemes": [{"torons": 4, "ancrages": 2 * (22 + 2 * k), "gaine": round(l["surface"] * 0.92, 1)}, {"torons": 7, "ancrages": 18, "gaine": round(l["surface"] * 0.3, 1)}]}
              for k, l in enumerate(pe["lignes"])]
    pe = ic.put(base, {"lignes": lignes})
    ic.post(base + "/valider")
    dire(f"  {p['code']} : pré-exécution validée, {len(lignes)} dalles, {dh(pe.get('totalHT') or 0)} HT")


def compte_limite(demo):
    """Le compte admin.becomar est limité à BECOMAR : contrôle rapide de ce qu'il voit."""
    if "admin.becomar" not in demo.users: dire("  compte admin.becomar absent"); return
    s = demo.de("admin.becomar")
    vus = s.get("/projets?pageSize=100")
    entites = sorted({x["entite"] for x in vus["items"]})
    dire(f"  admin.becomar : {vus['total']} projets visibles, société(s) {', '.join(entites) or 'aucune'}")


# --------------------------------------------------------------------------- activité commerciale (lot 17)

# Fonctions d'origine : niveau minimal attendu sur quelques droits commerciaux (1 consultation, 2 modification, 3 suppression).
# Le script s'arrête si une fonction n'a pas ses droits (base mise à jour sans le catalogue commercial, fonction réglée à la main).
DROITS_COMMERCIAUX = {
    "technico_commercial": {"com_prospects": 2, "com_tiers": 2, "com_affaires": 2, "com_carnet": 2, "com_reclamations": 2},
    "directeur_commercial": {"com_prospects": 3, "com_portefeuille": 1, "com_affaires": 3, "com_objectifs": 2, "com_ca": 2, "com_parametres": 2, "com_plafond_avis": 1},
    "manager_commercial": {"com_prospects": 3, "com_ouverture_validation": 1, "com_ca": 1, "com_affaires": 3},
    "secretariat_commercial": {"com_prospects": 2, "com_import_prospects": 1, "com_reclamations": 2},
    "comptabilite_client": {"com_ouverture_saisie": 1, "com_recouvrement": 1, "com_impayes_suivi": 1},
    "responsable_administratif": {"com_ouverture_revue": 1, "com_recouvrement": 1, "com_tableau": 1},
    "responsable_qualite": {"com_reclamations_qualite": 1},
    "responsable_logistique": {"com_carnet": 2},
    "chef_projet": {"com_tableau": 1, "com_parametres": 2},
    "administrateur": {"com_tableau": 1, "com_tiers": 1},
}

# Comptes nommés du module commercial : (prénom, nom, fonction, société à laquelle le compte est limité).
COMPTES_COMMERCIAUX = [
    ("Nabil", "Fassi", "directeur_commercial", None), ("Hind", "Alami", "manager_commercial", None),
    ("Omar", "Bennani", "technico_commercial", "BBR"), ("Karim", "Lahlou", "technico_commercial", "BBR"), ("Salma", "Rami", "technico_commercial", "APT"),
    ("Khadija", "Senhaji", "comptabilite_client", None), ("Meryem", "Bouzid", "secretariat_commercial", "BBR"),
]

REGIONS_COMMERCIALES = ["Casablanca-Settat", "Rabat-Kénitra", "Tanger-Tétouan", "Fès-Meknès", "Marrakech-Safi", "Souss et Sud"]
VILLES_REGION = {"Casablanca": 0, "Bouskoura": 0, "Dar Bouazza": 0, "Tit Mellil": 0, "Berrechid": 0, "Settat": 0, "Had Soualem": 0,
                 "Rabat": 1, "Tanger": 2, "Fès": 3, "Marrakech": 4, "Agadir": 5, "Ouarzazate": 5}

# Équipe commerciale : login -> (région, initiales, présent dans les statistiques).
EQUIPE = {"nabil.fassi": (0, "NF", False), "hind.alami": (1, "HA", False), "omar.bennani": (0, "OB", True), "karim.lahlou": (3, "KL", True),
          "salma.rami": (2, "SR", True), "rim.sqalli": (4, "RS", True), "technico.commercial": (5, "TC", True)}

CONCURRENTS = [("Prefa Atlas Industries", "Casablanca"), ("Béton Précontraint du Nord", "Tanger"), ("Structures Maghreb Dalles", "Rabat"), ("PostTension Services", "Marrakech")]

# Valeurs ajoutées aux listes de départ (liste, libellé) et service de réclamation ajouté (libellé, fonctions).
VALEURS_LISTES = [("source", "Réseau professionnel"), ("segment", "Promoteur hôtelier"), ("produit", "Dalle précontrainte sur mesure"),
                  ("motif_perte", "Projet reporté par le client"), ("nature_service", "Écart de planning sur chantier")]
SERVICE_AJOUTE = ("Direction commerciale", ["directeur_commercial", "manager_commercial"])

# Prospects : (nom, source, segment, ville, contact, fonction, téléphone, courriel, produits, statut, créateur, société, ICE).
# Le créateur est un compte : un technico-commercial se garde ce qu'il saisit, le secrétariat laisse « à affecter ».
PROSPECTS = [
    ("Bati Nord Promotion SARL", "terrain", "promoteur", "Tanger", "Hamid Alaoui", "Gérant", "0661 41 22 08", "h.alaoui@batinord.example", ["post_tension", "dab"], "qualifie", "omar.bennani", "BBR", None),
    ("Domaine des Palmiers SA", "salon", "promoteur", "Marrakech", "Sofia Benkirane", "Directrice des travaux", "0662 18 90 31", "s.benkirane@domaine-palmiers.example", ["post_tension"], "a_qualifier", "salma.rami", "APT", None),
    ("Centrale du Béton Chaouia", "appel_entrant", "bpe", "Settat", "Mustapha Zaki", "Directeur d'exploitation", "0523 40 87 12", "contact@centrale-chaouia.example", ["poutrelles", "hourdis"], "nouveau", "karim.lahlou", "BBR", None),
    ("Cabinet d'architecture Amrani", "prescripteur", "autres", "Rabat", "Zineb Amrani", "Architecte", "0537 70 12 45", "z.amrani@cabinet-amrani.example", ["post_tension"], "qualifie", "salma.rami", "APT", None),
    ("Résidence Les Cèdres Immobilier", "recommandation", "promoteur", "Fès", "Karim Sebti", "Gérant", "0661 90 15 37", "k.sebti@lescedres.example", ["reticule_cassettones"], "a_qualifier", "karim.lahlou", "BBR", None),
    ("Hôtellerie du Souss SARL", "appel_offres", "promoteur", "Agadir", "Aicha Boutaleb", "Maître d'ouvrage délégué", "0528 22 41 60", "a.boutaleb@hotellerie-souss.example", ["post_tension", "dab"], "qualifie", "rim.sqalli", "APT", None),
    ("Négoce Matériaux Doukkala", "terrain", "negociant", "El Jadida", "Redouane Fennich", "Gérant", "0523 34 70 21", None, ["agglos", "bordures", "paves"], "nouveau", "omar.bennani", "BBR", None),
    ("Lotissement Al Wifaq", "site_web", "promoteur", "Dar Bouazza", "Salah Bennis", "Gérant", "0662 73 05 84", "contact@alwifaq.example", ["poutrelles", "hourdis"], "nouveau", "technico.commercial", "APT", None),
    ("Préfabrication Moderne du Gharb", "salon", "prefabricant", "Kénitra", "Nadia Lamrini", "Responsable achats", "0537 37 62 18", "n.lamrini@prefa-gharb.example", ["dab", "pp"], "a_qualifier", "karim.lahlou", "BBR", None),
    ("Ferme Solaire Atlas Invest", "prescripteur", "autres", "Ouarzazate", "Hassan Ouchen", "Directeur technique", "0524 88 30 45", "h.ouchen@fermesolaire.example", ["post_tension"], "abandonne", "rim.sqalli", "APT", None),
    ("Coopérative Immobilière Annakhil", "recommandation", "promoteur", "Rabat", "Latifa Ghazi", "Présidente", "0661 28 40 93", "l.ghazi@annakhil.example", ["poutrelles", "hourdis", "poteaux"], "a_qualifier", "hind.alami", "BBR", None),
    ("Maison Zahra Construction", "appel_entrant", "particulier", "Casablanca", "Mme Zahra Tounsi", "Particulier", "0662 55 19 70", "zahra.tounsi@courriel.example", ["poutrelles"], "nouveau", "omar.bennani", "BBR", None),
    ("Technopark Industrie SA", "appel_offres", "btp", "Casablanca", "Amine Cherkaoui", "Directeur projets", "0522 77 31 09", "a.cherkaoui@technopark-industrie.example", ["post_tension", "reticule_blocs_polystyrene"], "qualifie", "nabil.fassi", "APT", None),
    ("Sud Aménagement Foncier", "terrain", "promoteur", "Laâyoune", "Brahim Ouali", "Gérant", "0528 99 02 14", "b.ouali@sud-amenagement.example", ["agglos", "paves"], "nouveau", "salma.rami", "APT", None),
    ("Dalles et Sols de l'Oriental", "salon", "btp", "Oujda", "Samira El Idrissi", "Responsable commerciale", "0536 70 55 28", "s.elidrissi@dalles-oriental.example", ["dab", "pts"], "a_qualifier", "karim.lahlou", "BBR", None),
]
# Prospects laissés « à affecter » par le secrétariat (compte limité à BECOMAR).
PROSPECTS_A_AFFECTER = [
    ("Entreprise Générale Kettani", "appel_entrant", "btp", "Casablanca", "Idriss Kettani", "Gérant", "0661 62 14 50", "i.kettani@eg-kettani.example", ["poutrelles", "hourdis"]),
    ("Résidence Océan Bleu", "site_web", "promoteur", "Casablanca", "Meriem Slaoui", "Directrice", "0662 40 18 73", "m.slaoui@ocean-bleu.example", ["post_tension"]),
    ("Atelier Béton Berrada", "terrain", "prefabricant", "Berrechid", "Taoufik Berrada", "Gérant", "0523 53 62 90", None, ["pp", "poteaux"]),
]
# Prospects dont la fiche porte l'identité légale (RC et identifiant fiscal) : nécessaire à une ouverture de compte.
PROSPECTS_CREDIT = [
    # nom, créateur, société, ICE, RC, IF, ville, étape visée (terminee, revue, validation, refusee)
    ("Nouvelle Vague Construction SARL", "omar.bennani", "BBR", "002412587000031", "412901", "40112587", "Casablanca", "terminee"),
    ("Horizon Béton Armé SARL", "salma.rami", "APT", "002874521000048", "387412", "30987412", "Marrakech", "revue"),
    ("Delta Préfa Maroc SARL", "karim.lahlou", "BBR", "001965478000052", "29874", "15874123", "Fès", "validation"),
    ("Sahara Promotion Immobilière SARL", "rim.sqalli", "APT", "003014785000067", "51236", "60247851", "Agadir", "refusee"),
]
# Fichier d'import au format de l'application salon (nom complet, société, téléphone WhatsApp, prestations, saisi par, remarque).
IMPORT_SALON = [
    ("Youssef Mernissi", "Mernissi Promotion", "0661 11 20 31", "youssef@mernissi-promotion.example", "Poutrelles, hourdis", "Salma Rami", "Veut un devis pour 400 m2 de plancher"),
    ("Imane Chraïbi", "Chraïbi Habitat", "0662 22 30 41", "imane@chraibi-habitat.example", "Post-tension", "Salma Rami", "Visite de chantier à prévoir"),
    ("Anouar Tahiri", "Tahiri Matériaux", "0663 33 40 51", "", "Agglos, bordures", "Omar Bennani", ""),
    ("Hajar Lazrak", "Lazrak Travaux Publics", "0664 44 50 61", "hajar@lazrak-tp.example", "Pavés, bordures", "Omar Bennani", "Appel d'offres commune de Mohammedia"),
    ("Mehdi Squalli", "Squalli Immobilier", "0665 55 60 71", "mehdi@squalli-immo.example", "Réticulé cassettones", "Karim Lahlou", ""),
    ("Nadia Fassi Fihri", "Fassi Fihri Bâtiment", "0666 66 70 81", "nadia@fassifihri-batiment.example", "DAB, PTS", "Karim Lahlou", "Intéressée par les dalles alvéolées"),
    ("Réda Bouazza", "Bouazza Préfabriqués", "0667 77 80 91", "", "Poutres PP, poteaux", "", "Remis au stand par un visiteur"),
    ("Souad Naciri", "", "0668 88 91 02", "souad.naciri@courriel.example", "Poutrelles", "", "Particulier : maison de 120 m2"),
    ("Tarik El Alami", "El Alami Construction", "0669 99 01 12", "t.elalami@alami-construction.example", "Hourdis", "Technico-commercial démo", ""),
    ("Kenza Berrada", "Berrada Lotissements", "0660 10 12 23", "kenza@berrada-lotissements.example", "Post-tension, DAB", "Salma Rami", "Tour de 8 étages à Rabat"),
    # Doublons volontaires : un nom déjà dans le fichier, un nom déjà prospect.
    ("Youssef Mernissi", "Mernissi Promotion", "0661 11 20 31", "youssef@mernissi-promotion.example", "Poutrelles", "Salma Rami", "Même fiche saisie deux fois au salon"),
    ("Hamid Alaoui", "Bati Nord Promotion SARL", "0661 41 22 08", "h.alaoui@batinord.example", "Post-tension", "Omar Bennani", "Déjà prospect dans PROGIX"),
]


def multipart(champs, fichier):
    """Corps multipart/form-data : champs texte et un fichier (nom du champ, nom du fichier, contenu, type)."""
    limite = "----progixdemo" + os.urandom(8).hex()
    corps = b""
    for k, v in champs.items():
        if v is None: continue
        corps += f'--{limite}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode()
    champ, nom, contenu, type_ = fichier
    corps += f'--{limite}\r\nContent-Disposition: form-data; name="{champ}"; filename="{nom}"\r\nContent-Type: {type_}\r\n\r\n'.encode() + contenu + b"\r\n"
    corps += f"--{limite}--\r\n".encode()
    return corps, f"multipart/form-data; boundary={limite}"


def verifier_droits_commerciaux(demo):
    """Chaque fonction d'origine doit avoir ses droits commerciaux : sinon le script s'arrête avec la liste de ce qui manque."""
    fonctions = {f["code"]: f.get("niveaux") or {} for f in demo.dir.get("/fonctions")["fonctions"]}
    manques = []
    for code, attendus in DROITS_COMMERCIAUX.items():
        if code not in fonctions: manques.append(f"fonction {code} absente"); continue
        for droit, niveau in attendus.items():
            if fonctions[code].get(droit, 0) < niveau: manques.append(f"{code} : {droit} niveau {fonctions[code].get(droit, 0)} au lieu de {niveau} au moins")
    if manques:
        sys.exit("Droits commerciaux manquants (base non mise à jour au catalogue 9, ou fonction réglée à la main) :\n  - " + "\n  - ".join(manques))
    dire(f"  droits commerciaux des {len(DROITS_COMMERCIAUX)} fonctions contrôlées")


def comptes_commerciaux(demo):
    avant = len(demo.users)
    for prenom, nom, role, entite in COMPTES_COMMERCIAUX: demo.creer_compte(prenom, nom, role, entite)
    demo.charger_utilisateurs()
    dire(f"  comptes nommés : {len(demo.users) - avant} ajoutés ; " + ", ".join(f"{p}.{n}".lower() + (f" ({e})" if e else "") for p, n, _, e in COMPTES_COMMERCIAUX))


def parametres_commerciaux(demo):
    dc = demo.de("directeur.commercial")
    vue = dc.get("/commercial/parametres")
    # Régions commerciales
    regions = {r["nom"]: r["id"] for r in vue["regions"]}
    for nom in REGIONS_COMMERCIALES:
        if nom not in regions: regions[nom] = dc.post("/commercial/parametres/regions", {"nom": nom})["id"]
    demo.regions_com = [regions[n] for n in REGIONS_COMMERCIALES]
    # Équipe
    membres = {m["userId"] for m in vue["equipe"]["membres"]}
    nouveaux = 0
    for login, (reg, initiales, stats) in EQUIPE.items():
        uid = demo.users.get(login)
        if uid is None: continue
        dc.put(f"/commercial/parametres/equipe/{uid}", {"regionId": demo.regions_com[reg], "initiales": initiales, "dansStatistiques": stats})
        nouveaux += uid not in membres
    # Listes : une valeur de plus par liste (les valeurs de départ sont posées par le serveur)
    ajoutees = 0
    for type_, libelle in VALEURS_LISTES:
        if not any(v["libelle"] == libelle for v in vue["listes"].get(type_, [])):
            dc.post(f"/commercial/parametres/listes/{type_}", {"libelle": libelle}); ajoutees += 1
    # Service de réclamation supplémentaire
    if not any(s["libelle"] == SERVICE_AJOUTE[0] for s in vue["services"]):
        dc.post("/commercial/parametres/services", {"libelle": SERVICE_AJOUTE[0], "fonctions": SERVICE_AJOUTE[1]}); ajoutees += 1
    # Concurrents
    connus = {c["nom"] for c in vue["concurrents"]}
    for nom, ville in CONCURRENTS:
        if nom not in connus: dc.post("/commercial/parametres/concurrents", {"nom": nom, "ville": ville}); ajoutees += 1
    dire(f"  {len(REGIONS_COMMERCIALES)} régions, équipe de {len(EQUIPE)} (dont {nouveaux} ajoutés), {len(CONCURRENTS)} concurrents, {ajoutees} valeurs de listes, services et concurrents ajoutés")


TITULAIRES = {(0, "BBR"): "omar.bennani", (0, "APT"): "technico.commercial", (1, "APT"): "salma.rami", (2, "BBR"): "omar.bennani", (3, "APT"): "salma.rami",
              (4, "BBR"): "karim.lahlou", (5, "APT"): "rim.sqalli", (6, "BBR"): "karim.lahlou", (7, "APT"): "salma.rami", (9, "APT"): "rim.sqalli"}
POOLS = {"BBR": ["omar.bennani", "karim.lahlou"], "APT": ["salma.rami", "rim.sqalli", "technico.commercial"]}


def fiche_par_nom(demo, nom):
    """Identifiant de la fiche commerciale portant ce nom (prospect ou client), ou None."""
    dc = demo.de("directeur.commercial")
    q = urllib.request.quote(nom)
    for f in dc.get(f"/commercial/prospects?q={q}&statut=tous&taille=50")["items"]:
        if f["raisonSociale"].lower() == nom.lower(): return f["id"]
    for c in dc.get(f"/commercial/clients?q={q}&taille=50")["items"]:
        if (c.get("nom") or "").lower() == nom.lower() and c.get("ficheId"): return c["ficheId"]
    return None


def fiche_client(demo, indice):
    """Fiche commerciale d'un client de démonstration (créée à la première demande)."""
    return demo.dir.post(f"/commercial/fiches/partenaire/{demo.clients[indice]}")["id"]


def portefeuille(demo):
    """Rattache les clients existants aux technico-commerciaux, société par société, avec région et conditions : balance âgée et carnet en ont besoin."""
    dc = demo.de("directeur.commercial")
    couples = dict.fromkeys(TITULAIRES)
    noms = {p: i for i, p in enumerate(demo.clients)}
    for p in demo.dir.get("/projets?pageSize=100")["items"]:
        idx = noms.get(demo.dir.get(f"/projets/{p['id']}")["clientId"])
        if idx is not None and (idx, p["entite"]) not in couples: couples[(idx, p["entite"])] = None
    rotation = {"BBR": 0, "APT": 0}
    faits = 0
    for (idx, entite), _ in sorted(couples.items(), key=lambda x: (x[0][0], x[0][1])):
        login = TITULAIRES.get((idx, entite))
        if login is None:
            login = POOLS[entite][rotation[entite] % len(POOLS[entite])]; rotation[entite] += 1
        fid = fiche_client(demo, idx)
        ville = CLIENTS[idx].get("ville")
        region = demo.regions_com[VILLES_REGION.get(ville, 0)]
        dc.post(f"/commercial/fiches/{fid}/affecter", {"entite": entite, "commercialId": demo.users[login], "date": jour(120)})
        dc.put(f"/commercial/fiches/{fid}/conditions/{entite}", {"codeTarifaire": "TAR-" + "ABC"[idx % 3], "modePaiement": ["Virement", "Chèque", "Effet"][idx % 3],
                                                                  "delaiPaiement": ["30 jours", "45 jours", "60 jours"][idx % 3], "regionId": region, "assuranceCredit": 500000 if idx in (1, 4) else None})
        faits += 1
    dire(f"  {faits} fiches clientes rattachées à un titulaire (région et conditions réglées), dont {len(TITULAIRES)} couples client et société nommés")


def creer_prospect(demo, createur, nom, source, segment, ville, contact, fonction, tel, mail, produits, entite, statut=None, identite=None, commercial=None, confirmer=False):
    s = demo.de(createur)
    corps = {"raisonSociale": nom, "source": source, "segment": segment, "ville": ville, "contactNom": contact, "contactFonction": fonction, "telephone": tel, "email": mail,
             "produitsInteret": produits, "entite": entite, "commercialId": commercial, **(identite or {})}
    if confirmer: corps["malgreDoublonsProbables"] = True
    fid = s.post("/commercial/prospects", corps)["id"]
    if statut and statut != "nouveau": s.post(f"/commercial/fiches/{fid}/statut-prospect", {"statut": statut})
    return fid


def prospects(demo):
    dc = demo.de("directeur.commercial")
    if fiche_par_nom(demo, PROSPECTS[0][0]) is not None:
        dire("  prospects déjà présents"); return
    n = 0
    for nom, source, segment, ville, contact, fonction, tel, mail, produits, statut, createur, entite, _ in PROSPECTS:
        if createur in ("nabil.fassi", "hind.alami") and createur not in demo.users: createur = "directeur.commercial"
        creer_prospect(demo, createur, nom, source, segment, ville, contact, fonction, tel, mail, produits, entite, statut); n += 1
    # À affecter : saisis par le secrétariat de BECOMAR, puis un seul affecté par la direction commerciale
    ids = []
    for nom, source, segment, ville, contact, fonction, tel, mail, produits in PROSPECTS_A_AFFECTER:
        ids.append(creer_prospect(demo, "meryem.bouzid", nom, source, segment, ville, contact, fonction, tel, mail, produits, "BBR")); n += 1
    dc.post(f"/commercial/fiches/{ids[2]}/affecter", {"entite": "BBR", "commercialId": demo.users["karim.lahlou"], "date": jour(2)})
    # Doublon par téléphone : refus confirmable, puis création confirmée (le téléphone est celui du client Logis Trans Maroc)
    tel = CLIENTS[3]["telephone"]
    try:
        creer_prospect(demo, "salma.rami", "Logistrans Tit Mellil", "recommandation", "btp", "Tit Mellil", "Omar Lahlou", "Directeur technique", tel, None, ["dab"], "APT")
        raise Erreur("le doublon par téléphone n'a pas été signalé")
    except Erreur as e:
        if "409" not in str(e): raise
        dire("  doublon par téléphone signalé : " + str(e).split("-> 409 ")[1][:100])
    logis = creer_prospect(demo, "salma.rami", "Logistrans Tit Mellil", "recommandation", "btp", "Tit Mellil", "Omar Lahlou", "Directeur technique", tel, None, ["dab"], "APT", "qualifie", confirmer=True)
    # Un ICE déjà connu bloque la création, sans contournement possible
    try:
        creer_prospect(demo, "karim.lahlou", "Marina Dev Tanger", "terrain", "promoteur", "Tanger", "Hicham Tazi", "Responsable achats", None, None, ["post_tension"], "BBR", identite={"ice": CLIENTS[1]["ice"]})
        raise Erreur("le doublon par ICE n'a pas été signalé")
    except Erreur as e:
        if "409" not in str(e): raise
        dire("  ICE déjà connu refusé : " + str(e).split("-> 409 ")[1][:100])
    marina = creer_prospect(demo, "salma.rami", "Marina Dev Tanger", "terrain", "promoteur", "Tanger", "Hicham Tazi", "Responsable achats", None, None, ["post_tension"], "APT", "qualifie")
    # Rattachements : réunion avec la fiche d'un partenaire existant, puis création d'un partenaire neuf
    r1 = demo.de("salma.rami").post(f"/commercial/fiches/{logis}/rattacher", {"partenaireId": demo.clients[3]})
    r2 = demo.de("salma.rami").post(f"/commercial/fiches/{marina}/rattacher", {"partenaireId": demo.clients[1]})
    neuf = creer_prospect(demo, "omar.bennani", "Tamesna Bâtiment SARL", "salon", "btp", "Rabat", "Anis Moutawakkil", "Gérant", "0661 30 52 17", "a.moutawakkil@tamesna-batiment.example", ["poutrelles"], "BBR", "qualifie",
                          identite={"ice": "002587412000039", "rc": "158742", "identifiantFiscal": "50124785"})
    r3 = demo.de("omar.bennani").post(f"/commercial/fiches/{neuf}/rattacher", {"type": "client_final"})
    dire(f"  {n} prospects créés ; rattachements : fiche réunie {r1['reunie']} et {r2['reunie']}, partenaire neuf {not r3['existant']}")
    # Import au format de l'application salon
    lignes = ["Nom complet;Société;Téléphone WhatsApp;Email;Prestations;Saisi par;Remarque"] + [";".join(l) for l in IMPORT_SALON]
    corps, type_c = multipart({"source": "salon", "sourceDetail": "Salon International du Bâtiment", "entite": "BBR", "confirmer": "true"},
                              ("fichier", "prospects-salon.csv", "\n".join(lignes).encode("utf-8"), "text/csv"))
    r = dc.appel("POST", "/commercial/prospects/import", brut=corps, type_contenu=type_c)
    dire(f"  import « salon » : {json.dumps({k: v for k, v in r.items() if k != 'lignes' and not isinstance(v, (list, dict))}, ensure_ascii=False)}")


def credit(demo):
    """Ouvertures de compte à chaque étape, puis demandes de plafond (accordée, en attente de la direction, en attente du directeur commercial)."""
    dc = demo.de("directeur.commercial")
    manager, ra, cc = demo.de("manager.commercial"), demo.de("responsable.administratif"), demo.de("comptabilite.client")
    if fiche_par_nom(demo, PROSPECTS_CREDIT[0][0]) is not None:
        dire("  crédit déjà joué"); return
    codes = {}
    for nom, createur, entite, ice, rc, idf, ville, etape in PROSPECTS_CREDIT:
        fid = creer_prospect(demo, createur, nom, "salon" if entite == "BBR" else "appel_offres", "promoteur", ville, "Responsable achats", "Responsable achats",
                             "0661 7" + ice[-2:] + " 4" + ice[-3:-1], f"contact@{nom.split()[0].lower()}.example", ["post_tension"], entite, "qualifie",
                             identite={"ice": ice, "rc": rc, "identifiantFiscal": idf})
        o = demo.de(createur).post("/commercial/ouvertures", {"ficheId": fid, "entite": entite, "commentaire": "Ouverture demandée après visite de chantier."})
        oid = o["id"]
        if etape == "refusee":
            manager.post(f"/commercial/ouvertures/{oid}/traiter", {"decision": "refuser", "commentaire": "Garanties insuffisantes : demandez un chèque de caution."})
        elif etape in ("revue", "terminee"):
            manager.post(f"/commercial/ouvertures/{oid}/traiter", {"decision": "valider", "commentaire": "Dossier complet."})
            if etape == "terminee":
                ra.post(f"/commercial/ouvertures/{oid}/traiter", {"decision": "valider", "commentaire": "Revue des ressources faite."})
                code = "BBR-C0042"
                cc.post(f"/commercial/ouvertures/{oid}/traiter", {"decision": "valider", "code": code})
                codes[nom] = code
        dire(f"  ouverture {etape} : {nom} ({entite})")
    # Plafonds
    def plafond(login, fid, entite, montant, garantie, motif, decision=None):
        pid = demo.de(login).post("/commercial/plafonds", {"ficheId": fid, "entite": entite, "montantDemande": montant, "modaliteDemandee": "Paiement à 60 jours fin de mois",
                                                           "garantie": garantie, "garantieDetail": None if garantie == "aucune" else "Garantie fournie par le client", "motif": motif})["id"]
        if decision in ("avis", "accorde"):
            dc.post(f"/commercial/plafonds/{pid}/avis", {"decision": "favorable", "avis": "Client sérieux, paiements réguliers."})
        if decision == "accorde":
            demo.dir.post(f"/commercial/plafonds/{pid}/decision", {"decision": "accorder", "montantAccorde": montant, "modaliteAccordee": "Paiement à 60 jours fin de mois", "conditions": "Revue annuelle du plafond."})
        return pid
    nouvelle = fiche_par_nom(demo, PROSPECTS_CREDIT[0][0])
    plafond("omar.bennani", nouvelle, "BBR", 500000, "caution_bancaire", "Premier marché de 40 logements.", "accorde")
    plafond("technico.commercial", fiche_client(demo, 0), "APT", 5000, "aucune", "Fournitures ponctuelles de négoce.", "accorde")
    plafond("omar.bennani", fiche_client(demo, 0), "BBR", 3000000, "hypotheque", "Deuxième tranche de la résidence.", "accorde")
    plafond("salma.rami", fiche_client(demo, 1), "APT", 2000000, "coface", "Tour de bureaux, plusieurs dalles.", "avis")
    plafond("salma.rami", fiche_client(demo, 3), "APT", 800000, "nantissement_fonds", "Extension de la plateforme.")
    dire("  plafonds : trois accordés (dont un dépassé chez APT), un en attente de la direction, un en attente de l'avis du directeur commercial")




def article_par_code(demo, code):
    return next(a for a in demo.dir.get("/negoce/articles") if a["code"] == code)["id"]


def vente_demo(demo, entite, indice, marque, via_devis, age, quantite, paiements=()):
    """Vente directe jouée jusqu'au bout (devis signé si demandé, commande, bon de livraison complet, facture, encaissements) ; relue par sa marque en notes.
    paiements : (mode, jours depuis aujourd'hui, retour impayé après n jours ou None, part du total)."""
    d = demo.dir
    client = demo.clients[indice]
    for c in d.get(f"/negoce/commandes?clientId={client}"):
        if c["entite"] == entite and (d.get(f"/negoce/commandes/{c['id']}").get("notes") or "") == marque:
            return c["id"]
    art = article_par_code(demo, "HOU-12")
    lignes = [{"articleId": art, "quantite": quantite}]
    corps = {"entite": entite, "clientId": client, "dateDocument": jour(age), "notes": marque, "lignes": lignes}
    if via_devis:
        dv = d.post("/negoce/devis", corps)
        d.post(f"/negoce/devis/{dv['id']}/signer")
        cmd = d.post(f"/negoce/devis/{dv['id']}/commande")
    else:
        cmd = d.post("/negoce/commandes", corps)   # commande sans devis
    c = d.get("/negoce/commandes/" + cmd["id"])
    tout = [{"ligneId": l["id"], "quantite": l["quantite"]} for l in c["lignes"]]
    bl = d.post("/negoce/livraisons", {"commandeId": cmd["id"], "dateDocument": jour(age - 2), "lignes": tout})
    d.post(f"/negoce/livraisons/{bl['id']}/signer")
    if paiements:
        fa = d.post("/negoce/factures", {"commandeId": cmd["id"], "dateDocument": jour(age - 3), "lignes": tout})
        d.post(f"/negoce/factures/{fa['id']}/signer")
        total = d.get("/negoce/factures/" + fa["id"])["totalTtc"]
        for k, (mode, depuis, retour, part) in enumerate(paiements):
            pid = d.post("/negoce/encaissements", {"factureId": fa["id"], "date": jour(depuis), "montant": round(total * part, 2), "mode": mode,
                                                   "reference": f"{mode.upper()[:3]} {7100 + age + k}"})["id"]
            if retour is not None:
                d.post(f"/negoce/encaissements/{pid}/retour-impaye", {"date": jour(depuis - retour), "motif": "Provision insuffisante (démo commercial)"})
    return cmd["id"]


def ventes_commerciales(demo):
    """Deux ventes directes livrées, qui concrétisent des affaires ; leurs chèques sont retournés impayés (un régularisé, l'autre non)."""
    # BECOMAR : commande sans devis, chèque retourné et jamais remplacé.
    bbr = vente_demo(demo, "BBR", 13, "Hourdis résidence Al Andalous (démo commercial)", False, 30, 150, [("cheque", 22, 6, 1.0)])
    # Africa PT : devis puis commande, chèque retourné puis remplacé par un virement (retour régularisé).
    apt = vente_demo(demo, "APT", 3, "Hourdis plateforme Tit Mellil, lot 1 (démo commercial)", True, 34, 60, [("cheque", 26, 8, 1.0), ("virement", 15, None, 1.0)])
    # Deux anciennes factures de BECOMAR, partiellement payées : de quoi remplir les tranches de 90 à 180 jours de la balance âgée.
    vente_demo(demo, "BBR", 6, "Hourdis résidence Riad Salam (démo commercial)", False, 100, 100, [("virement", 80, None, 0.3)])
    vente_demo(demo, "BBR", 4, "Hourdis hôtel Agdal (démo commercial)", True, 170, 80, [("cheque", 140, None, 0.4)])
    dire("  quatre ventes directes livrées (dont deux anciennes, pour la balance âgée), chèques retournés impayés sur deux d'entre elles")
    return bbr, apt


def impayes_projets(demo):
    """Chèques de projets retournés impayés : un remplacé par un virement (régularisé), l'autre non."""
    ra = demo.de("responsable.administratif")
    cc = demo.de("comptabilite.client")
    deja = ra.get("/commercial/recouvrement/impayes?regularises=true")
    if any("démo commercial" in (x.get("motif") or "") and x.get("source") == "projets" for x in deja.get("items", deja.get("impayes", []))):
        dire("  retours impayés de projets déjà présents"); return
    def projet(libelle): return next(p["id"] for p in demo.dir.get("/projets?pageSize=100")["items"] if p["libelle"] == libelle)
    def cheque(pid, montant, depuis, reference, mode="cheque"):
        vue = ra.get(f"/projets/{pid}/paiements")
        x = next(x for x in vue["dalles"] if x["aCouvrir"] >= montant)
        r = ra.post(f"/projets/{pid}/paiements", {"datePaiement": jour(depuis), "mode": mode, "reference": reference, "dalles": [{"dalleId": x["dalleId"], "montant": montant}],
                                                  "banque": "Attijariwafa bank", "echeanceEffet": None, "motDePasse": MDP})
        return r["recuId"]
    # Régularisé : chèque de 20 000 DH retourné, remplacé par un virement du même montant sur la même dalle
    p1 = projet("Résidence Al Massira")
    r1 = cheque(p1, 20000, 35, "CHQ 9100 01")
    ra.post(f"/encaissements/{r1}/retour-impaye", {"date": jour(28), "motif": "Provision insuffisante (démo commercial)"})
    cheque(p1, 20000, 26, "VIR 2026-9101", "virement")
    # Non régularisé : chèque de 30 000 DH retourné, jamais remplacé
    p2 = projet("Radier Hôtel Agdal")
    r2 = cheque(p2, 30000, 20, "CHQ 9200 07")
    ra.post(f"/encaissements/{r2}/retour-impaye", {"date": jour(12), "motif": "Compte clôturé (démo commercial)"})
    dire("  retours impayés de projets : un régularisé (Al Massira), un non régularisé (Radier Hôtel Agdal)")




# Affaires : (projet, client, société, créateur, commercial si la direction crée, statut visé, CA estimé, produits, ville, source, pièce liée).
# client : ("p", n°) client existant ou ("f", nom) prospect ; pièce : ("projet", libellé) ou ("commande", clé de vente) ; None pour une affaire sans pièce.
AFFAIRES = [
    ("Résidence Les Jardins d'Anfa, tranche 2", ("p", 0), "BBR", "omar.bennani", None, "concretisee", 1400000, ["post_tension"], "Casablanca", "prescripteur", ("projet", "Résidence Les Jardins d'Anfa")),
    ("Clinique Atlas Santé, blocs opératoires", ("p", 2), "BBR", "omar.bennani", None, "accrochee", 950000, ["post_tension"], "Marrakech", "appel_offres", ("projet", "Clinique Atlas Santé")),
    ("Radier de l'Hôtel Agdal", ("p", 4), "BBR", "karim.lahlou", None, "accrochee", 2100000, ["post_tension"], "Rabat", "prescripteur", ("projet", "Radier Hôtel Agdal")),
    ("Tour Marina Business Center", ("p", 1), "APT", "salma.rami", None, "accrochee", 1900000, ["post_tension"], "Tanger", "appel_offres", ("projet", "Tour Marina Business Center")),
    ("Plateforme logistique de Tit Mellil", ("p", 3), "APT", "salma.rami", None, "accrochee", 1500000, ["post_tension", "dab"], "Tit Mellil", "recommandation", ("projet", "Plateforme logistique Tit Mellil")),
    ("Villa Bouskoura Golf, planchers", ("p", 7), "APT", "salma.rami", None, "concretisee", 220000, ["post_tension"], "Bouskoura", "site_web", ("projet", "Villa Bouskoura Golf")),
    ("Résidence Al Massira, 32 logements", ("p", 5), "APT", "rim.sqalli", None, "accrochee", 750000, ["post_tension"], "Agadir", "terrain", ("projet", "Résidence Al Massira")),
    ("Immeuble Riad Salam", ("p", 6), "BBR", "karim.lahlou", None, "devis_remis", 600000, ["post_tension"], "Fès", "terrain", ("projet", "Immeuble Riad Salam")),
    ("Centre commercial Oasis, galerie sur parking", ("p", 9), "APT", "rim.sqalli", None, "negociation", 1100000, ["post_tension"], "Casablanca", "salon", ("projet", "Centre commercial Oasis")),
    ("Hourdis de la résidence Al Andalous", ("p", 13), "BBR", "directeur.commercial", "omar.bennani", "concretisee", 30000, ["hourdis"], "Casablanca", "appel_entrant", ("commande", "bbr")),
    ("Hourdis de la plateforme de Tit Mellil, lot 1", ("p", 3), "APT", "salma.rami", None, "concretisee", 12000, ["hourdis"], "Tit Mellil", "appel_entrant", ("commande", "apt")),
    ("Plancher réticulé du Technopark", ("f", "Technopark Industrie SA"), "APT", "directeur.commercial", "rim.sqalli", "ratee", 1300000, ["reticule_blocs_polystyrene"], "Casablanca", "appel_offres", None),
    ("Villa Idrissi, Dar Bouazza", ("p", 8), "APT", "directeur.commercial", "technico.commercial", "ratee", 295000, ["post_tension"], "Dar Bouazza", "recommandation", None),
    ("Hôtel du Souss, planchers", ("f", "Hôtellerie du Souss SARL"), "APT", "rim.sqalli", None, "ratee", 1600000, ["post_tension", "dab"], "Agadir", "appel_offres", None),
    ("Résidence Les Cèdres, 24 appartements", ("f", "Résidence Les Cèdres Immobilier"), "BBR", "karim.lahlou", None, "ratee", 520000, ["reticule_cassettones"], "Fès", "recommandation", None),
    ("Lotissement Al Wifaq, 120 villas", ("f", "Lotissement Al Wifaq"), "APT", "technico.commercial", None, "accrochee", 2400000, ["poutrelles", "hourdis"], "Dar Bouazza", "site_web", None),
    ("Tour de bureaux Bati Nord", ("f", "Bati Nord Promotion SARL"), "BBR", "omar.bennani", None, "negociation", 1800000, ["post_tension", "dab"], "Tanger", "terrain", None),
    ("Villa Amrani, Rabat", ("f", "Cabinet d'architecture Amrani"), "APT", "salma.rami", None, "devis_remis", 650000, ["post_tension"], "Rabat", "prescripteur", None),
    ("Résidence du Domaine des Palmiers", ("f", "Domaine des Palmiers SA"), "APT", "salma.rami", None, "en_etude", 1700000, ["post_tension"], "Marrakech", "salon", None),
    ("Silo béton de la Centrale Chaouia", ("f", "Centrale du Béton Chaouia"), "BBR", "karim.lahlou", None, "contact", 400000, ["poutrelles", "hourdis"], "Settat", "appel_entrant", None),
    ("Programme Annakhil, 60 logements", ("f", "Coopérative Immobilière Annakhil"), "BBR", "hind.alami", None, "en_etude", 900000, ["poutrelles", "hourdis", "poteaux"], "Rabat", "recommandation", None),
    ("Extension du showroom, Hôtel Palmeraie", ("p", 15), "BBR", "directeur.commercial", "karim.lahlou", "accrochee", 350000, ["pp", "poteaux"], "Ouarzazate", "autre", None),
    ("Atelier Berrada, poutres PP", ("f", "Atelier Béton Berrada"), "BBR", "karim.lahlou", None, "negociation", 250000, ["pp", "poteaux"], "Berrechid", "terrain", None),
]
# Pertes : projet de l'affaire -> (motif, précision, concurrent existant ou nouveau).
PERTES = {"Plancher réticulé du Technopark": ("prix", "Offre concurrente inférieure de 9 %.", "Prefa Atlas Industries"),
          "Villa Idrissi, Dar Bouazza": ("delai_livraison", "Délai de six semaines jugé trop long.", "Dalles Express"),
          "Hôtel du Souss, planchers": ("modalite_paiement", "Le client voulait un paiement à 120 jours.", "Béton Précontraint du Nord"),
          "Résidence Les Cèdres, 24 appartements": ("relation_prescripteur", "L'architecte prescrivait un autre fournisseur.", "Structures Maghreb Dalles")}
# Comptes rendus : projet -> [(type, texte, il y a n jours)] ; prochaines actions : projet -> (texte, dans n jours, négatif pour une action en retard).
COMPTES_RENDUS = {
    "Tour Marina Business Center": [("visite_chantier", "Visite du chantier avec le bureau d'études : trame de 16 m confirmée.", 40), ("appel", "Le client confirme le démarrage des dalles hautes.", 6)],
    "Plateforme logistique de Tit Mellil": [("rendez_vous", "Réunion de planning avec le directeur technique, trois zones à livrer.", 20)],
    "Tour de bureaux Bati Nord": [("appel", "Premier appel : projet de 8 étages, plans demandés.", 25), ("email", "Envoi de la plaquette et des références.", 18), ("relance", "Relance du devis sans réponse.", 5)],
    "Villa Amrani, Rabat": [("devis", "Devis remis à l'architecte, en attente du retour du maître d'ouvrage.", 12)],
    "Lotissement Al Wifaq, 120 villas": [("rendez_vous", "Accord de principe du gérant, commande à confirmer après le financement.", 9)],
    "Radier de l'Hôtel Agdal": [("visite_chantier", "Visite du terrassement : radier prêt à couler.", 15)],
    "Atelier Berrada, poutres PP": [("appel", "Le gérant compare avec un préfabricant local.", 3)],
}
PROCHAINES_ACTIONS = {"Tour de bureaux Bati Nord": ("Relancer le décideur pour la décision du comité", -6), "Tour Marina Business Center": ("Confirmer le planning des dalles hautes", 7),
                      "Villa Amrani, Rabat": ("Relancer l'architecte sur le devis", -3), "Lotissement Al Wifaq, 120 villas": ("Obtenir la confirmation du financement", 14),
                      "Atelier Berrada, poutres PP": ("Proposer une visite de l'usine", 5), "Résidence du Domaine des Palmiers": ("Planifier l'étude avec le bureau d'études", 2)}


def affaires(demo, ventes):
    dc = demo.de("directeur.commercial")
    existantes = {a["projet"] for a in dc.get("/commercial/affaires")["items"]}
    pieces = {"bbr": ventes[0], "apt": ventes[1]}
    projets = {p["libelle"]: p["id"] for p in demo.dir.get("/projets?pageSize=100")["items"]}
    mois = AUJ.replace(day=1)
    faites = 0
    for projet, client, entite, par, commercial, statut, ca, produits, ville, source, piece in AFFAIRES:
        if projet in existantes: continue
        s = demo.de(par)
        fid = fiche_client(demo, client[1]) if client[0] == "p" else fiche_par_nom(demo, client[1])
        corps = {"ficheId": fid, "entite": entite, "commercialId": demo.users[commercial] if commercial else None, "projet": projet, "ville": ville, "caEstime": ca,
                 "produits": produits, "source": source, "typeProjet": "Immeuble" if "Résidence" in projet or "Tour" in projet else None, "surface": round(ca / 1400, 0) if ca > 300000 else None}
        aid = s.post("/commercial/affaires", corps)["id"]
        base = f"/commercial/affaires/{aid}"
        # Le pipeline avance étape par étape ; la clôture « ratée » a son propre point d'accès
        ordre = StatutsOrdre = ["en_etude", "devis_remis", "negociation"]
        cible = "negociation" if statut in ("accrochee", "concretisee") else statut
        if cible in ordre:
            for st in ordre[: ordre.index(cible) + 1]: s.post(f"{base}/statut", {"statut": st})
        if piece and piece[0] == "projet":
            s.post(f"{base}/liens", {"type": "projet", "cibleId": projets[piece[1]]})
        elif piece:
            s.post(f"{base}/liens", {"type": "commande_vente", "cibleId": pieces[piece[1]]})
        elif statut == "accrochee":
            s.post(f"{base}/statut", {"statut": "accrochee"})
        if statut == "ratee":
            motif, detail, concurrent = PERTES[projet]
            connus = {c["nom"]: c["id"] for c in dc.get("/commercial/parametres/referentiels")["concurrents"]}
            s.post(f"{base}/perte", {"motif": motif, "detail": detail, "concurrentId": connus.get(concurrent), "concurrentNom": None if concurrent in connus else concurrent,
                                     "produitPerdu": "Planchers", "justificatif": "Information donnée par le client au téléphone."})
        for type_, texte, il_y_a in COMPTES_RENDUS.get(projet, []):
            s.post(f"{base}/activites", {"type": type_, "contenu": texte, "date": f"{jour(il_y_a)}T09:30:00Z"})
        if projet in PROCHAINES_ACTIONS and statut != "ratee":
            action, delta = PROCHAINES_ACTIONS[projet]
            s.put(f"{base}/prochaine-action", {"action": action, "date": (AUJ + timedelta(days=delta)).isoformat()})
        faites += 1
    dire(f"  {faites} affaires créées")
    # Livraisons prévues des affaires accrochées (trois mois à venir) et étude demandée à un technicien d'étude
    carnet = 0
    for a in dc.get("/commercial/affaires")["items"]:
        if a["statut"] != "accrochee": continue
        ligne = next(x for x in AFFAIRES if x[0] == a["projet"])
        par = ligne[3]
        lignes = []
        for k in range(3):
            m = (mois.month - 1 + k) % 12 + 1; y = mois.year + (mois.month - 1 + k) // 12
            lignes.append({"annee": y, "mois": m, "montant": round(ligne[6] * (0.1, 0.15, 0.1)[k], -2)})
        demo.de(par if par != "directeur.commercial" else "directeur.commercial").put(f"/commercial/affaires/{a['id']}/livraisons-prevues", {"lignes": lignes}); carnet += 1
    palmiers = next((a for a in dc.get("/commercial/affaires")["items"] if a["projet"] == "Résidence du Domaine des Palmiers"), None)
    if palmiers and demo.de("salma.rami").get(f"/commercial/affaires/{palmiers['id']}").get("etudeDemandeeLe") is None:
        # La demande d'étude est devenue la demande de devis (2026-12-14) : envoyée au chef de projet depuis l'affaire.
        demo.de("salma.rami").post("/commercial/demandes-devis", {"ficheId": palmiers["ficheId"], "affaireId": palmiers["id"], "typeConstruction": "immeuble",
                                                                  "surface": 1200, "activites": ["post_tension"],
                                                                  "note": "Plans d'architecte reçus, étude de trame à lancer."})
        dc.put(f"/commercial/affaires/{palmiers['id']}/etude", {"planArchiRecu": True, "planArchiFormat": "PDF", "planBARecu": False, "planBAFormat": None, "optimisationEtude": True,
                                                                 "etudeComparative": False, "etudeParasismique": True, "planDePose": False, "priseDeCotes": False, "devisUnite": "m2",
                                                                 "technicienId": demo.users["yasmine.cherkaoui"], "debutEtude": jour(3), "dateOffre": None})
    dire(f"  livraisons prévues saisies sur {carnet} affaires accrochées, devis demandé sur une affaire")
    demandes_devis(demo)


def demandes_devis(demo):
    """Demandes de devis (2026-12-14) : deux en attente pour le chef de projet, une validée (projet, ingénieurs et devis brouillon créés)."""
    s = demo.de("salma.rami")
    fiches = s.get("/commercial/demandes-devis/clients")
    deja = {d["client"] for d in demo.de("chef.projet").get("/commercial/demandes-devis?statut=")["items"]}
    faites = 0
    for (nom, type_, surface, activites, note), valider in zip(
            [("Résidence", "immeuble", 2400, ["post_tension"], "R+6 sur deux sous-sols, plans BA à venir."),
             ("Villa", "villa", 380, ["post_tension"], "Villa avec porte-à-faux de 6 m côté jardin.")], [False, True]):
        fiche = next((f for f in fiches if f["nom"] not in deja), None)
        if not fiche: break
        deja.add(fiche["nom"])
        d = s.post("/commercial/demandes-devis", {"ficheId": fiche["id"], "entite": "APT", "libelle": f"{nom} {fiche['nom']}", "typeConstruction": type_,
                                                  "surface": surface, "activites": activites, "note": note})
        faites += 1
        if valider:
            ing = demo.users.get("yasmine.cherkaoui")
            if ing: demo.de("chef.projet").post(f"/commercial/demandes-devis/{d['id']}/valider", {"ingenieurDevisId": ing, "ingenieurExecutionId": ing, "malgreDoublons": True})
    dire(f"  {faites + 1} demandes de devis, dont une validée par le chef de projet")




# Réclamations : (client, société, créateur, service, responsable, délai, support, origine, nature produits, nature services, description, étape visée).
RECLAMATIONS = [
    (0, "BBR", "omar.bennani", "commercial", "hind.alami", "h48", "telephone", "decideur", [], ["relation_commercial"],
     "Le client signale un défaut de suivi sur la tranche 2 : personne n'a rappelé après la visite.", "traitement"),
    (4, "BBR", "karim.lahlou", "logistique", "responsable.logistique", "h24", "mail", "rc", [], ["retard_livraison"],
     "Les palettes d'ancrages sont arrivées avec deux jours de retard sur le radier.", "retard"),
    (1, "APT", "salma.rami", "logistique", "responsable.logistique", "h48", "ecrit", "ts", ["post_tension"], ["nc_quantite"],
     "Dix gaines manquent sur la livraison du plateau 4 de la tour.", "verification"),
    (3, "APT", "salma.rami", "qualite", "responsable.qualite", "plus_48h", "verbal", "tc", ["dab"], ["autre"],
     "Fissures de retrait constatées sur la première zone de dallage.", "analyse"),
    (5, "APT", "rim.sqalli", "facturation", "khadija.senhaji", "h48", "mail", "decideur", [], ["qualite_factures"],
     "La facture reprend un acompte déjà réglé : le montant à payer est faux.", "cloturee"),
    (2, "BBR", "omar.bennani", "production", "responsable.production", "h48", "fax", "rc", ["poutrelles"], ["non_remplacement_casse"],
     "Poutrelles cassées au déchargement, remplacement promis mais non fait.", "renvoyee"),
    (0, "BBR", "directeur.commercial", "bureau_etudes", "ingenieur.chef", "plus_48h", "mail", "decideur", ["post_tension"], ["retard_plans_pose"],
     "Plans de pose de la tranche 2 transmis après le démarrage du coffrage.", "reaffectee"),
]


def antidater_echeance(numero, heures=5):
    """Une échéance dépassée ne s'obtient qu'avec le temps : si DEMO_PSQL (chaîne de connexion psql) est donnée, l'échéance est reculée en base."""
    connexion = os.environ.get("DEMO_PSQL")
    if not connexion: return False
    import subprocess
    r = subprocess.run(["psql", connexion, "-q", "-c", f"UPDATE commercial.reclamations SET \"Echeance\" = now() - interval '{heures} hours' WHERE \"Numero\" = '{numero}'"],
                       capture_output=True, text=True)
    return r.returncode == 0


def reclamations(demo):
    dc = demo.de("directeur.commercial")
    qualite = demo.de("responsable.qualite")
    deja = {(x["ficheId"], tuple(x["natureProduits"]), tuple(x["natureServices"])) for etape in ("", "?etape=cloturee") for x in dc.get("/commercial/reclamations" + etape)["items"]}
    faites, retard = 0, None
    for client, entite, createur, service, resp, delai, support, origine, produits, natures, description, etape in RECLAMATIONS:
        if (fiche_client(demo, client), tuple(produits), tuple(natures)) in deja: continue
        s = demo.de(createur)
        r = s.post("/commercial/reclamations", {"ficheId": fiche_client(demo, client), "entite": entite, "serviceCode": service, "responsableId": demo.users[resp], "delai": delai,
                                                "support": support, "origine": origine, "description": description, "natureProduits": produits, "natureServices": natures,
                                                "natureAutre": "Fissures de retrait" if natures == ["autre"] else None, "dateReception": jour(4), "projet": None})
        base = f"/commercial/reclamations/{r['id']}"
        if etape == "retard": retard = r["numero"]
        if etape in ("verification", "analyse", "cloturee", "renvoyee"):
            demo.de(resp).post(base + "/traiter", {"typeTraitement": {"verification": "remplacer", "analyse": "corriger", "cloturee": "corriger", "renvoyee": "remplacer"}[etape],
                                                  "actionMenee": "Action menée avec le client : " + {"verification": "dix gaines livrées le lendemain.", "analyse": "ragréage des fissures et contrôle.",
                                                  "cloturee": "facture annulée par un avoir puis réémise.", "renvoyee": "retrait de la casse sans remplacement."}[etape],
                                                  "verificationPrevueLe": (AUJ + timedelta(days=3)).isoformat()})
        if etape in ("analyse", "cloturee"): qualite.post(base + "/verifier", {"resultat": "efficace", "commentaire": "Traitement vérifié sur place."})
        if etape == "cloturee": qualite.post(base + "/analyser", {"commentaire": "Erreur de reprise de l'acompte dans le modèle de facture.", "actionCorrective": True, "ficheProgresNumero": "FP-2026-014"})
        if etape == "renvoyee": qualite.post(base + "/verifier", {"resultat": "non_efficace", "commentaire": "La casse n'a pas été remplacée : le client attend toujours ses poutrelles."})
        if etape == "reaffectee": dc.post(base + "/reaffecter", {"responsableId": demo.users["yasmine.cherkaoui"], "serviceCode": "bureau_etudes", "delai": "h48"})
        faites += 1
    if retard and not antidater_echeance(retard):
        dire(f"  {retard} : échéance de 24 h, elle sera hors délai demain (DEMO_PSQL permet de la reculer tout de suite)")
    dire(f"  {faites} réclamations enregistrées, à chaque étape (traitement, hors délai, vérification, analyse, clôturée, renvoyée, réaffectée)")


def suivi_impayes(demo):
    """Commentaires de suivi de la comptabilité client sur les retours impayés non régularisés."""
    cc = demo.de("khadija.senhaji")
    n = 0
    for x in cc.get("/commercial/recouvrement/impayes")["items"]:
        if x["suivis"] == 0:
            cc.post(f"/commercial/impayes/{x['source']}/{x['id']}/suivi", {"commentaire": "Client relancé par téléphone : nouveau chèque promis sous huit jours."}); n += 1
    dire(f"  {n} commentaires de suivi sur les retours impayés non régularisés")


def pilotage(demo):
    """Objectifs de l'année, CA prévu par région et décade, import du CA historique de deux années."""
    dc = demo.de("directeur.commercial")
    an = AUJ.year
    for entite, parts in (("BBR", {"omar.bennani": 6000000, "karim.lahlou": 5000000, "hind.alami": 2000000}),
                          ("APT", {"salma.rami": 9000000, "rim.sqalli": 6500000, "technico.commercial": 4000000})):
        dc.put("/commercial/objectifs", {"annee": an, "entite": entite, "lignes": [{"commercialId": demo.users[l], "montant": m} for l, m in parts.items()]})
    prevus = 0
    for entite, base in (("BBR", 450000), ("APT", 650000)):
        for decalage in (0, -1):
            m = AUJ.month + decalage
            if m < 1: continue
            lignes = [{"regionId": demo.regions_com[r], "decade": dec, "montant": base * (r + 2) // 3 + dec * 20000} for r in range(4) for dec in (1, 2, 3)]
            dc.put("/commercial/chiffre-affaires/previsions", {"annee": an, "mois": m, "entite": entite, "lignes": lignes}); prevus += len(lignes)
    # CA historique : clients reconnus par leur nom, deux années avant l'année en cours
    for entite, clients in (("APT", [(0, 1800000, 2300000), (1, 900000, 1400000), (3, 1200000, 1100000)]), ("BBR", [(2, 700000, 950000), (4, 1500000, 2200000), (13, 150000, 210000)])):
        lignes = [f"Client;CA {an - 2};CA {an - 1}"] + [f"{CLIENTS[i].get('raisonSociale')};{a};{b}" for i, a, b in clients]
        corps, type_c = multipart({"entite": entite, "confirmer": "true"}, ("fichier", f"ca-historique-{entite}.csv", "\n".join(lignes).encode("utf-8"), "text/csv"))
        dc.appel("POST", "/commercial/chiffre-affaires/historique", brut=corps, type_contenu=type_c)
    dire(f"  objectifs {an} pour six commerciaux, {prevus} prévisions de CA, CA historique importé pour six clients ({an - 2} et {an - 1})")




def recapitulatif_commercial(demo):
    """Relit le module commercial par l'API, avec les comptes qui le servent, et affiche ce qu'on peut y essayer."""
    dc = demo.de("directeur.commercial")
    def lire(chemin, session=dc):
        try: return session.get(chemin)
        except Erreur: return None
    lignes = []
    ref = lire("/commercial/parametres/referentiels") or {}
    lignes.append(("Équipe et paramètres", f"{len(ref.get('regions', []))} régions, {len(ref.get('equipe', []))} membres d'équipe, {len(ref.get('concurrents', []))} concurrents, "
                                           f"{len(ref.get('services', []))} services de réclamation, {sum(len(v) for v in (ref.get('listes') or {}).values())} valeurs de listes"))
    p = lire("/commercial/prospects?statut=tous&taille=1") or {}
    c = p.get("compteurs") or {}
    lignes.append(("Prospects", f"{p.get('total', '?')} prospects (actifs {c.get('actifs', '?')}, nouveaux du mois {c.get('nouveauxMois', '?')}), par source : "
                                + ", ".join(f"{x['source']} {x['nombre']}" for x in c.get("parSource", []))))
    cl = lire("/commercial/clients?taille=1") or {}
    lignes.append(("Clients", f"{cl.get('total', '?')} clients de PROGIX, dont {nombre(demo.de('technico.commercial'), '/commercial/clients')} dans le portefeuille de technico.commercial"))
    af = lire("/commercial/affaires") or {}
    lignes.append(("Affaires", f"{af.get('total', '?')} affaires : " + ", ".join(f"{k['libelle'].lower()} {k['nombre']}" for k in af.get("colonnes", [])) + f" ; CA en cours {dh(af.get('caEnCours') or 0)} HT"))
    etapes, plafonds = {}, {}
    fiches = [fiche_par_nom(demo, x[0]) for x in PROSPECTS_CREDIT] + [fiche_client(demo, i) for i in (0, 1, 3)]
    for fid in filter(None, fiches):
        for o in (lire(f"/commercial/ouvertures?ficheId={fid}") or {}).get("items", []): etapes[o["etapeLibelle"]] = etapes.get(o["etapeLibelle"], 0) + 1
        for x in (lire(f"/commercial/plafonds?ficheId={fid}") or {}).get("items", []): plafonds[x["statut"]] = plafonds.get(x["statut"], 0) + 1
    lignes.append(("Crédit client", "ouvertures : " + (", ".join(f"{k.lower()} {n}" for k, n in sorted(etapes.items())) or "aucune") + " ; plafonds : "
                                    + (", ".join(f"{k} {n}" for k, n in sorted(plafonds.items())) or "aucun")))
    rc = lire("/commercial/reclamations?etape=cloturee") or {}
    rr = lire("/commercial/reclamations") or {}
    i = rr.get("indicateurs") or {}
    lignes.append(("Réclamations", f"{i.get('ouvertes', '?')} ouvertes dont {i.get('horsDelai', '?')} hors délai, {len(rc.get('items', []))} clôturée(s), {i.get('verifiees', '?')} vérifiées"))
    rec = lire("/commercial/recouvrement") or {}
    ind = rec.get("indicateurs") or rec.get("totaux") or {}
    lignes.append(("Balance âgée", f"{len(rec.get('lignes', []))} lignes client et société, total {dh(ind.get('total') or 0)}, dont plus de 60 jours {dh(ind.get('plus60') or ind.get('plus60j') or 0)}, "
                                    f"plafonds dépassés {ind.get('plafondsDepasses', ind.get('depassements', '?'))}"))
    im = lire("/commercial/recouvrement/impayes?regularises=true") or {}
    its = im.get("items", [])
    lignes.append(("Retours impayés", f"{len(its)} retours ({sum(1 for x in its if x['regularise'])} régularisés, {sum(1 for x in its if not x['regularise'])} non), "
                                      f"côté projets {sum(1 for x in its if x['source'] == 'projets')}, côté vente directe {sum(1 for x in its if x['source'] == 'negoce')}"))
    ca = lire(f"/commercial/chiffre-affaires/realise?annee={AUJ.year}&mois={AUJ.month}") or {}
    ob = lire(f"/commercial/objectifs?annee={AUJ.year}") or {}
    lignes.append(("Chiffre d'affaires", f"réalisé du mois {dh(ca.get('total') or 0)} HT ; objectifs {AUJ.year} : {len(ob.get('commerciaux', []))} commerciaux, "
                                          f"{dh(sum(x['objectif'] or 0 for x in ob.get('commerciaux', [])))}"))
    cr = lire("/commercial/carnet") or {}
    lignes.append(("Carnet", f"{len(cr.get('lignes', []))} affaires à livrer, reste à livrer {dh((cr.get('totaux') or {}).get('reste') or 0)} HT"))
    for titre, texte in lignes: dire(f"  {titre:<24}{texte}")
    dire("  Comptes à essayer : nabil.fassi et hind.alami (direction commerciale), omar.bennani et karim.lahlou (BECOMAR), salma.rami (Africa PT), khadija.senhaji (comptabilité client), meryem.bouzid (secrétariat BECOMAR)")


def commercial(demo):
    """Remplit toute l'activité commerciale par l'API, sans recréer ce qui existe."""
    etapes = [("Droits des fonctions", verifier_droits_commerciaux), ("Comptes nommés", comptes_commerciaux), ("Équipe, régions, listes, services et concurrents", parametres_commerciaux),
              ("Portefeuille des clients", portefeuille), ("Prospects", prospects), ("Crédit client", credit), ("Ventes directes livrées et retours impayés", None),
              ("Retours impayés des projets", impayes_projets), ("Affaires", None), ("Objectifs, CA prévu et CA historique", pilotage), ("Réclamations", reclamations),
              ("Suivi des impayés", suivi_impayes), ("Récapitulatif commercial", recapitulatif_commercial)]
    ventes = None
    for titre, fn in etapes:
        dire(f" {titre}")
        if titre.startswith("Ventes"): ventes = ventes_commerciales(demo)
        elif titre == "Affaires": affaires(demo, ventes)
        else: fn(demo)


# --------------------------------------------------------------------------- récapitulatif

def nombre(s, chemin):
    try:
        r = s.get(chemin)
    except Erreur:
        return "?"
    if isinstance(r, list): return len(r)
    if isinstance(r, dict):
        for k in ("total", "items", "articles", "regions", "declarations"):
            if k in r: return r[k] if isinstance(r[k], int) else len(r[k])
    return "?"


def recapitulatif(demo):
    d = demo.dir
    demo.charger_utilisateurs()
    lignes = [("Comptes", f"{len(demo.users)} comptes, {len(set(demo.fonction_de.values()))} fonctions représentées")]
    acts = [a["code"] for a in d.get("/parametres/activites")["activites"]]
    lignes.append(("Projets", ", ".join(f"{a} {nombre(d, f'/projets?activite={a}&pageSize=1')}" for a in acts)))
    lignes.append(("Devis et facturation", f"devis {nombre(d, '/devis?pageSize=1')}, bons {nombre(d, '/livraisons')}, factures {nombre(d, '/factures')}"))
    lignes.append(("Régions", f"{nombre(d, '/chantier/regions')} régions"))
    sous = {e: d.get(f"/negoce/stock?entite={e}")["sousSeuil"] for e in ("APT", "BBR")}
    lignes.append(("Négoce", f"articles {nombre(d, '/negoce/articles')}, devis {nombre(d, '/negoce/devis')}, commandes {nombre(d, '/negoce/commandes')}, "
                             f"BL {nombre(d, '/negoce/livraisons')}, factures {nombre(d, '/negoce/factures')}, avoirs {nombre(d, '/negoce/avoirs')}, "
                             f"encaissements {nombre(d, '/negoce/encaissements')}, achats {nombre(d, '/negoce/achats')}, groupes {nombre(d, '/negoce/groupes')}, "
                             f"sous le seuil APT {sous['APT']} / BBR {sous['BBR']}"))
    pt = {e: next((a for a in d.get(f"/logistique/stock?entite={e}")["articles"] if a["code"] == "toron"), {}) for e in ("APT", "BBR")}
    lignes.append(("Stock de post-tension", ", ".join(f"toron {e} {pt[e].get('restant')} t ({pt[e].get('metres')} m)" for e in pt)))
    decl = d.get("/negoce/production/declarations")
    decl = decl.get("items", decl) if isinstance(decl, dict) else decl
    lignes.append(("Production", f"{len(decl)} déclarations ({sum(1 for x in decl if x.get('annule'))} annulée), lots : "
                                 + ", ".join(f"{k} {v}" for k, v in sorted({x.get('statutLot'): sum(1 for y in decl if y.get('statutLot') == x.get('statutLot')) for x in decl if not x.get('annule')}.items(), key=str))))
    lignes.append(("Interventions", f"{nombre(d, '/interventions')} zones de service planifiées"))
    for titre, texte in lignes: dire(f"  {titre:<24}{texte}")


def partie(titre, fn, *a):
    dire(titre)
    fn(*a)


def main():
    dire(f"PROGIX, données fictives -> {API}")
    try:
        demo = Demo()
    except Exception as e:
        sys.exit(f"Connexion impossible à {API} avec le compte directeur : {e}")
    demo.referentiels()
    if demo.dir.get("/projets?q=" + urllib.request.quote(PROJETS[0]["libelle"]))["total"] > 0:
        # Les projets existent (passage précédent, même interrompu) : on ne les recrée pas ; les autres parties se complètent seules.
        dire("Projets de post-tension : déjà présents, non recréés.")
    else:
        demo.lancer()
        suite(demo)
    partie("Ventes directes, achats et stock", negoce, demo)
    partie("Négoce par entité", negoce_entites, demo)
    partie("Ventes entre sociétés", cessions, demo)
    partie("Production de l'usine", production, demo)
    partie("Projets des autres activités", activites, demo)
    partie("Projets de service", services, demo)
    partie("Pré-exécution", pre_execution, demo)
    partie("Compte limité à une société", compte_limite, demo)
    partie("Activité commerciale", commercial, demo)
    partie("Récapitulatif", recapitulatif, demo)
    dire("Terminé. Connexion : directeur, ou tout autre compte, avec le mot de passe de démonstration.")


if __name__ == "__main__":
    main()
