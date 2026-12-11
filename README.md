# JolieAuras

Plugin Dalamud pour Final Fantasy XIV : suivi des recharges, buffs (sur soi) et débuffs (sur la cible)
sous forme d'icônes, dans des groupes aimantés, avec le style des barres d'action du jeu.

- Groupes d'icônes personnalisables, par job, avec profils par personnage
- Recharges, coûts en mana, charges, flash à l'utilisation, balayage de la recharge globale
- Remplacement d'une action par une autre, regroupement des versions améliorées d'une même action
- Infobulle du jeu repositionnable
- Journal de combat : dégâts, soins, dégâts subis et détail par compétence
- Chronologie des boss : prochaines capacités en barres, avec une zone d'alerte (raids, donjons, défis, Ultimes)

Commande : `/jolieauras` ou `/ja` pour ouvrir les réglages.

## Installation

1. Dans le jeu : `/xlsettings` → onglet **Expérimental** → **Dépôts personnalisés**.
2. Ajouter l'adresse :
   `https://raw.githubusercontent.com/BeauMonsieur35/Jolie-Auras/main/repo.json`
3. Enregistrer, puis ouvrir `/xlplugins` et installer **JolieAuras**.

### Journal de combat

**[IINACT](https://github.com/marzent/IINACT) est nécessaire au journal de combat.**
Installe-le depuis `/xlplugins` : il est dans le dépôt officiel de Dalamud. JolieAuras s'y connecte tout seul.

### Chronologie des boss

Les chronologies viennent de [cactbot](https://github.com/OverlayPlugin/cactbot) (licence Apache 2.0, copie dans `Timelines/LICENSE-cactbot.txt`).

## Avertissement

Les outils tiers ne sont pas autorisés par Square Enix. L'utilisation de ce plugin se fait à tes risques et périls.

## Licence

MIT, voir le fichier `LICENSE`.
