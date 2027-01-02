# Jolie-Auras

Plugin Dalamud pour Final Fantasy XIV : suivi des recharges, buffs (sur soi) et débuffs (sur la cible)
sous forme d'icônes, dans des groupes aimantés, avec le style des barres d'action du jeu.

- Groupes d'icônes personnalisables, par job, avec profils par personnage
- Recharges, coûts en mana, charges, flash à l'utilisation, balayage de la recharge globale
- Remplacement d'une action par une autre, regroupement des versions améliorées d'une même action
- Infobulle du jeu repositionnable
- Journal de combat : dégâts, soins, dégâts subis et détail par compétence

Commande : `/jolieauras` ou `/ja` pour ouvrir les réglages.

## Installation

1. Dans le jeu : `/xlsettings` → onglet **Expérimental** → **Dépôts personnalisés**.
2. Ajouter l'adresse :
   `https://raw.githubusercontent.com/BeauMonsieur35/Jolie-Auras/main/repo.json`
3. Enregistrer, puis ouvrir `/xlplugins` et installer **Jolie-Auras**.

### Journal de combat

**[IINACT](https://github.com/marzent/IINACT) est nécessaire au journal de combat.**
Il a son propre dépôt : ajoute `https://raw.githubusercontent.com/marzent/IINACT/main/repo.json` comme ci-dessus, puis installe-le depuis `/xlplugins`. Les réglages du journal ont un bouton pour ça. Jolie-Auras s'y connecte tout seul.

## Avertissement

Les outils tiers ne sont pas autorisés par Square Enix. L'utilisation de ce plugin se fait à tes risques et périls.

## Licence

MIT, voir le fichier `LICENSE`.

Les chronologies des boss viennent de [cactbot](https://github.com/OverlayPlugin/cactbot) (licence Apache 2.0, copie dans `Timelines/LICENSE-cactbot.txt`). Celles nommées `vus_…` sont tirées de journaux de combat, sans aucun nom de joueur.

Les types de mécaniques viennent de cactbot et de [BossMod](https://github.com/awgil/ffxiv_bossmod) (licence BSD 3-Clause, copie dans `Timelines/LICENSE-bossmod.txt`).

La provenance des objets vient de [FFXIV Teamcraft](https://github.com/ffxiv-teamcraft/ffxiv-teamcraft) (licence MIT, copie dans `Provenance/LICENSE-teamcraft.txt`).

Les icônes de job viennent de [Frost UI](https://github.com/Sevii77/frost_ui), de Sevii (licence CC-BY 4.0, copie dans `images/frost/LICENCE-frost-ui.txt`), sans retouche. Les icônes des barres d'info sont celles du jeu, aplaties selon la méthode de ce mod (outil sous licence Apache-2.0). Les symboles des jobs appartiennent à Square Enix.
