# Lot 3, Négoce : règles et constats

Lot 3 du module « Activité commerciale » (docs/PROPOSITION_COMMERCIAL.md, section 6.2) : retour impayé en vente directe, contrats lus par le module Commercial, avancement des affaires signalé. Développé le 2026-12-13 par Expert Basalte. À fusionner par le coordinateur dans BUSINESS_RULES.md (sections 7 ou 15) et PROGRESS.md.

## Règles codées

**Chèque ou effet retourné impayé en vente directe** (mêmes règles qu'en post-tension, 2026-12-02)

- Point d'accès `POST /api/negoce/encaissements/{id}/retour-impaye` (date du retour, motif), droit « Annuler un document de vente directe » (`negoce_annulation_ventes`), le même que l'annulation d'un paiement de vente directe ; en post-tension, c'est aussi le droit d'annulation des encaissements.
- Seul un chèque ou un effet se retourne ; date du retour obligatoire, comprise entre la date du paiement et aujourd'hui ; motif obligatoire.
- Le paiement est annulé (il ne compte plus dans l'encaissé, la facture redevient due) et marqué « retourné impayé » avec sa date de retour ; le motif tracé est « Chèque retourné impayé le JJ/MM/AAAA : motif ». Un paiement annulé ou déjà retourné ne se retourne plus.
- Écran : détail d'une facture de vente directe, bouton « Retourné impayé » sur un chèque ou un effet, badge « Retourné impayé » et motif ensuite.
- Migration `negoce` : `RetourImpayeVente` (colonnes `RetourneImpaye`, `RetourneLe` de `paiements_client`).

**Contrats lus par l'activité commerciale** (`Application/CommercialNegoce.cs`, source `negoce`)

- Exclusion des cessions (D18) : tout document dont le client est une fiche « société du groupe » (`PartenaireFiche.EntiteGroupe` non nul) est absent des quatre contrats.
- `IChiffreAffairesClients` : une ligne par facture non annulée et par avoir non annulé datés de la période, chacun à sa date ; montants de l'avoir négatifs ; `MontantHT` = total HT (la vente directe n'a pas d'acompte) ; activité `vente_directe` ; commande de vente d'origine (celle de la facture pour un avoir).
- `ICreancesClients` :
  - pièces ouvertes : factures non annulées au reste dû positif (total TTC moins avoirs non annulés moins paiements non annulés) ; bons de livraison non entièrement facturés, valorisés en TTC au prix de la commande. Les quantités facturées d'une ligne de commande s'imputent aux bons les plus anciens d'abord ;
  - retours impayés : paiements marqués retournés ; **régularisé** quand la facture qu'ils couvraient est soldée depuis (reste nul, avoirs et nouveaux paiements compris) ;
  - règlements : paiements non annulés datés de la période (un paiement retourné en sort).
- `ICarnetVentes` : commandes demandées par identifiant, sinon celles du client et de la société (toutes si aucun des deux) ; annulées comprises ; livré HT (quantités des bons non annulés au prix de la commande), facturé HT (factures non annulées moins leurs avoirs), « entièrement livrée » quand chaque ligne est livrée par des bons non annulés (D16) ; une commande sans devis a `DevisId` nul.
- `IPiecesAffaire` : devis et commandes demandés, plus les commandes issues des devis demandés. Devis : cible = lui-même, `EnvoyeLe` = signature (pas d'état « envoyé », réserve L5), `ValideLe` = création de sa commande quand il est accepté. Commande : cible = devis d'origine, sinon elle-même ; `ValideLe` = sa création. Version toujours 1 (le négoce duplique au lieu de versionner).

**Avancement des affaires (`ISuiviAffaires`)**, appelé après l'enregistrement, panne journalisée sans bloquer (service `SuiviVentes`)

| Action | Événement | Type, cible |
|---|---|---|
| Signature d'un devis de vente | `signe` | `devis_vente`, le devis |
| Devis refusé, annulé, supprimé | `rejete`, `annule`, `supprime` | `devis_vente`, le devis |
| Commande créée depuis un devis ou sans devis | `commande_creee` | `commande_vente`, le devis d'origine (nul sans devis) |
| Commande annulée, supprimée | `annule`, `supprime` | idem |
| Bon de livraison créé | `livre` | `commande_vente` de la commande livrée |

## Constats et points à confirmer

1. **Effets en portefeuille** : un paiement de vente directe par effet n'a pas d'échéance (contrairement à la post-tension) et compte comme encaissé dès sa saisie. `EffetsEnPortefeuille` vaut donc toujours 0 pour le négoce. Pour l'aligner sur la post-tension, il faudrait ajouter l'échéance de l'effet au paiement client (nouvelle migration `negoce`, écran d'encaissement) : à décider.
2. **Retour sur facture annulée** : une facture dont le paiement est retourné puis qui est annulée n'est pas « soldée » ; le retour reste non régularisé. À confirmer par Yassine (l'autre lecture : la dette disparaît avec la facture, le retour est régularisé).
3. **Annulation d'un bon de livraison** : aucun événement n'est envoyé (la liste du lot ne le prévoit pas) ; le recalcul de nuit et la lecture à l'ouverture de l'affaire (lot 6) corrigent « concrétisée » si besoin.
4. Le motif d'un retour (`RetourImpaye.Motif`) est le motif tracé complet (« Chèque retourné impayé le ... : ... »), comme en post-tension.
