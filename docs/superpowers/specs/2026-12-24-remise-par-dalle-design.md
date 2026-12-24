# Remise par dalle sur le devis

Demandée par Yassine le 2026-12-24 (« les remises doivent être appliquées par dalle, sur le prix unitaire de la dalle, pour que la facturation soit correcte »), proposition validée le même jour. Production (`main`) d'abord, report sur `refonte-interface` ensuite. « Choix » : précision de Claude, à noter « À confirmer » dans BUSINESS_RULES.

## Constat
La facture prend déjà, par dalle, le prix du devis moins la remise. Mais le devis montre des prix sans remise, puis la retire sur la surface totale : le prix unitaire diffère entre le devis et la facture, et l'arrondi global peut s'écarter de quelques centimes de la somme des lignes facturées.

## Règles validées
- Chaque ligne du devis porte sa **remise en DH/m²**. Prix net = prix au m² moins remise. Montant de la ligne = prix net × surface, arrondi au centime.
- **Total HT = somme des montants nets.** Plus de remise retirée à la fin. La remise totale reste donnée pour information.
- Saisie dalle par dalle ; un champ « Appliquer à toutes les dalles » remplit les lignes, ajustables ensuite. Motif unique obligatoire dès qu'une dalle a une remise.
- Une remise n'est ni négative, ni supérieure au prix de la dalle.
- Devis imprimé : prix unitaire, remise et prix net de chaque dalle, puis montant.
- Facture, bons de livraison valorisés, paiements et imputations, contrat, Synthèse : le même prix net par dalle, celui du devis validé.
- Devis envoyés, expirés, validés, rejetés, remplacés et factures émises : montants et présentation inchangés. Les brouillons passent au nouveau calcul, la remise du devis reportée sur chaque ligne.
- La comparaison devis / pré-exécution reste sans remise des deux côtés : l'écart vient des seules quantités.

## Choix
- Sans aucune remise, le devis imprimé garde exactement ses colonnes d'aujourd'hui. Avec remise, une dalle non remisée affiche « 0,00 ».
- Un devis au calcul ancien se reconnaît à un indicateur sur le devis. Dupliqué, mis en nouvelle version ou revenu en brouillon, il passe au nouveau calcul.
- Une dalle ajoutée à un brouillon part sans remise, et l'écran le signale si les autres en ont une.
- Si le prix d'une dalle baisse sous sa remise (surface, ratio ou forfait changé), l'enregistrement est refusé avec la dalle nommée ; un recalcul automatique (dalle modifiée ou supprimée dans le projet) ramène la remise au prix de la dalle et l'inscrit dans l'historique.
- Une remise se saisit avec deux décimales : le prix net peut en avoir, le prix au m² reste entier.
- Trame Excel, import et export du devis : une colonne « Remise (DH/m²) » facultative ; un fichier sans elle ne change pas les remises saisies.
- La relecture interne tient compte des remises par ligne : en changer une la remet à zéro, comme aujourd'hui.

## Reprise
Migration : remise du devis reportée sur chacune de ses lignes (tous états, pour que le prix net par dalle reste celui d'aujourd'hui), indicateur de l'ancien calcul posé sur les devis qui ne sont pas en brouillon, totaux des brouillons remisés recalculés. Aucun prix net déjà utilisé par une facture, un bon ou un paiement ne change. Testée sur un devis de 21 dalles à 25 DH/m².
