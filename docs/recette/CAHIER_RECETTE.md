# Cahier de recette PROGIX

Version du 2026-12-13, branche `refonte-interface`, environnement de test https://progixx.bacybrains.com (données de démonstration de `scripts/donnees-demo.py`).

## Mode d'emploi

- Chaque cas se joue avec le compte indiqué. Tous les comptes de test ont le même mot de passe (`ADMIN_PASSWORD` de `/opt/apps/progix-test/.env.test`).
- **Statut** : `OK` (conforme au résultat attendu), `KO` (non conforme : décrire l'écart), `Bloqué` (impossible à jouer : dire pourquoi), `Non testé`.
- **Observations** : ce qui a été fait réellement, numéros de pièces créées, message affiché en cas d'écart, capture éventuelle.
- Les données créées pendant la recette portent le préfixe `RECETTE` dans leur nom ou objet. Ne pas annuler ni modifier les données d'une autre partie.
- Référence des règles : `docs/BUSINESS_RULES.md`.

Sociétés : APT = Africa PT / MK4, BBR = BECOMAR. Monnaie : DH, TVA 20 %.

---

## Partie A. Accès, fonctions et droits, paramétrage, limitation par société

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| A01 | directeur | Se connecter avec le bon mot de passe, puis se déconnecter. | Connexion, arrivée sur la page d'accueil de la fonction, déconnexion vers l'écran de connexion. | | |
| A02 | directeur | Se connecter avec un mauvais mot de passe. | Refus avec un message clair, aucune session ouverte. | | |
| A03 | chef.chantier, magasinier, technicien, responsable.production | Se connecter avec chacun. | Chaque fonction arrive sur sa propre page et ne voit dans le menu que ses écrans. | | |
| A04 | agent.commercial | Ouvrir directement une adresse non autorisée (ex. `/tresorerie`, `/parametrage`). | Accès refusé ou écran absent, aucune donnée affichée. | | |
| A05 | directeur | Paramétrage > Fonctions et droits : créer la fonction « RECETTE consultation » avec seulement la consultation des clients ; créer un utilisateur RECETTE avec cette fonction. | Fonction et utilisateur créés. | | |
| A06 | utilisateur RECETTE (A05) | Consulter les clients, puis tenter de créer un client et d'ouvrir les factures. | Consultation possible ; création refusée (message « permet seulement de consulter ») ; factures refusées. | | |
| A07 | directeur puis utilisateur RECETTE | Ajouter la création de client à la fonction RECETTE, sans que l'utilisateur se reconnecte. | Le droit s'applique tout de suite. | | |
| A08 | directeur | Paramétrage > Utilisateurs : vérifier la colonne Société ; régler un utilisateur RECETTE sur « Becomar seulement ». | Réglage enregistré, affiché dans la liste. | | |
| A09 | admin.becomar | Ouvrir la liste des projets, des devis, des factures, des ventes directes. | Uniquement des pièces BBR, même en choisissant APT dans un filtre. | | |
| A10 | admin.becomar | Ouvrir par son adresse une fiche projet APT (copier l'identifiant depuis le compte directeur). | Refus « Ce projet appartient à Africa PT / MK4 : votre compte est limité à BECOMAR. » | | |
| A11 | admin.becomar | Ouvrir par son adresse une facture APT ou son PDF. | Pièce introuvable (404), rien ne s'affiche. | | |
| A12 | admin.becomar | Tenter de créer un projet ou une pièce au nom d'APT (si l'écran le permet). | Refus avec le message commun, rien n'est créé. | | |
| A13 | admin.becomar | Tenter de modifier sa propre limitation de société. | Refus. | | |
| A14 | directeur | Paramétrage > Entités : vérifier APT et BBR (raison sociale, ICE, RC, logos). | Deux entités, informations affichées et modifiables. | | |
| A15 | directeur | Paramétrage > Activités et étapes : ouvrir chaque activité, modifier puis rétablir une étape d'une activité de service. | Liste des 7 activités ; modification enregistrée ; la case « Prestation de service » reste cochée après enregistrement. | | |
| A16 | directeur | Paramétrage > Accessoires, Catégories de dépense, Forfaits, Niveaux, Types de construction : ajouter un élément RECETTE puis le supprimer ou le désactiver. | Ajout et retrait fonctionnent, sans erreur. | | |
| A17 | directeur | Paramétrage > Défauts : consulter les valeurs par défaut (durée de validité des devis, échéances, onglet Chantier). La TVA n'y figure pas : elle est fixe à 20 % (exonération par la fiche client). | Valeurs affichées et modifiables ; aucun réglage de TVA. |  |  |
| A18 | tout compte | Ouvrir l'application sur un écran de téléphone (largeur 390 px) : accueil, liste des projets, fiche projet. | Pas de défilement horizontal, listes en cartes, menu accessible. | | |

## Partie B. Clients et partenaires, projets post-tension, tableaux de bord

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| B01 | responsable.administratif | Clients : créer un client « RECETTE Entreprise » de type Entreprise de construction avec ICE et RC. | Client créé. | | |
| B02 | responsable.administratif | Créer un second client avec le même ICE. | Contrôle des doublons : alerte ou refus. | | |
| B03 | responsable.administratif | Créer un client de catégorie « Autre » (type Client final) sans ICE, RC ni CIN. | Accepté sans pièce d'identité. |  |  |
| B04 | responsable.administratif | Fiche client : consulter la synthèse (commandé, encaissé, reste dû). | Montants cohérents avec ses projets ; reste dû = commandé moins encaissé. | | |
| B05 | responsable.administratif | Partenaires : créer un bureau d'études et un sous-traitant RECETTE. | Créés, sans situation financière pour un partenaire non client. | | |
| B06 | responsable.administratif | Projets : créer un projet post-tension APT « RECETTE Villa » pour le client B01. | Code APT-2026-xxxxx attribué par le serveur, statut « Créé » (gris). Le statut En étude vient à la validation d'un devis. |  |  |
| B07 | responsable.administratif | Ajouter deux dalles (référence numéro et lettre A par défaut), surfaces et niveaux. | Dalles créées, référence 1A, 2A... | | |
| B08 | chef.projet | Fiche projet : section Équipes et partenaires, affecter ingénieurs, dessinateur par dalle, partenaires. | Affectations enregistrées et visibles. | | |
| B09 | chef.projet | Remarques (messagerie) : ajouter une remarque sur le projet. | Remarque visible avec auteur et date. | | |
| B10 | directeur | Bloquer puis débloquer un projet. | Blocage réservé au directeur ; projet marqué bloqué puis débloqué. | | |
| B11 | chef.projet | Tenter de bloquer un projet. | Refus (blocage propre au directeur). | | |
| B12 | directeur | Réaffecter le projet RECETTE de APT vers BBR. | Nouveau code BBR, pièces renumérotées, ancien numéro gardé (historique et remarque) ; suffixe « (APT) » seulement sur les pièces émises (factures, avoirs, bons de livraison, contrats, courriers, reçus). À jouer avec une facture et un bon de livraison sur le projet. |  |  |
| B13 | chef.projet | Extraction de dalles vers un nouveau projet (onglet Exécution, bouton « Extraire vers un nouveau projet »). | Nouveau projet créé avec les dalles choisies. |  |  |
| B14 | directeur | Accueil : tableau de bord ; filtrer par société puis par activité. | Les chiffres changent selon le filtre, sans erreur. | | |
| B15 | directeur | Tableau de la direction : filtres société et activité ; carte « Créances clients sur projets ». | Chiffres filtrés, libellés corrects. | | |
| B16 | directeur | Liste des projets : filtres statut, société, activité, recherche. | Résultats cohérents. | | |
| B17 | directeur | Pages Performance (ingénieurs, dessinateurs) et Répartition des ingénieurs. | Écrans remplis, sans erreur. | | |
| B18 | chef.chantier | Ouvrir un projet dont il est chef de chantier. | Il ne voit que les informations qui le concernent (pas les montants commerciaux). | | |

## Partie C. Devis post-tension et pré-exécution

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| C01 | ingenieur | Créer un devis sur un projet post-tension RECETTE (ou un projet de démonstration en étude) avec ses dalles. | Numéro DEV-xxxxx-AAAA attribué par le serveur, état Brouillon. | | |
| C02 | ingenieur | Saisir surfaces, ratios actif et passif, systèmes de câble ; vérifier les totaux. | Prix calculés selon la grille ; totaux HT, TVA 20 %, TTC en fin de document. | | |
| C03 | ingenieur | Ajouter une remise au m², puis vérifier le total. | Remise appliquée, total recalculé. | | |
| C04 | ingenieur | Mettre une zone à 0 DH puis générer le PDF. | En post-tension, la zone à 0 DH n'apparaît pas sur le document. | | |
| C05 | ingenieur | Avec ingenieur, un brouillon est d'office « relecture à faire » ; puis, avec chef.projet, refuser avec une remarque. | Refus enregistré avec la remarque ; brouillon modifiable. |  |  |
| C06 | chef.projet | Valider la relecture puis marquer le devis envoyé. | Envoi possible seulement après relecture. | | |
| C07 | ingenieur | Modifier le brouillon après relecture. | La relecture repart à zéro. | | |
| C08 | chef.projet | Marquer le devis validé par le client. | État Validé ; le projet peut avancer. | | |
| C09 | ingenieur | Modifier la surface d'une dalle chiffrée dans le devis validé. | Refus : « La surface est chiffrée dans le devis... » ; nouvelle version exigée. | | |
| C10 | ingenieur | Créer une nouvelle version (v2) puis une variante. | Versions numérotées ; une variante validée sur projet lancé remplace l'ancien devis (état Remplacé). | | |
| C11 | ingenieur | Dupliquer un devis. | Copie en brouillon avec un nouveau numéro. | | |
| C12 | ingenieur | Reprise ADAPT : importer un fichier PTTotal / RebarTotal (si un fichier d'exemple est disponible) ou consulter l'onglet. | Import ou message clair si le fichier manque. | | |
| C13 | ingenieur | Télécharger le PDF et le dossier ZIP du devis. | Fichiers téléchargés, PDF lisible, QR de vérification présent. | | |
| C14 | tout compte | Ouvrir le lien de vérification du QR sans être connecté. | Page publique de vérification du document. | | |
| C15 | chef.projet | Annuler un devis RECETTE avec un motif. | Devis annulé, motif tracé. | | |
| C16 | ingenieur | Pré-exécution sur un projet au devis validé (ex. APT Résidence Al Massira) : refaire le chiffrage. | Comparaison avec le devis, sans impression ni remises. | | |
| C17 | chef.projet | Valider la pré-exécution. | État validé, fichiers d'étude accessibles aux dessinateurs. | | |
| C18 | directeur | Liste des devis : filtres ingénieur, commercial, société, activité, dates ; tableau de bord des devis. | Résultats filtrés, chiffres cohérents. | | |

## Partie D. Étude, exécution, chantier, commandes usine

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| D01 | ingenieur.chef | Page Étude : affecter un ingénieur à l'étude d'une dalle. | Affectation enregistrée. | | |
| D02 | ingenieur | Déposer les pièces des 4 étapes de l'étude, puis la terminer. | Étude terminée par l'ingénieur affecté, sans validation. | | |
| D03 | ingenieur.chef | Rouvrir l'étude terminée. | Réouverture possible pour ingénieur en chef, chef de projet, directeur. | | |
| D04 | dessinateur | Page Exécution : ouvrir un dossier d'exécution, déposer plan et modèle de calcul. | Dossier ouvert ; versions de plan avec lettre incrémentée (A, B...). | | |
| D05 | dessinateur | Terminer le dossier sans surface de dalle ou sans dessinateur affecté. | Refus avec un message clair. | | |
| D06 | chef.projet | Avis BCT : enregistrer un avis favorable avec réserves. | Passage au suivi de chantier autorisé. | | |
| D07 | chef.chantier | Chantier : suivre une dalle étape par étape dans l'ordre. | Ordre des 11 étapes strict ; impossible de sauter une étape. | | |
| D08 | chef.chantier | Réception de dalle sans photo. | Refus : photo du chantier obligatoire. | | |
| D09 | chef.chantier | Fiche de mise en tension : saisir les allongements ; choisir CR et CMP en liste. | Contrôle de tolérance : 0,95 à 1,10 fois la somme des Ao, pour le câble et pour le groupe ; hors tolérance, remarque obligatoire. |  |  |
| D10 | chef.projet, responsable.administratif, responsable.chantier | Valider la mise en tension (trois validations). | Les trois validations sont exigées. | | |
| D11 | chef.chantier | Injection : saisir la fiche (ENR-PT-04) et la signature client sur écran. | Fiche enregistrée avec signature. | | |
| D12 | chef.region | Ouvrir les chantiers de sa région. | Il voit les chantiers des chefs de chantier de sa région seulement. | | |
| D13 | directeur | Chantier > Régions : créer une région RECETTE et y affecter un chef de chantier. | Région créée, affectation visible. | | |
| D14 | chef.projet | Commande usine : créer une commande pour une dalle (import des tendons depuis fichier ou saisie). | Tendons numérotés 01, 02..., orientation X/Y, système, longueur ; 1 ancrage par tendon. | | |
| D15 | chef.projet puis responsable.administratif | Validations technique et administrative de la commande. | État À préparer après les deux validations. | | |
| D16 | gestionnaire.stock | Logistique : préparer puis envoyer la commande au chantier. | États Préparée puis Envoyée ; stock de l'entité diminué ; envoi bloqué si le stock ne suffit pas. | | |
| D17 | chef.chantier | Déclarer la commande reçue au chantier. | État Reçue au chantier. | | |
| D18 | chef.projet | Ajouter une commande complémentaire à une commande déjà envoyée. | Complément créé, À préparer sans nouvelle validation ; l'usine voit les lignes modifiées. | | |
| D19 | responsable.logistique | Logistique > État de stock. | Stock unique affiché par entité ; pas de mouvement manuel pour ce rôle. | | |

## Partie E. Contrats, courriers, livraisons, factures, paiements, trésorerie

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| E01 | responsable.administratif | Créer le contrat d'un projet au devis validé (client avec ICE et RC). | Contrat créé ; IF et ITP non exigés. | | |
| E02 | responsable.administratif | Suivi du contrat : envoyé, validé par le client ; déposer le contrat signé et cacheté. | Dates et auteurs tracés, fichier déposé. | | |
| E03 | responsable.administratif | Courriers : créer un bordereau ou une attestation, le signer, télécharger le PDF. | Courrier numéroté, PDF signé. | | |
| E04 | responsable.administratif | Paiement à la signature : le saisir dans les paiements du projet (sur les dalles). Vérifier qu'aucune facture d'acompte n'existe : une facture ne s'établit qu'à partir d'un bon de livraison. | Paiement enregistré sans facture ; tentative de facture d'acompte refusée (409). |  |  |
| E05 | responsable.administratif | Bon de livraison d'une dalle préparée. | BL numéroté au format des factures ; impossible avant préparation de la commande. | | |
| E06 | responsable.administratif | Facture de livraison établie à partir d'un bon de livraison (déduction uniquement d'un ancien acompte, s'il en existe). | Totaux corrects ; acompteDeduit à 0 sans ancien acompte. |  |  |
| E07 | responsable.administratif | Signer une facture, télécharger le PDF. | PDF avec QR de vérification. | | |
| E08 | responsable.administratif | Créer un avoir sur une facture. | Avoir AV-xxxxx-AAAA, montant déduit du reste dû. | | |
| E09 | responsable.administratif | Encaissement par virement, chèque (image jointe), effet. | Paiements enregistrés ; reste dû mis à jour. | | |
| E10 | responsable.administratif | Encaissement en espèces de 3 000 DH puis 2 500 DH pour le même client dans le mois. | Le second est refusé : plafond de 5 000 DH par client et par mois. | | |
| E11 | responsable.administratif | Facture payable en espèces de plus de 5 000 DH. | Refus. | | |
| E12 | responsable.administratif | Annuler un encaissement avec motif ; retour d'impayé sur un chèque. | Annulation tracée ; reste dû recalculé. | | |
| E13 | directeur | Vérifier qu'un courriel au directeur est prévu après un paiement (l'environnement n'a pas de SMTP). | Pas d'erreur à l'enregistrement ; aucun envoi réel. | | |
| E14 | responsable.administratif | Dépenses : saisir une dépense de dalle et une dépense générale. | Dépenses enregistrées, comptées dans la marge. | | |
| E15 | responsable.administratif | Situation du projet. | Commandé, facturé, encaissé, reste dû, reste à facturer cohérents. | | |
| E16 | directeur | Trésorerie : mouvements, statistiques des paiements ; filtres société et activité. | Chiffres filtrés, sans erreur. | | |
| E17 | responsable.administratif | Client exonéré de TVA : facture. | Facture calculée hors taxes (TVA 0). | | |
| E18 | responsable.administratif | Tenter de modifier ou supprimer une facture émise. | Impossible : seule l'annulation avec motif est permise. | | |

## Partie F. Négoce : ventes directes, achats, stock, cessions entre sociétés

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| F01 | responsable.achats | Articles : créer un article RECETTE avec prix de vente APT et BBR ; appliquer un prix aux deux en un clic. | Article créé ; prix par entité enregistrés. | | |
| F02 | gestionnaire.stock | Stock : entrée par inventaire, sortie pour perte, situation par entité. | Stock APT et BBR distincts ; coût moyen pondéré. | | |
| F03 | gestionnaire.stock | Sortie au-delà du stock disponible. | Refus. | | |
| F04 | gestionnaire.stock | Article sous le seuil d'alerte. | Alerte visible dans le stock. | | |
| F05 | responsable.achats | Fournisseurs : créer un fournisseur RECETTE. | Créé. | | |
| F06 | responsable.achats | Commande d'achat ACH : réception partielle puis complète. | Réceptions en plusieurs fois, plafonnées à la quantité commandée ; stock augmenté. | | |
| F07 | responsable.achats | Facture fournisseur et paiement (image de chèque jointe). | Paiement plafonné au reste à payer. | | |
| F08 | responsable.ventes.directes | Groupes de clients : créer un groupe avec remise en pourcentage ; un autre avec prix par article. | Prix spéciaux appliqués aux clients du groupe. | | |
| F09 | responsable.ventes.directes | Devis de vente directe BBR, dupliquer, puis transformer en commande CMD. | Devis dupliqué ; commande numérotée par entité. | | |
| F10 | responsable.ventes.directes | Plusieurs bons de livraison partiels sur la commande. | Stock diminué à chaque livraison. | | |
| F11 | responsable.ventes.directes | Facturer ce qui est livré ; tenter de facturer plus. | Facture limitée au livré. | | |
| F12 | responsable.ventes.directes | Avoir sur la facture ; encaissement partiel. | Avoir sans retour en stock ; reste dû à jour. | | |
| F13 | responsable.ventes.directes | Tenter de modifier un devis signé. | Refus : il faut le dupliquer. | | |
| F14 | responsable.ventes.directes | Vente au nom d'une autre entité que celle du projet. | Facture séparée de la post-tension, numérotée dans la série de l'entité choisie. | | |
| F15 | responsable.ventes.directes | Vérifier qu'il n'a pas accès à la post-tension. | Écrans de post-tension absents ou refusés. | | |
| F16 | directeur | Vente BBR vers la fiche « société du groupe » AFRICA PT : livraison et facture de cession. | La commande d'achat d'Africa PT se crée automatiquement. | | |
| F17 | directeur | Indicateurs des ventes directes (chiffre d'affaires, encaissé, marge brute). | Valeurs cohérentes avec les pièces. | | |
| F18 | responsable.achats | Voir le prix d'achat ; avec responsable.ventes.directes, vérifier qu'il est caché. | Prix d'achat visible seulement pour acheteur, responsable administratif, chef de projet, directeur. | | |

## Partie G. Production, qualité, autres activités (dalles alvéolées, plancher réticulé, charpente)

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| G01 | responsable.production | Production : consulter les lignes et déclarer une production RECETTE (quantité bonne et rebut). | Déclaration PRD numérotée, lot créé (code article, AAMMJJ, rang). | | |
| G02 | responsable.production | Annuler une déclaration avec motif. | Annulée, stock corrigé. | | |
| G03 | responsable.qualite | Saisir les essais d'un lot : conforme. | Lot conforme, disponible pour la fabrication. | | |
| G04 | responsable.qualite | Saisir un essai hors bornes. | Lot non conforme, non utilisable. | | |
| G05 | magasinier | Consulter le stock des produits finis BBR. | Entrées de production visibles. | | |
| G06 | directeur | Taux de rebut et indicateurs de production. | Valeurs affichées. | | |
| G07 | responsable.administratif | Créer un projet « dalles alvéolées » BBR RECETTE avec deux zones. | Projet créé avec l'activité, zones avec étapes de l'activité. | | |
| G08 | ingenieur | Devis à prix libre au m² par zone, dont une ligne à 0 DH ; PDF. | Hors post-tension, la ligne à 0 DH s'affiche sur le document. | | |
| G09 | ingenieur | ingenieur envoie le devis ; chef.projet (ou directeur) assure la relecture, la signature et la validation ; avancer les étapes de zone jusqu'à la fabrication. | Étapes dans l'ordre ; documents exigés demandés quand ils sont réglés. |  |  |
| G10 | responsable.production | Rattacher des lots conformes à la zone (onglet Zones, éditeur de fabrication). | Seuls les lots conformes sont proposés ; quantité prévue par zone. | | |
| G11 | responsable.administratif | Livrer une zone d'un projet BBR depuis le stock BBR. | BL émis, stock BBR diminué. | | |
| G12 | responsable.administratif | Livrer une zone d'un projet APT (plancher réticulé) depuis le stock BBR. | Cession automatique BBR vers APT au prix de vente BBR. | | |
| G13 | chef.chantier | Poser une zone livrée (Chantier > zones à poser). | Pose enregistrée par le chef de chantier. | | |
| G14 | responsable.administratif | Contrat et facture d'un projet de charpente béton posé. | Contrat au texte simplifié des autres activités ; facture avec désignation correcte. | | |
| G15 | directeur | Vérifier que la liste Chantier (post-tension) ne mélange pas les autres activités. | Chantier limité à la post-tension ; zones à poser à part. | | |
| G16 | responsable.production | Production > Zones à fabriquer. | Zones des projets en fabrication listées. | | |

## Partie H. Services (renforcement, réparation, inspection) et bons d'intervention

| ID | Compte | Scénario et étapes | Résultat attendu | Statut | Observations |
|---|---|---|---|---|---|
| H01 | responsable.administratif | Avec responsable.administratif : créer un projet de renforcement BBR RECETTE, ses zones et affecter le sous-traitant ; avec chef.projet : affecter l'ingénieur en charge et deux techniciens. | Équipe du projet enregistrée (ingénieur et techniciens par chef.projet ou directeur). |  |  |
| H02 | responsable.administratif | Zones avec dates prévues. | Dates visibles sur la page Interventions. | | |
| H03 | ingenieur | Devis par unités (m², forfait, ml, u, h) avec quantités. | Totaux = quantité × prix par ligne. | | |
| H04 | ingenieur | Remise en pourcentage sur le montant global. | Total remisé correct. | | |
| H05 | ingenieur | Autre devis : remise en montant (DH) sur le global. | Total remisé correct. | | |
| H06 | ingenieur | Remise au m² sur un devis mêlant m² et forfait. | La remise au m² ne porte que sur les lignes au m². | | |
| H07 | ingenieur (en charge) | Réaliser toutes les étapes des zones. | L'ingénieur en charge réalise toutes les étapes. | | |
| H08 | technicien | Page Interventions : voir ses interventions. | Liste des interventions des projets où il est désigné. | | |
| H09 | ingenieur (en charge) | Émettre un bon d'intervention BI. | BI-xxxxx-AAAA numéroté par entité et par an, sans stock. | | |
| H10 | responsable.administratif | Signer le BI, télécharger le PDF « BON D'INTERVENTION ». | PDF correct. | | |
| H11 | agent.commercial ou dessinateur | Tenter d'émettre un BI. | Refus (réservé au responsable administratif, ingénieur en charge, chef de projet, directeur). | | |
| H12 | responsable.administratif | Facturer depuis le BI. | Facture avec unités et remise reprises du devis. | | |
| H13 | directeur | Liste des bons de livraison : le BI y figure avec son libellé. | BI distingué des BL. | | |
| H14 | directeur | Projet d'inspection : étapes visite et rapport ; dépôt d'un rapport d'inspection. | Étapes et dépôt fonctionnent. | | |
| H15 | responsable.chantier | Liste des interventions filtrée par date, technicien, projet. | Filtres opérants ; zones terminées masquées par défaut. | | |
